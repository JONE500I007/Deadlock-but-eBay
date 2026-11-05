// Savage Strike (Vitality): every PunchCount-th punch deals SavageStrikeTruePercent % of its damage as pure damage (the count restarts after
// SavageStrikeResetSeconds without a punch); killing a Hero with a punch gives SavageStrikeBuffPercent % more Heavy melee damage for
// SavageStrikeBuffSeconds (longer with Duration items). Enhanced / Corrupted add their bonuses. Keep the numbers equal to custom_items.json.
using DeadworksManaged.Api;

namespace EBayPlugin;

public partial class EBayPlugin {
	private const string SavageStrikeId = "upgrade_savage_strike";

	private readonly Dictionary<ulong, (int Count, float Last)> _punches = [];   // (match clock, so a pause stops the times)
	private readonly Dictionary<ulong, float> _savageBuffUntil = [];

	private void SavageStrikeHit(CBaseEntity victim, CTakeDamageInfo info) {
		if (info.CitadelDamageType != ECitadelDamageType.Melee) return;
		var attacker = info.Attacker?.As<CCitadelPlayerPawn>() ?? info.Originator?.As<CCitadelPlayerPawn>();
		if (attacker == null || attacker.EntityIndex == victim.EntityIndex || attacker.TeamNum == victim.TeamNum) return;
		if (!Holds(attacker, SavageStrikeId)) return;
		var steamId = attacker.Controller?.PlayerSteamId ?? 0;
		var key = (steamId, SavageStrikeId);
		var enhanced = IsEnhanced(key);
		var corrupted = (attacker.AbilityComponent?.Abilities ?? []).Any(a => a != null && a.AbilityName == SavageStrikeId && (a.UpgradeBits & 128) != 0);
		var now = MatchClock();

		// the buff from a Hero kill: more Heavy melee damage
		if (_savageBuffUntil.TryGetValue(steamId, out var until) && now < until && info.DamageFlags.HasFlag(TakeDamageFlags.HeavyMelee))
			info.Damage *= 1 + (ItemsConfig.SavageStrikeBuffPercent + (enhanced ? ItemsConfig.SavageStrikeEnhancedBuffBonus : 0) + (corrupted ? ItemsConfig.SavageStrikeCorruptedBuffBonus : 0)) / 100f;

		// the punch count: any target counts, it restarts after a while without punching
		_punches.TryGetValue(steamId, out var p);
		if (p.Count > 0 && now - p.Last > ItemsConfig.SavageStrikeResetSeconds) p.Count = 0;
		p.Count++;
		p.Last = now;
		if (p.Count >= ItemsConfig.SavageStrikePunches) {
			p.Count = 0;
			var percent = ItemsConfig.SavageStrikeTruePercent + (enhanced ? ItemsConfig.SavageStrikeEnhancedTrueBonus : 0) + (corrupted ? ItemsConfig.SavageStrikeCorruptedTrueBonus : 0);
			var extra = info.Damage * percent / 100f;
			if (extra > 0) {
				info.Damage -= extra;
				using var pure = new CTakeDamageInfo(extra, attacker, info.Inflictor ?? attacker, info.Ability ?? attacker, 0) { CitadelDamageType = ECitadelDamageType.Pure };
				victim.TakeDamage(pure);
			}
		}
		_punches[steamId] = p;

		// a Hero that dies a moment after the punch: the kill gives the buff
		if (victim.As<CCitadelPlayerPawn>() is { Health: > 0 } hero && hero.Controller is { } vc) {
			var victimSteam = vc.PlayerSteamId;
			var attackerPawnTeam = attacker.TeamNum;
			Timer.Once(250.Milliseconds(), () => {
				var dead = Players.GetAllControllers().FirstOrDefault(c => c != null && c.PlayerSteamId == victimSteam)?.GetHeroPawn()?.As<CCitadelPlayerPawn>();
				if (dead == null || dead.Health > 0) return;
				var seconds = ItemsConfig.SavageStrikeBuffSeconds * (1 + SavageDurationExtra(steamId) / 100);
				_savageBuffUntil[steamId] = MatchClock() + (float)seconds;
				Log($"[ebay] Savage Strike: a kill by punch, +Heavy damage for {seconds:0}s");
			});
		}
	}

	// bonus ability duration % from the hero's items (Superior Duration ...), the same way Powerups Paradox counts it
	private double SavageDurationExtra(ulong steamId) {
		var pawn = Players.GetAllControllers().FirstOrDefault(c => c != null && c.PlayerSteamId == steamId)?.GetHeroPawn()?.As<CCitadelPlayerPawn>();
		if (pawn == null) return 0;
		double extra = 0;
		foreach (var (item, _, itemEnhanced) in HeldItems(pawn))
			if (GameItems.Scaling.TryGetValue(item.Id, out var s)) extra += s.Dur + (itemEnhanced ? s.DurEnhanced : 0);
		return extra;
	}
}
