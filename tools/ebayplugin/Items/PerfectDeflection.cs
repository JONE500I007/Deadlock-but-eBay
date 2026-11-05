// Perfect Deflection (Vitality, upgraded from Rebuttal): it keeps Rebuttal's parry passive (the game's) and adds a second one. When a parry works
// (the game hands the item's parry modifier "perfect_deflection_parry" out) the plugin restores Stamina, takes DeflectionSkillCooldownSeconds off
// a random skill's cooldown (not the ultimate), heals the hero (the number grows with boons) and gives a Barrier (the item's own stat) for
// DeflectionBarrierSeconds. This passive has its own cooldown. Enhanced / Corrupted add to the numbers. Keep them equal to custom_items.json.
using DeadworksManaged.Api;

namespace EBayPlugin;

public partial class EBayPlugin {
	private const string DeflectionId = "upgrade_perfect_deflection";
	private readonly Dictionary<ulong, float> _deflectionReadyAt = [];   // match clock, so a pause stops it
	private int _deflectionLogs;

	private void PerfectDeflectionParry(AddModifierEvent args) {
		var name = args.ModifierVData?.Name;
		if (name == null || !name.Contains("perfect_deflection", StringComparison.OrdinalIgnoreCase)) return;
		if (_deflectionLogs++ < 40) Log($"[ebay] Perfect Deflection: modifier \"{name}\" added");
		if (!name.Contains("perfect_deflection_parry", StringComparison.OrdinalIgnoreCase)) return;
		var pawn = args.ModifierProperty?.Owner?.As<CCitadelPlayerPawn>();
		if (pawn == null || pawn.Health <= 0 || pawn.Controller is not { } c || !Holds(pawn, DeflectionId)) return;
		var steamId = c.PlayerSteamId;
		var now = MatchClock();
		if (_deflectionReadyAt.TryGetValue(steamId, out var ready) && now < ready) return;

		var item = (pawn.AbilityComponent?.Abilities ?? []).FirstOrDefault(a => a != null && a.AbilityName == DeflectionId);
		var enhanced = IsEnhanced((steamId, DeflectionId));
		var corrupted = item != null && (item.UpgradeBits & 128) != 0;
		// its cooldown, and the Duration items' bonus for the Barrier (the same way Powerups Paradox counts them)
		double keep = 1, extra = 0;
		foreach (var (held, _, heldEnhanced) in HeldItems(pawn))
			if (GameItems.Scaling.TryGetValue(held.Id, out var s)) {
				keep *= 1 - Math.Clamp(s.Cdr + (heldEnhanced ? s.CdrEnhanced : 0), 0, 100) / 100;
				extra += s.Dur + (heldEnhanced ? s.DurEnhanced : 0);
			}
		var cooldown = Math.Max(1f, (ItemsConfig.DeflectionCooldownSeconds - (enhanced ? ItemsConfig.DeflectionEnhancedCooldownReduction : 0) - (corrupted ? ItemsConfig.DeflectionCorruptedCooldownReduction : 0)) * (float)keep);
		_deflectionReadyAt[steamId] = now + cooldown;
		var heal = ItemsConfig.DeflectionHeal + (enhanced ? ItemsConfig.DeflectionEnhancedHealBonus : 0) + (corrupted ? ItemsConfig.DeflectionCorruptedHealBonus : 0) + ItemsConfig.DeflectionHealPerBoon * pawn.Level;
		var barrierSeconds = Math.Max(1f, (float)(ItemsConfig.DeflectionBarrierSeconds * (1 + extra / 100)));
		Timer.NextTick(() => {
			// Stamina
			if (pawn.AbilityComponent?.ResourceStamina is { } stamina)
				pawn.SetStamina(Math.Min(stamina.MaxValue, stamina.CurrentValue + ItemsConfig.DeflectionStamina));
			// a random skill (1-3) that is on cooldown
			var skills = new[] { EAbilitySlot.Signature1, EAbilitySlot.Signature2, EAbilitySlot.Signature3 }
				.Select(s => pawn.GetAbilityBySlot(s)?.As<CCitadelBaseAbility>()).Where(a => a != null && a.IsOnCooldown).ToList();
			if (skills.Count > 0) skills[Random.Shared.Next(skills.Count)]!.CooldownEnd -= ItemsConfig.DeflectionSkillCooldownSeconds;
			pawn.Heal(heal);
			// Barrier: the item's own modifier (its ParryBarrier stat), for barrierSeconds
			foreach (var modifierName in new[] { $"{DeflectionId}/perfect_deflection_barrier", "perfect_deflection_barrier" }) {
				var kv = new KeyValues3();
				kv.SetFloat("duration", barrierSeconds);
				if (pawn.AddModifier(modifierName, kv, pawn, item, pawn.TeamNum) != null) break;
				Log($"[ebay] Perfect Deflection: AddModifier \"{modifierName}\" failed");
			}
			Log($"[ebay] {c.PlayerName}: Perfect Deflection: stamina +{ItemsConfig.DeflectionStamina}, skill cooldown -{ItemsConfig.DeflectionSkillCooldownSeconds}s, heal {heal:0}, barrier {barrierSeconds:0}s (next in {cooldown:0.#}s)");
		});
	}
}
