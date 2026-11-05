// Full Counter (Spirit, Legendary): it keeps Rebuttal's parry watcher, so a successful parry hands out the item's "full_counter_parry" modifier.
// Then the punch that was parried is dealt back to the enemy who threw it: FullCounterMultiplier x of its damage (Enhanced: + FullCounterEnhancedMultiplierBonus)
// as Pure damage, at most every FullCounterCooldownSeconds (shorter with Cooldown items). Keep the numbers equal to custom_items.json.
// The parry says who parried, not who punched or for how much. So: a hit from an enemy Hero on the parrying hero within ParryWindow s is that
// punch; when none comes (a parried punch may not reach the damage hook at all), the closest enemy Hero (a stunned one first: a parried
// attacker is stunned) is the puncher, and the damage is the last punch that Hero landed on anything. The log says which way it went.
using DeadworksManaged.Api;
using DeadworksManaged.Api.Sounds;

namespace EBayPlugin;

public partial class EBayPlugin {
	private const string FullCounterId = "upgrade_full_counter";
	private const float ParryWindow = 0.35f;     // s after the parry in which a hit on the parrying hero counts as the parried punch
	private const float CounterRange = 600f;     // the puncher is at most this far away (units)
	private readonly Dictionary<ulong, float> _counterReadyAt = [];              // SteamID -> match clock the passive is ready again
	private readonly Dictionary<ulong, (float At, bool Done)> _counterPending = []; // SteamID of the parrying hero -> its parry being resolved
	private readonly Dictionary<ulong, float> _counterParryAt = [];   // SteamID -> match clock of its last accepted parry
	private readonly Dictionary<ulong, float> _counterDoneAt = [];    // SteamID -> match clock a counter was last dealt
	private int _counterDiagLogs;
	private readonly Dictionary<ulong, float> _lastPunch = [];                    // SteamID of a Hero -> the damage of its last punch

	private void FullCounterParry(AddModifierEvent args) {
		var name = args.ModifierVData?.Name;
		if (name == null || !name.Contains("full_counter_parry", StringComparison.OrdinalIgnoreCase)) return;
		var pawn = args.ModifierProperty?.Owner?.As<CCitadelPlayerPawn>();
		if (pawn == null || pawn.Health <= 0 || pawn.Controller is not { } c || !Holds(pawn, FullCounterId)) return;
		var steamId = c.PlayerSteamId;
		var now = MatchClock();
		if (_counterReadyAt.TryGetValue(steamId, out var ready) && now < ready) return;
		double keep = 1;
		foreach (var (held, _, heldEnhanced) in HeldItems(pawn))
			if (GameItems.Scaling.TryGetValue(held.Id, out var s)) keep *= 1 - Math.Clamp(s.Cdr + (heldEnhanced ? s.CdrEnhanced : 0), 0, 100) / 100;
		_counterReadyAt[steamId] = now + Math.Max(0.5f, ItemsConfig.FullCounterCooldownSeconds * (float)keep);
		_counterPending[steamId] = (now, false);
		_counterParryAt[steamId] = now;
		// a successful parry: the item's own sound (custom_items.json "sounds"), heard by everyone near
		Timer.NextTick(() => {
			if (ItemsConfig.FullCounterSoundEvent.Length > 0 && PawnOf(steamId) is { } p) new SoundEvent(ItemsConfig.FullCounterSoundEvent) { SourceEntityIndex = p.EntityIndex }.Emit(RecipientFilter.All);
		});
		Log($"[ebay] {c.PlayerName}: Full Counter: parry");
		// no hit came in the window: the closest enemy Hero, with the damage of its last punch
		Timer.Once(((double)ParryWindow).Seconds(), () => {
			if (!_counterPending.TryGetValue(steamId, out var p) || p.Done) { _counterPending.Remove(steamId); return; }
			_counterPending.Remove(steamId);
			// (looked up again: a hero kept from before may have been freed by the game, and touching it crashes the server)
			if (PawnOf(steamId) is not { Health: > 0 } pawn) return;
			var me = pawn.EyePosition;
			var puncher = Players.GetAllControllers()
				.Select(e => e?.GetHeroPawn()?.As<CCitadelPlayerPawn>())
				.Where(e => e != null && e.Health > 0 && e.TeamNum != pawn.TeamNum && System.Numerics.Vector3.Distance(e.EyePosition, me) < CounterRange)
				.OrderByDescending(e => e!.ModifierProp?.HasModifierState(EModifierState.Stunned) == true)
				.ThenBy(e => System.Numerics.Vector3.Distance(e!.EyePosition, me))
				.FirstOrDefault();
			if (puncher?.Controller is not { } pc) { Log($"[ebay] {c.PlayerName}: Full Counter: no enemy Hero near the parry"); return; }
			if (!_lastPunch.TryGetValue(pc.PlayerSteamId, out var damage) || damage <= 0) {
				Log($"[ebay] {c.PlayerName}: Full Counter: {pc.PlayerName} has landed no punch yet, its damage is not known");
				return;
			}
			CounterBack(c, pawn, puncher, damage, "its last punch");
		});
	}

	// every melee hit: remembered as that Hero's last punch; a hit on a hero that just parried is the parried punch
	private void FullCounterHit(CBaseEntity victim, CTakeDamageInfo info) {
		if (info.CitadelDamageType != ECitadelDamageType.Pure) FullCounterNative(victim, info);
		var type = info.CitadelDamageType;
		if (type != ECitadelDamageType.Melee && type != ECitadelDamageType.Ability) return;
		var attacker = info.Attacker?.As<CCitadelPlayerPawn>() ?? info.Originator?.As<CCitadelPlayerPawn>();
		if (attacker == null || attacker.EntityIndex == victim.EntityIndex || attacker.TeamNum == victim.TeamNum || attacker.Controller is not { } ac) return;
		if (type == ECitadelDamageType.Melee && info.Damage > 0) _lastPunch[ac.PlayerSteamId] = info.Damage;
		if (_counterPending.Count == 0 || victim.As<CCitadelPlayerPawn>() is not { Controller: { } vc } defender) return;
		if (!_counterPending.TryGetValue(vc.PlayerSteamId, out var p) || p.Done || MatchClock() - p.At > ParryWindow) return;
		// a punch skill is Ability damage: it counts only in the parry window, as the parried hit
		var damage = info.Damage > 0 ? info.Damage : _lastPunch.GetValueOrDefault(ac.PlayerSteamId);
		if (damage <= 0) return;
		_counterPending[vc.PlayerSteamId] = (p.At, true);
		CounterBack(vc, defender, attacker, damage, $"the parried {(type == ECitadelDamageType.Melee ? "punch" : "punch skill")}");
	}

	private void CounterBack(CCitadelPlayerController c, CCitadelPlayerPawn defender, CCitadelPlayerPawn puncher, float damage, string from) {
		if (_counterDoneAt.TryGetValue(c.PlayerSteamId, out var done) && MatchClock() - done < 0.5f) return; // the game's own return was already made pure
		_counterDoneAt[c.PlayerSteamId] = MatchClock();
		var enhanced = IsEnhanced((c.PlayerSteamId, FullCounterId));
		var percent = ItemsConfig.FullCounterMultiplier + (enhanced ? ItemsConfig.FullCounterEnhancedMultiplierBonus : 0);
		var hpPercent = ItemsConfig.FullCounterCurrentHealthPercent + (enhanced ? ItemsConfig.FullCounterCurrentHealthEnhancedBonus : 0);
		var back = damage * percent;
		var defenderId = c.PlayerSteamId;
		var puncherId = puncher.Controller?.PlayerSteamId ?? 0;
		var name = c.PlayerName;
		Timer.NextTick(() => {
			// both looked up again for the next tick (see above)
			if (PawnOf(defenderId) is not { } me || PawnOf(puncherId) is not { Health: > 0 } them) return;
			var item = (me.AbilityComponent?.Abilities ?? []).FirstOrDefault(a => a != null && a.AbilityName == FullCounterId);
			var extra = them.Health * hpPercent / 100f; // + hpPercent % of its current health
			using var pure = new CTakeDamageInfo(back + extra, me, me, (CBaseEntity?)item ?? me, 0) { CitadelDamageType = ECitadelDamageType.Pure };
			them.TakeDamage(pure);
			Log($"[ebay] {name}: Full Counter: {back + extra:0} pure damage back to {them.Controller?.PlayerName} (x{percent:0.##} of {damage:0} + {hpPercent:0}% of its health = {extra:0}, {from})");
		});
		FullCounterHealCut(defenderId, puncherId, enhanced);
	}

	// Rebuttal's own "returns the damage to the target" is still on this item (it keeps Rebuttal's parry watcher): the game deals the parried hit back,
	// as plain damage that the target's resists reduce. Here it becomes Pure damage, FullCounterMultiplier x of it (the same amount Rebuttal / Perfect
	// Deflection return). Dealt once per parry: whichever of this and CounterBack comes first, the other is dropped.
	private void FullCounterNative(CBaseEntity victim, CTakeDamageInfo info) {
		if (_counterParryAt.Count == 0 || victim.As<CCitadelPlayerPawn>() is not { } target) return;
		var attacker = info.Attacker?.As<CCitadelPlayerPawn>() ?? info.Originator?.As<CCitadelPlayerPawn>();
		if (attacker == null || attacker.EntityIndex == target.EntityIndex || attacker.TeamNum == target.TeamNum || attacker.Controller is not { } ac) return;
		var id = ac.PlayerSteamId;
		if (!Holds(attacker, FullCounterId)) return;
		var now = MatchClock();
		var source = info.Ability?.As<CCitadelBaseAbility>()?.AbilityName ?? info.Inflictor?.As<CCitadelBaseAbility>()?.AbilityName;
		var recent = _counterParryAt.TryGetValue(id, out var parryAt) && now - parryAt < 1f;
		if (recent && _counterDiagLogs < 40) {
			_counterDiagLogs++;
			Log($"[ebay] Full Counter: damage {info.Damage:0} type {info.CitadelDamageType} from {ac.PlayerName}, source {source ?? "none"}, {now - parryAt:0.00}s after the parry");
		}
		if (source != FullCounterId) return;
		if (!recent || (_counterDoneAt.TryGetValue(id, out var done) && now - done < 0.5f)) { info.Damage = 0; return; } // on cooldown / already dealt
		var enhanced = IsEnhanced((id, FullCounterId));
		var percent = ItemsConfig.FullCounterMultiplier + (enhanced ? ItemsConfig.FullCounterEnhancedMultiplierBonus : 0);
		var hpPercent = ItemsConfig.FullCounterCurrentHealthPercent + (enhanced ? ItemsConfig.FullCounterCurrentHealthEnhancedBonus : 0);
		var before = info.Damage;
		info.Damage = 0; // the game's own return is dropped; the same amount comes back as Pure damage, dealt like Phantom Rounds' (white numbers)
		var back = before * percent;
		if (back <= 0) return;
		var extra = target.Health * hpPercent / 100f; // + hpPercent % of the parried hero's current health
		_counterDoneAt[id] = now;
		if (_counterPending.TryGetValue(id, out var p)) _counterPending[id] = (p.At, true);
		using var pure = new CTakeDamageInfo(back + extra, attacker, info.Inflictor ?? attacker, info.Ability ?? attacker, 0) { CitadelDamageType = ECitadelDamageType.Pure };
		target.TakeDamage(pure);
		FullCounterHealCut(id, target.Controller?.PlayerSteamId ?? 0, enhanced);
		Log($"[ebay] {ac.PlayerName}: Full Counter: the game's own return of {before:0} dealt as {back + extra:0} pure damage (x{percent:0.##} + {hpPercent:0}% of its health)");
	}

	// the parried hero gets less healing for FullCounterHealCutSeconds: the game's own Incoming Healing stat (the same as Toxic Bullets' healing reduction),
	// a fixed-value buff of the hidden helper entry "<item>_buff" (custom_items.json buff_modifier.fixed / fixed_enhanced), added to that hero
	private void FullCounterHealCut(ulong holderId, ulong victimId, bool enhanced) {
		if (victimId == 0) return;
		var cut = ItemsConfig.FullCounterHealCutPercent + (enhanced ? ItemsConfig.FullCounterHealCutEnhancedBonus : 0);
		var seconds = (float)((ItemsConfig.FullCounterHealCutSeconds + (enhanced ? ItemsConfig.FullCounterHealCutEnhancedBonusSeconds : 0)) * (1 + SavageDurationExtra(holderId) / 100));
		Timer.NextTick(() => {
			// both looked up again for the next tick (see above)
			if (PawnOf(holderId) is not { } me || PawnOf(victimId) is not { Health: > 0 } them) return;
			var kv = new KeyValues3();
			kv.SetFloat("duration", seconds);
			var variant = enhanced ? "enhanced" : "fixed";
			var modifier = $"{FullCounterId}_buff/full_counter_aura_{variant}/full_counter_{variant}";
			var mod = them.AddModifier(modifier, kv, me, null, me.TeamNum);
			Log($"[ebay] Full Counter: -{cut:0}% incoming healing on {them.Controller?.PlayerName} for {seconds:0.#}s ({(mod != null ? "modifier " + modifier : "AddModifier \"" + modifier + "\" FAILED")})");
		});
	}

	private static CCitadelPlayerPawn? PawnOf(ulong steamId) =>
		Players.GetAllControllers().FirstOrDefault(p => p != null && p.PlayerSteamId == steamId)?.GetHeroPawn()?.As<CCitadelPlayerPawn>();
}
