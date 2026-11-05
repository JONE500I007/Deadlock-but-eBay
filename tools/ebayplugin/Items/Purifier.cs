// Purifier (Vitality, Debuff Reducer's upgrade, active): pressing the item (the game starts its cooldown) removes Bleed, Burn, Disarm and Immobilize
// from the hero and gives +35% Debuff Resist for PurifierSeconds (+ the Enhanced / Corrupted bonus, longer with Duration items). The Debuff Resist is the
// game's own stat, a fixed-value modifier of the hidden helper entry "<item>_buff" (custom_items.json buff_modifier.fixed), the way Ether Runners' buff is
// given. The debuffs removed are the game's own modifiers of those kinds (GameItems.DebuffModifiers, from its data: tools/item2tool).
// Keep the seconds equal to the item's AbilityDuration in custom_items.json.
using DeadworksManaged.Api;
using DeadworksManaged.Api.Sounds;

namespace EBayPlugin;

public partial class EBayPlugin {
	private const string PurifierId = "upgrade_purifier";
	private readonly Dictionary<ulong, float> _purifierCastSeen = []; // SteamID -> the cooldown start we last saw
	private long _nextPurifierCheck;

	// every 100 ms: did a hero press it (its cooldown started again)?
	private void UpdatePurifier() {
		var now = Environment.TickCount64;
		if (now < _nextPurifierCheck) return;
		_nextPurifierCheck = now + 100;
		foreach (var c in Players.GetAllControllers()) {
			if (c == null || c.GetHeroPawn()?.As<CCitadelPlayerPawn>() is not { } pawn) continue;
			var steamId = c.PlayerSteamId;
			var ability = (pawn.AbilityComponent?.Abilities ?? []).FirstOrDefault(a => a != null && a.IsItem && a.AbilityName == PurifierId);
			if (ability == null) { _purifierCastSeen.Remove(steamId); continue; }
			var start = ability.CooldownStart;
			if (_purifierCastSeen.TryGetValue(steamId, out var last) && start != last && ability.IsOnCooldown) PurifierPressed(c, ability);
			_purifierCastSeen[steamId] = start;
		}
	}

	// the hero's modifiers that are one of the four debuffs, removed by name (one call per instance, so no modifier object is kept: touching one the game
	// has freed crashes the server). The kind of each is returned for the log.
	private static List<string> PurgeDebuffs(CCitadelPlayerPawn pawn) {
		var removed = new List<string>();
		var names = (pawn.ModifierProp?.Modifiers ?? []).Select(m => m?.SubclassVData?.Name).OfType<string>().ToList();
		foreach (var n in names) {
			var kind = GameItems.DebuffModifiers.FirstOrDefault(k => k.Value.Contains(n)).Key ?? PatternKind(n);
			if (kind == null || n.Contains(PurifierId)) continue;
			pawn.RemoveModifier(n);
			removed.Add($"{kind}: {n}");
		}
		return removed;
	}

	// debuffs the game's data does not list (modifiers made in code, like Shiv's bleed): recognised by name. Never the holder's own passive machinery or an immunity.
	private static string? PatternKind(string name) {
		var l = name.ToLowerInvariant();
		if (l.Contains("watcher") || l.Contains("tracker") || l.Contains("intrinsic") || l.Contains("immun") || l.Contains("resist")) return null;
		if (l.Contains("bleed") || l.Contains("hemorrhage") || l.Contains("damageovertime") || l.Contains("spade_dot")
			|| l.Contains("shadow_mark_target") || l.Contains("hornet_sting_debuff")) return "Bleed"; // + Drifter's Stalker's Mark and Vindicta's Crow Familiar (their bleed debuffs)
		if (l.Contains("burn") || l.Contains("scorch") || l.Contains("ignite")) return "Burn";
		if (l.Contains("disarm")) return "Disarm";
		if (l.Contains("immobiliz") || l.Contains("rooted")) return "Immobilize";
		return null;
	}

	private void PurifierPressed(CCitadelPlayerController c, CCitadelBaseAbility ability) {
		var steamId = c.PlayerSteamId;
		var enhanced = IsEnhanced((steamId, PurifierId));
		var corrupted = (ability.UpgradeBits & 128) != 0;
		var seconds = (float)((ItemsConfig.PurifierSeconds + (enhanced ? ItemsConfig.PurifierEnhancedBonusSeconds : 0) + (corrupted ? ItemsConfig.PurifierCorruptedBonusSeconds : 0))
			* (1 + SavageDurationExtra(steamId) / 100));
		var name = c.PlayerName;
		Timer.NextTick(() => {
			if (PawnOf(steamId) is not { } pawn) return; // (looked up again for the next tick)
			var kv = new KeyValues3();
			kv.SetFloat("duration", seconds);
			// the buff of the item's version: +35% Debuff Resist, Enhanced +45%, Corrupted +50% (custom_items.json buff_modifier.fixed / fixed_enhanced / fixed_corrupted)
			var variant = corrupted ? "corrupted" : enhanced ? "enhanced" : "fixed";
			var resist = corrupted ? 50 : enhanced ? 45 : 35;
			var modifier = $"{PurifierId}_buff/purifier_aura_{variant}/purifier_{variant}";
			var mod = pawn.AddModifier(modifier, kv, pawn, null, pawn.TeamNum);
			var before = string.Join(", ", (pawn.ModifierProp?.Modifiers ?? []).Select(m => m?.SubclassVData?.Name).OfType<string>().Take(60));
			var purged = PurgeDebuffs(pawn);
			// the item's own cast sound (m_strCastSound) is not heard for this item: the plugin plays Indomitable's cleanse sound itself, to everyone near
			if (ItemsConfig.PurifierSoundEvent.Length > 0) new SoundEvent(ItemsConfig.PurifierSoundEvent) { SourceEntityIndex = pawn.EntityIndex }.Emit(RecipientFilter.All);
			Log($"[ebay] {name}: Purifier sound \"{ItemsConfig.PurifierSoundEvent}\" emitted from entity {pawn.EntityIndex}");
			Log($"[ebay] {name}: Purifier: modifiers on the hero before: {before}");
			Log($"[ebay] {name}: Purifier pressed, +{resist}% Debuff Resist for {seconds:0.#}s ({(mod != null ? "modifier " + modifier : "AddModifier \"" + modifier + "\" FAILED")}), "
				+ (purged.Count > 0 ? $"debuffs removed: {string.Join(", ", purged)}" : "no debuff on the hero"));
		});
	}
}
