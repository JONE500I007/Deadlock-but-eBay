// Ether Runners (Vitality, Enduring Speed's upgrade): pressing the item (the game starts its cooldown) removes the slows on the hero and gives +100% Slow Resist for
// EtherRunnersSeconds (+ the Enhanced / Corrupted bonus, longer with Duration items). The Slow Resist is the game's own stat, a fixed-value
// modifier of the hidden helper entry "<item>_buff" (custom_items.json buff_modifier.fixed), the way Boundless Stamina's buff is given.
// Keep the seconds equal to the item's AbilityDuration in custom_items.json.
using DeadworksManaged.Api;

namespace EBayPlugin;

public partial class EBayPlugin {
	private const string EtherRunnersId = "upgrade_ether_runners";
	private readonly Dictionary<ulong, float> _etherCastSeen = []; // SteamID -> the cooldown start we last saw
	private long _nextEtherCheck;

	// every 100 ms: did a hero press it (its cooldown started again)?
	private void UpdateEtherRunners() {
		var now = Environment.TickCount64;
		if (now < _nextEtherCheck) return;
		_nextEtherCheck = now + 100;
		foreach (var c in Players.GetAllControllers()) {
			if (c == null || c.GetHeroPawn()?.As<CCitadelPlayerPawn>() is not { } pawn) continue;
			var steamId = c.PlayerSteamId;
			var ability = (pawn.AbilityComponent?.Abilities ?? []).FirstOrDefault(a => a != null && a.IsItem && a.AbilityName == EtherRunnersId);
			if (ability == null) { _etherCastSeen.Remove(steamId); continue; }
			var start = ability.CooldownStart;
			if (_etherCastSeen.TryGetValue(steamId, out var last) && start != last && ability.IsOnCooldown) EtherRunnersPressed(c, ability);
			_etherCastSeen[steamId] = start;
		}
	}

	// the slows on the hero go (the Slow Resist alone only hides them while it lasts: a 30 s slow would come back after it): every modifier in
	// GameItems.SlowModifiers (the game's slowing modifiers, from its data: tools/item2tool), or with "slow" in its name. Removed by name, one
	// call per instance, so no modifier object is kept (touching one the game has freed crashes the server).
	private static List<string> PurgeSlows(CCitadelPlayerPawn pawn) {
		var names = (pawn.ModifierProp?.Modifiers ?? []).Select(m => m?.SubclassVData?.Name).OfType<string>()
			.Where(n => GameItems.SlowModifiers.Contains(n) || (n.Contains("slow", StringComparison.OrdinalIgnoreCase)
				&& !n.Contains("immun", StringComparison.OrdinalIgnoreCase) && !n.Contains("resist", StringComparison.OrdinalIgnoreCase) && !n.Contains(EtherRunnersId)))
			.ToList();
		foreach (var n in names) pawn.RemoveModifier(n);
		return names;
	}

	private void EtherRunnersPressed(CCitadelPlayerController c, CCitadelBaseAbility ability) {
		var steamId = c.PlayerSteamId;
		var enhanced = IsEnhanced((steamId, EtherRunnersId));
		var corrupted = (ability.UpgradeBits & 128) != 0;
		var seconds = (float)((ItemsConfig.EtherRunnersSeconds + (enhanced ? ItemsConfig.EtherRunnersEnhancedBonusSeconds : 0) + (corrupted ? ItemsConfig.EtherRunnersCorruptedBonusSeconds : 0))
			* (1 + SavageDurationExtra(steamId) / 100));
		var name = c.PlayerName;
		Timer.NextTick(() => {
			if (PawnOf(steamId) is not { } pawn) return; // (looked up again for the next tick)
			var kv = new KeyValues3();
			kv.SetFloat("duration", seconds);
			var modifier = $"{EtherRunnersId}_buff/ether_runners_aura_fixed/ether_runners_fixed";
			var mod = pawn.AddModifier(modifier, kv, pawn, null, pawn.TeamNum);
			var purged = PurgeSlows(pawn);
			Log($"[ebay] {name}: Ether Runners pressed, +100% Slow Resist for {seconds:0.#}s ({(mod != null ? "modifier " + modifier : "AddModifier \"" + modifier + "\" FAILED")}), "
				+ (purged.Count > 0 ? $"slows removed: {string.Join(", ", purged)}" : "no slow on the hero"));
		});
	}
}
