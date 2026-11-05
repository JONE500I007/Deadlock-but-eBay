// Phantom Rounds (bullets) and Arcane Devourer (Spirit damage): active items. Pressing the item starts its cooldown (the game does that);
// the plugin notices it and, for TrueDamageSeconds, turns TrueDamagePercent % of that kind of damage into true damage.
using DeadworksManaged.Api;

namespace EBayPlugin;

public partial class EBayPlugin {
	private const string PhantomRoundsId = "upgrade_phantom_rounds";
	private const string ArcaneDevourerId = "upgrade_arcane_devourer";

	private readonly Dictionary<(ulong, string), float> _castSeen = [];     // (SteamID, item) -> the cooldown start we last saw
	private readonly Dictionary<(ulong, string), float> _trueUntil = [];    // (SteamID, item) -> when the true damage ends (match clock, so a pause stops it)
	private long _nextTrueCheck;

	// every 100 ms: did a hero press one of the two items (its cooldown started again)?
	private void UpdateTrueDamage() {
		var now = Environment.TickCount64;
		if (now < _nextTrueCheck) return;
		_nextTrueCheck = now + 100;
		foreach (var c in Players.GetAllControllers()) {
			if (c == null || c.GetHeroPawn()?.As<CCitadelPlayerPawn>() is not { } pawn) continue;
			var steamId = c.PlayerSteamId;
			foreach (var ability in pawn.AbilityComponent?.Abilities ?? []) {
				if (ability == null || !ability.IsItem || ability.AbilityName is not { } id || (id != PhantomRoundsId && id != ArcaneDevourerId)) continue;
				var key = (steamId, id);
				var start = ability.CooldownStart;
				if (_castSeen.TryGetValue(key, out var last) && start != last && ability.IsOnCooldown) {
					_trueUntil[key] = MatchClock() + ItemsConfig.TrueDamageSeconds;
					Log($"[ebay] {c.PlayerName}: {id} pressed, true damage for {ItemsConfig.TrueDamageSeconds:0}s");
				}
				_castSeen[key] = start;
			}
		}
	}

	private HookResult ItemsTakeDamage(TakeDamageEvent args) {
		if (args.Info != null && args.Entity != null) { BlackFlashHit(args.Entity, args.Info); SavageStrikeHit(args.Entity, args.Info); BoundlessDamage(args.Entity, args.Info); GreedsSinnerWatch(args.Entity, args.Info); FullCounterHit(args.Entity, args.Info); }
		if (_trueUntil.Count == 0) return HookResult.Continue;
		var info = args.Info;
		var victim = args.Entity;
		if (info == null || victim == null || info.CitadelDamageType == ECitadelDamageType.Pure) return HookResult.Continue;
		var itemId = info.CitadelDamageType switch { ECitadelDamageType.Bullet => PhantomRoundsId, ECitadelDamageType.Ability => ArcaneDevourerId, _ => null };
		if (itemId == null) return HookResult.Continue;
		var attacker = info.Attacker?.As<CCitadelPlayerPawn>() ?? info.Originator?.As<CCitadelPlayerPawn>();
		if (attacker == null || attacker.EntityIndex == victim.EntityIndex) return HookResult.Continue;
		var key = (attacker.Controller?.PlayerSteamId ?? 0, itemId);
		if (!_trueUntil.TryGetValue(key, out var until)) return HookResult.Continue;
		if (MatchClock() >= until) { _trueUntil.Remove(key); return HookResult.Continue; }
		var percent = ItemsConfig.TrueDamagePercent + (IsEnhanced(key) ? ItemsConfig.TrueDamageEnhancedBonus : 0) + (IsCorrupted(key) ? ItemsConfig.TrueDamageCorruptedBonus : 0);
		var extra = info.Damage * percent / 100f;
		if (extra <= 0) return HookResult.Continue;
		// that share leaves the shot and is dealt again as Pure damage, which ignores the target's resists
		info.Damage -= extra;
		using var pure = new CTakeDamageInfo(extra, attacker, info.Inflictor ?? attacker, info.Ability ?? attacker, 0) { CitadelDamageType = ECitadelDamageType.Pure };
		victim.TakeDamage(pure);
		return HookResult.Continue;
	}
}
