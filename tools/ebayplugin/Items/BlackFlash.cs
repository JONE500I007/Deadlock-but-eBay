// Black Flash (Spirit Legendary): Heavy Melee punches.
//  - +BlackFlashHeavyBonusPercent % damage on Heavy Melee.
//  - Every Heavy Melee hit adds BlackFlashSpiritPercent % of its damage as Spirit damage (it goes through the target's Spirit Resist; a bit like Spirit Snatch).
//  - Every Heavy Melee hit has BlackFlashCritChancePercent % chance to deal BlackFlashCritMultiplier x its damage. (The Spirit part counts that too.)
//  - When that big hit lands, for BlackFlashBoostSeconds the chance is BlackFlashBoostChancePercent % instead; then it has to recharge
//    (BlackFlashBoostCooldownSeconds from the big hit). Cooldown items shorten the cooldown, Duration items lengthen the boost.
// Enhanced adds to the percentages. Keep the numbers equal to custom_items.json.
using DeadworksManaged.Api;
using DeadworksManaged.Api.Sounds;

namespace EBayPlugin;

public partial class EBayPlugin {
	private const string BlackFlashId = "upgrade_black_flash";

	private readonly Dictionary<ulong, float> _blackFlashBoostUntil = [];   // SteamID -> match clock the boosted chance ends at
	private readonly Dictionary<ulong, float> _blackFlashReadyAt = [];
	private readonly Dictionary<ulong, float> _blackFlashSoundReadyAt = []; // SteamID -> match clock the sound can play again at      // SteamID -> match clock the boost can start again at

	private void BlackFlashHit(CBaseEntity victim, CTakeDamageInfo info) {
		if (info.CitadelDamageType != ECitadelDamageType.Melee || !info.DamageFlags.HasFlag(TakeDamageFlags.HeavyMelee)) return;
		var attacker = info.Attacker?.As<CCitadelPlayerPawn>() ?? info.Originator?.As<CCitadelPlayerPawn>();
		if (attacker == null || attacker.EntityIndex == victim.EntityIndex || attacker.TeamNum == victim.TeamNum || !Holds(attacker, BlackFlashId)) return;
		var steamId = attacker.Controller?.PlayerSteamId ?? 0;
		var enhanced = IsEnhanced((steamId, BlackFlashId));
		var clock = MatchClock();
		info.Damage *= 1 + (ItemsConfig.BlackFlashHeavyBonusPercent + (enhanced ? ItemsConfig.BlackFlashEnhancedHeavyBonus : 0)) / 100f;
		var boosted = _blackFlashBoostUntil.TryGetValue(steamId, out var until) && clock < until;
		var chance = boosted
			? ItemsConfig.BlackFlashBoostChancePercent + (enhanced ? ItemsConfig.BlackFlashEnhancedBoostChance : 0)
			: ItemsConfig.BlackFlashCritChancePercent + (enhanced ? ItemsConfig.BlackFlashEnhancedCritChance : 0);
		if (Random.Shared.NextDouble() * 100 < chance) {
			info.Damage *= ItemsConfig.BlackFlashCritMultiplier;
			// everyone near hears it (the soundevent is full volume to 7.5 m and fades with the distance)
			// (one at a time per player: hitting several heroes / a Tangle at once would pile the sound up)
			if (ItemsConfig.BlackFlashSoundEvent.Length > 0 && clock >= _blackFlashSoundReadyAt.GetValueOrDefault(steamId)) {
				_blackFlashSoundReadyAt[steamId] = clock + ItemsConfig.BlackFlashSoundGapSeconds;
				new SoundEvent(ItemsConfig.BlackFlashSoundEvent) { SourceEntityIndex = attacker.EntityIndex }.Emit(RecipientFilter.All);
			}
			// the big hit starts the boost (if it has recharged): the next punches have the higher chance for a while
			if (!boosted && clock >= _blackFlashReadyAt.GetValueOrDefault(steamId)) {
				double keep = 1, extra = 0;
				foreach (var (held, _, heldEnhanced) in HeldItems(attacker))
					if (GameItems.Scaling.TryGetValue(held.Id, out var s)) {
						keep *= 1 - Math.Clamp(s.Cdr + (heldEnhanced ? s.CdrEnhanced : 0), 0, 100) / 100;
						extra += s.Dur + (heldEnhanced ? s.DurEnhanced : 0);
					}
				_blackFlashBoostUntil[steamId] = clock + (float)((ItemsConfig.BlackFlashBoostSeconds + (enhanced ? ItemsConfig.BlackFlashEnhancedBoostSeconds : 0)) * (1 + extra / 100));
				var cooldownSeconds = (float)Math.Max(1.0, ItemsConfig.BlackFlashBoostCooldownSeconds * keep);
				_blackFlashReadyAt[steamId] = clock + cooldownSeconds;
				// the boost's icon with its timer, like Arcane Devourer's (a buff of the item's own; the time is the boost's)
				var seconds = (float)((ItemsConfig.BlackFlashBoostSeconds + (enhanced ? ItemsConfig.BlackFlashEnhancedBoostSeconds : 0)) * (1 + extra / 100));
				var item = (attacker.AbilityComponent?.Abilities ?? []).FirstOrDefault(a => a != null && a.AbilityName == BlackFlashId);
				Timer.NextTick(() => {
					// the item shows its cooldown like the others (and the game flashes it when it is ready again)
					if (item?.As<CCitadelBaseAbility>() is { } ability) {
						var now = GlobalVars.CurTime;
						ability.CooldownStart = now;
						ability.CooldownEnd = now + cooldownSeconds;
					}
					foreach (var modifierName in new[] { $"{BlackFlashId}_buff/modifier_dps_aura_active" }) {
						var kv = new KeyValues3();
						kv.SetFloat("duration", seconds);
						if (attacker.AddModifier(modifierName, kv, attacker, null, attacker.TeamNum) != null) { Log($"[ebay] Black Flash: boost icon \"{modifierName}\" for {seconds:0.#}s"); return; }
					}
					Log("[ebay] Black Flash: the boost icon could not be shown (AddModifier failed)");
				});
			}
		}
		var extraSpirit = info.Damage * (ItemsConfig.BlackFlashSpiritPercent + (enhanced ? ItemsConfig.BlackFlashEnhancedSpiritPercent : 0)) / 100f;
		if (extraSpirit <= 0) return;
		// the Spirit part is a hit of its own (ApplyDamage: the target's Spirit Resist counts); it is Ability damage, so this hook leaves it alone
		using var spirit = new CTakeDamageInfo(extraSpirit, attacker, info.Inflictor ?? attacker, info.Ability ?? attacker, 0) { CitadelDamageType = ECitadelDamageType.Ability };
		victim.ApplyDamage(spirit);
	}
}
