// Boundless Stamina's active: pressing the item (the game starts its cooldown) starts a buff of BoundlessActiveSeconds whose stats are
// per max Stamina. All its stats are the game's own, given by a modifier of the hidden helper entry "<item>_buff" with the values fixed for
// that max Stamina (custom_items.json: buff_modifier.per_stamina, so the numbers are set there, not in the plugin config), so they show on the
// stat panel. Only with an older VPK without those modifiers does the plugin do Weapon Damage (bullets you deal), Spirit Power % (ability damage
// you deal), Bullet / Spirit Resist (damage you take) and Health Regen itself, from the config numbers.
// The item's own sound and effect (Fury Trance's) come from the item itself.
using DeadworksManaged.Api;

namespace EBayPlugin;

public partial class EBayPlugin {
	private const int BoundlessMaxStamina = 40; // the per-Stamina buffs in the VPK go up to this (custom_items.json "max_stamina")
	private readonly Dictionary<ulong, float> _boundlessCastSeen = []; // SteamID -> the cooldown start we last saw
	// SteamID -> the running buff (until: match clock, so a pause stops it). Native: the VPK's per-Stamina modifier gives every stat, the plugin adds nothing
	private readonly Dictionary<ulong, (float Until, float Max, float Mult, bool Native)> _boundlessBuff = [];
	private long _nextBoundlessCast;
	private int _boundlessLogs;

	private void UpdateBoundlessActive() {
		var now = Environment.TickCount64;
		if (now < _nextBoundlessCast) return;
		var dt = _nextBoundlessCast == 0 ? 0.1f : Math.Min(0.5f, (now - (_nextBoundlessCast - 100)) / 1000f);
		_nextBoundlessCast = now + 100;
		var clock = MatchClock();
		foreach (var c in Players.GetAllControllers()) {
			if (c == null || c.GetHeroPawn()?.As<CCitadelPlayerPawn>() is not { } pawn) continue;
			var steamId = c.PlayerSteamId;
			var ability = (pawn.AbilityComponent?.Abilities ?? []).FirstOrDefault(a => a != null && a.IsItem && a.AbilityName == BoundlessId);
			if (ability == null) { _boundlessCastSeen.Remove(steamId); _boundlessBuff.Remove(steamId); continue; }
			var start = ability.CooldownStart;
			if (_boundlessCastSeen.TryGetValue(steamId, out var last) && start != last && ability.IsOnCooldown) BoundlessPressed(c, pawn, ability);
			_boundlessCastSeen[steamId] = start;
			// Health Regen while the buff lasts
			if (_boundlessBuff.TryGetValue(steamId, out var buff)) {
				if (clock >= buff.Until) _boundlessBuff.Remove(steamId);
				else if (!buff.Native && pawn.Health > 0 && dt > 0) pawn.Heal(buff.Max * buff.Mult * ItemsConfig.BoundlessHealthRegenPerStamina * dt);
			}
		}
	}

	private void BoundlessPressed(CCitadelPlayerController c, CCitadelPlayerPawn pawn, CCitadelBaseAbility ability) {
		var max = pawn.AbilityComponent?.ResourceStamina?.MaxValue ?? 0f;
		if (max <= 0) return;
		var steamId = c.PlayerSteamId;
		var m = IsEnhanced((steamId, BoundlessId)) ? ItemsConfig.BoundlessEnhancedMultiplier : 1f; // Enhanced through the Broker
		var seconds = ItemsConfig.BoundlessActiveSeconds;
		_boundlessBuff[steamId] = (MatchClock() + seconds, max, m, false); // Native once the per-Stamina modifier is on (next tick)
		var values = new Dictionary<string, float> {
			["BonusFireRate"] = max * m * ItemsConfig.BoundlessFireRatePerStamina,
			["BonusBulletSpeedPercent"] = max * m * ItemsConfig.BoundlessBulletVelocityPerStamina,
			["SlowResistancePercent"] = max * m * ItemsConfig.BoundlessSlowResistPerStamina,
		};
		Timer.NextTick(() => {
			var kv = new KeyValues3();
			kv.SetFloat("duration", seconds);
			// the stats are fixed values in the VPK: a modifier for every max Stamina, plain "s<n>" / Enhanced "e<n>" (custom_items.json "per_stamina",
			// made by the vdatatool), like the game's own pickups. Values handed over with AddModifier never took (the Deadworks log said
			// "ModifierOverride: ... (was 0)", the stats stayed 0), so that is only the fallback for an older VPK without them.
			var n = Math.Clamp((int)Math.Round(max), 1, BoundlessMaxStamina);
			var tag = m != 1f ? "e" : "s";
			var name = $"{BoundlessId}_buff/boundless_aura_{tag}{n}/boundless_{tag}{n}";
			var mod = pawn.AddModifier(name, kv, pawn, null, pawn.TeamNum);
			if (mod != null && _boundlessBuff.TryGetValue(steamId, out var running)) _boundlessBuff[steamId] = running with { Native = true };
			if (mod == null) {
				Log($"[ebay] Boundless Stamina: AddModifier \"{name}\" failed (VPK without the per-Stamina buffs?), trying the value override");
				foreach (var candidate in new[] { $"{BoundlessId}_buff/heroic_armor_aura/heroric_armor_buff", $"{BoundlessId}_buff/modifier_boundless_stamina_buff" }) {
					name = candidate;
					mod = pawn.AddModifier(name, values, kv, pawn, null, pawn.TeamNum);
					if (mod != null) break;
					Log($"[ebay] Boundless Stamina: AddModifier \"{name}\" failed");
				}
			}
			// half a second later: is the modifier still on the hero, and what modifiers with "boundless" does it have? (to find why the stats do not show)
			Timer.Once(500.Milliseconds(), () => {
				var names = (pawn.ModifierProp?.Modifiers ?? []).Select(m => m.SubclassVData?.Name ?? "?").Where(n => n.Contains("boundless", StringComparison.OrdinalIgnoreCase)).ToList();
				Log($"[ebay] Boundless Stamina: 0.5 s later the hero has {names.Count} modifier(s) with boundless in the name: {string.Join(" / ", names)}");
			});
			Log($"[ebay] {c.PlayerName}: Boundless Stamina pressed, {max:0.#} max Stamina (x{m}), buff for {seconds:0.#}s; game stats modifier {(mod != null ? "added as " + name : "FAILED")} (fire rate +{values["BonusFireRate"]:0.#}%, bullet velocity +{values["BonusBulletSpeedPercent"]:0.#}%, slow resist +{values["SlowResistancePercent"]:0.#}%)");
		});
	}

	// Weapon Damage / Spirit Power: the holder's bullets / ability damage are bigger. Resists: what the holder takes is smaller.
	private void BoundlessDamage(CBaseEntity victim, CTakeDamageInfo info) {
		if (_boundlessBuff.Count == 0 || info.CitadelDamageType == ECitadelDamageType.Pure) return;
		var clock = MatchClock();
		var type = info.CitadelDamageType;
		if (type != ECitadelDamageType.Bullet && type != ECitadelDamageType.Ability) return;
		var attacker = info.Attacker?.As<CCitadelPlayerPawn>() ?? info.Originator?.As<CCitadelPlayerPawn>();
		if (attacker != null && attacker.EntityIndex != victim.EntityIndex && attacker.Controller is { } ac
			&& _boundlessBuff.TryGetValue(ac.PlayerSteamId, out var dealing) && !dealing.Native && clock < dealing.Until) {
			var perStamina = type == ECitadelDamageType.Bullet ? ItemsConfig.BoundlessWeaponDamagePerStamina : ItemsConfig.BoundlessSpiritPowerPerStamina;
			info.Damage *= 1f + dealing.Max * dealing.Mult * perStamina / 100f;
		}
		if (victim.As<CCitadelPlayerPawn>() is { Controller: { } vc } && _boundlessBuff.TryGetValue(vc.PlayerSteamId, out var taking) && !taking.Native && clock < taking.Until) {
			var perStamina = type == ECitadelDamageType.Bullet ? ItemsConfig.BoundlessBulletResistPerStamina : ItemsConfig.BoundlessSpiritResistPerStamina;
			info.Damage *= 1f - Math.Min(0.9f, taking.Max * taking.Mult * perStamina / 100f);
		}
	}
}
