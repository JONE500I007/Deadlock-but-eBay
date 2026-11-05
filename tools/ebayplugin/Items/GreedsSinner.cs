// Greed's Crate and the Sinner's Sacrifice: the cabinet's souls come as ENeutralTrooperKill, the same source as jungle camps, so they can't be told
// apart by the souls alone. The plugin watches who hits the Sinner's (an entity with "sinner" in its class, name or model) and counts that
// player's ENeutralTrooperKill souls for a few seconds after (OnModifyCurrency). It also logs, once each, the entities a Greed's Crate holder
// damages (class | model), to find the Sinner's real name if "sinner" is not in it.
using DeadworksManaged.Api;

namespace EBayPlugin;

public partial class EBayPlugin {
	private readonly Dictionary<ulong, long> _sinnerHitAt = [];     // SteamID -> Environment.TickCount64 of the last hit on a Sinner's Sacrifice
	private readonly HashSet<string> _greedVictimsSeen = [];

	private void GreedsSinnerWatch(CBaseEntity victim, CTakeDamageInfo info) {
		if (victim.As<CCitadelPlayerPawn>() != null) return;
		var attacker = info.Attacker?.As<CCitadelPlayerPawn>() ?? info.Originator?.As<CCitadelPlayerPawn>();
		if (attacker?.Controller is not { } c) return;
		var designer = victim.DesignerName ?? "";
		var model = victim.ModelName ?? "";
		var name = victim.Name ?? "";
		if (designer.Contains("sinner", StringComparison.OrdinalIgnoreCase) || model.Contains("sinner", StringComparison.OrdinalIgnoreCase) || name.Contains("sinner", StringComparison.OrdinalIgnoreCase)) {
			if (!_sinnerHitAt.ContainsKey(c.PlayerSteamId) && Holds(attacker, GreedsCrateId)) Log($"[ebay] Greed's Crate: hit on the Sinner's Sacrifice ({designer} | {model})");
			_sinnerHitAt[c.PlayerSteamId] = Environment.TickCount64;
			return;
		}
		if (_greedVictimsSeen.Count >= 60) return;
		var key = designer + " | " + model;
		if (_greedVictimsSeen.Contains(key) || !Holds(attacker, GreedsCrateId)) return;
		_greedVictimsSeen.Add(key);
		Log($"[ebay] greed victim {key} (name \"{name}\")");
	}
}
