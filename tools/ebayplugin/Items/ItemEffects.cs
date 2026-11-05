// The custom items' effects (custom_items/custom_items.json, in the players' VPK): the game gives their stats, the plugin does the rest, the same as
// the Item² modes' plugin (these files come from there: Items/*.cs). This file: their settings (eBay config "Items"), what they need from eBay
// (which version of an item a hero holds comes from _variants, the auction's roll), the match clock, the effects that need no file of their own
// (Boundless Stamina's passive, Soul Harvester / Greed's Crate souls, Twice Container, Powerups Paradox) and the hooks that call them all.
using DeadworksManaged.Api;

namespace EBayPlugin;

// the custom items' numbers. Keep them equal to custom_items.json (what the cards show).
public class ItemEffectsConfig {
	public bool Enabled { get; set; } = true; // false = the custom items only give their stats
	// Boundless Stamina: stamina never runs out while it is held, and gravity is this fraction of normal (0.9 = -10%, 0 = off)
	public bool BoundlessInfiniteStamina { get; set; } = true;
	public float BoundlessGravityScale { get; set; } = 0.9f;
	// its active: for BoundlessActiveSeconds (keep it equal to the item's AbilityDuration) the stats per max Stamina (fixed in the VPK:
	// custom_items.json buff_modifier.per_stamina); the numbers below only apply with an older VPK that lacks them
	public float BoundlessActiveSeconds { get; set; } = 25;
	public float BoundlessEnhancedMultiplier { get; set; } = 1.5f;
	public float BoundlessFireRatePerStamina { get; set; } = 5;
	public float BoundlessBulletVelocityPerStamina { get; set; } = 5;
	public float BoundlessWeaponDamagePerStamina { get; set; } = 5;
	public float BoundlessSpiritPowerPerStamina { get; set; } = 5;
	public float BoundlessHealthRegenPerStamina { get; set; } = 2.5f;
	public float BoundlessBulletResistPerStamina { get; set; } = 1;
	public float BoundlessSpiritResistPerStamina { get; set; } = 1;
	public float BoundlessSlowResistPerStamina { get; set; } = 5;
	// Soul Harvester: lane creeps and jungle camps give this % more souls (Enhanced: the second number); sources = ECurrencySource names
	public int SoulHarvesterPercent { get; set; } = 50;
	public int SoulHarvesterEnhancedPercent { get; set; } = 75;
	public List<string> SoulHarvesterSources { get; set; } = ["ELaneTrooperKill", "ENeutralTrooperKill", "EOrbLaneTrooper", "EOrbNeutralTrooper"];
	// Greed's Crate: Crates, Tough Crates, the Sinner's Sacrifice and the Soul Urn give this % more souls (Enhanced: the second number)
	public int GreedsCratePercent { get; set; } = 150;
	public int GreedsCrateEnhancedPercent { get; set; } = 230;
	// the Sinner's souls come as ENeutralTrooperKill (like jungle camps): souls from it this many seconds after a hit on the Sinner's count
	public float GreedsCrateSinnerWindowSeconds { get; set; } = 3;
	public List<string> GreedsCrateSources { get; set; } = ["EBreakablePickup", "EItemCultistSacrifice", "ENeutralWorldPickup", "EOrbTreasureChest", "ETreasureChest"];
	// Twice Container: every Permanent Buff (Buff Container) is given this many times in all (Enhanced: the second number)
	public bool TwiceContainerEnabled { get; set; } = true;
	public int TwiceContainerMultiplier { get; set; } = 2;
	public int TwiceContainerEnhancedMultiplier { get; set; } = 3;
	// Powerups Paradox: every cooldown, PowerupsCount random Powerups for the duration (seconds); Enhanced: longer, recharges faster
	public float PowerupsCooldownSeconds { get; set; } = 160;
	public float PowerupsDurationSeconds { get; set; } = 160;
	public float PowerupsEnhancedCooldownReduction { get; set; } = 30;
	public float PowerupsEnhancedDurationBonus { get; set; } = 40;
	public int PowerupsCount { get; set; } = 2;
	// Phantom Rounds / Arcane Devourer: TrueDamagePercent % of the bullet / Spirit damage is pure damage for TrueDamageSeconds after the press
	public int TrueDamagePercent { get; set; } = 15;
	public int TrueDamageEnhancedBonus { get; set; } = 5;
	public int TrueDamageCorruptedBonus { get; set; } = 10;
	public float TrueDamageSeconds { get; set; } = 15;
	// Black Flash: Heavy Melee +%, extra Spirit damage (% of the hit), a chance for a multiple of the hit, a boost of that chance after a big hit
	public float BlackFlashSoundGapSeconds { get; set; } = 0f;
	public string BlackFlashSoundEvent { get; set; } = "Black.Flash.Hit";
	public int BlackFlashHeavyBonusPercent { get; set; } = 25;
	public int BlackFlashSpiritPercent { get; set; } = 25;
	public int BlackFlashCritChancePercent { get; set; } = 25;
	public float BlackFlashCritMultiplier { get; set; } = 2.5f;
	public int BlackFlashEnhancedHeavyBonus { get; set; } = 10;
	public int BlackFlashEnhancedSpiritPercent { get; set; } = 10;
	public int BlackFlashEnhancedCritChance { get; set; } = 15;
	public int BlackFlashBoostChancePercent { get; set; } = 50;
	public float BlackFlashBoostSeconds { get; set; } = 5;
	public float BlackFlashEnhancedBoostSeconds { get; set; } = 2.5f;
	public float BlackFlashBoostCooldownSeconds { get; set; } = 10;
	public int BlackFlashEnhancedBoostChance { get; set; } = 15;
	// Perfect Deflection: a successful parry gives Stamina, takes seconds off a random skill's cooldown, heals (+ per boon) and gives a Barrier
	public float DeflectionCooldownSeconds { get; set; } = 7;
	public float DeflectionEnhancedCooldownReduction { get; set; } = 1.5f;
	public float DeflectionCorruptedCooldownReduction { get; set; } = 2;
	public float DeflectionStamina { get; set; } = 1;
	public float DeflectionSkillCooldownSeconds { get; set; } = 4;
	public float DeflectionHeal { get; set; } = 200;
	public float DeflectionEnhancedHealBonus { get; set; } = 100;
	public float DeflectionCorruptedHealBonus { get; set; } = 150;
	public float DeflectionHealPerBoon { get; set; } = 7.5f;
	public float DeflectionBarrierSeconds { get; set; } = 10;
	// Savage Strike: every SavageStrikePunches-th punch is SavageStrikeTruePercent % pure damage; a Hero kill by punch gives more Heavy damage
	public int SavageStrikePunches { get; set; } = 4;
	public int SavageStrikeTruePercent { get; set; } = 50;
	public int SavageStrikeEnhancedTrueBonus { get; set; } = 10;
	public int SavageStrikeCorruptedTrueBonus { get; set; } = 20;
	public float SavageStrikeResetSeconds { get; set; } = 10;
	public int SavageStrikeBuffPercent { get; set; } = 25;
	public int SavageStrikeEnhancedBuffBonus { get; set; } = 10;
	public int SavageStrikeCorruptedBuffBonus { get; set; } = 15;
	public float SavageStrikeBuffSeconds { get; set; } = 30;
	// Ether Runners: removes the slows, then +100% Slow Resist for EtherRunnersSeconds (+ the Enhanced / Corrupted seconds, longer with Duration items)
	public float EtherRunnersSeconds { get; set; } = 10;
	public float EtherRunnersEnhancedBonusSeconds { get; set; } = 3;
	public float EtherRunnersCorruptedBonusSeconds { get; set; } = 4;
	// Purifier (Vitality, active): removes Bleed, Burn, Disarm and Immobilize, then +35% Debuff Resist for PurifierSeconds after it is pressed (+ the Enhanced / Corrupted
	// seconds, longer with Duration items). Keep the seconds equal to AbilityDuration in custom_items.json.
	public float PurifierSeconds { get; set; } = 7;
	public float PurifierEnhancedBonusSeconds { get; set; } = 2;
	public float PurifierCorruptedBonusSeconds { get; set; } = 3;
	public string PurifierSoundEvent { get; set; } = "Purifier.Cleanse"; // played when the Purifier is pressed ("" = no sound): Indomitable's cleanse sound files, as an event of the mod (custom_items.json "sounds")
	// Full Counter: a parried punch is dealt back, FullCounterMultiplier x of it as pure damage (Enhanced: + the bonus), at most every FullCounterCooldownSeconds
	public float FullCounterMultiplier { get; set; } = 2;
	public float FullCounterEnhancedMultiplierBonus { get; set; } = 0.5f;
	public float FullCounterCooldownSeconds { get; set; } = 5;
	public string FullCounterSoundEvent { get; set; } = "Full.Counter.Parry"; // played when a parry works ("" = no sound); from custom_items.json "sounds"
	// Full Counter's extra pure damage: this % of the parried hero's current health (Enhanced: + the bonus), and its incoming healing cut by FullCounterHealCutPercent % for FullCounterHealCutSeconds
	public float FullCounterCurrentHealthPercent { get; set; } = 5;
	public float FullCounterCurrentHealthEnhancedBonus { get; set; } = 5;
	public float FullCounterHealCutPercent { get; set; } = 35;
	public float FullCounterHealCutEnhancedBonus { get; set; } = 10;
	public float FullCounterHealCutSeconds { get; set; } = 10;
	public float FullCounterHealCutEnhancedBonusSeconds { get; set; } = 5;
}

public partial class EBayPlugin {
	private ItemEffectsConfig ItemsConfig => Config.Items;

	private static void Log(string line) => Console.WriteLine(line);
	private static string Clock(float s) => $"{(int)s / 60}:{(int)s % 60:00}";

	// ---- which version of an item a hero holds: the auction's roll (Enhanced / Corrupted), kept in _variants; Corrupted is also the game's bit
	private bool IsEnhanced((ulong SteamId, string Item) key) => _variants.TryGetValue(key, out var v) && v.Enhanced;
	private bool IsCorrupted((ulong SteamId, string Item) key) => _variants.TryGetValue(key, out var v) && v.Corrupted;

	private static bool Holds(CCitadelPlayerPawn pawn, string itemId) =>
		(pawn.AbilityComponent?.Abilities ?? []).Any(a => a != null && a.IsItem && a.AbilityName == itemId);

	// the items the hero holds, with whether each is Corrupted / Enhanced
	private List<(ItemInfo Item, bool Corrupted, bool Enhanced)> HeldItems(CCitadelPlayerPawn pawn) {
		var steamId = pawn.Controller?.PlayerSteamId ?? 0;
		var list = new List<(ItemInfo, bool, bool)>();
		foreach (var ability in pawn.AbilityComponent?.Abilities ?? []) {
			if (ability == null || !ability.IsItem || ability.AbilityName is not { } id || !ItemsById.TryGetValue(id, out var item)) continue;
			list.Add((item, (ability.UpgradeBits & 128) != 0, IsEnhanced((steamId, id)))); // ABILITY_UPGRADE_BIT_CORRUPTED
		}
		return list;
	}

	// ---- the match clock the items' timers run on: game time since the match start, without the game time of frames that were not simulated
	// (a pause), so a buff or a cooldown stands still while the game is paused
	private static float _pausedTotal, _lastCurTime, _lastGameStart;

	private static float MatchClock() => Math.Max(0f, GlobalVars.CurTime - GameRules.GameStartTime - _pausedTotal);

	private static void UpdatePause(bool simulating) {
		var now = GlobalVars.CurTime;
		var dt = now - _lastCurTime;
		_lastCurTime = now;
		if (GameRules.GameStartTime != _lastGameStart) { _lastGameStart = GameRules.GameStartTime; _pausedTotal = 0; } // a new match
		if (!simulating && GameRules.GameState == EGameState.GameInProgress && GameRules.GameStartTime > 0 && dt > 0 && dt < 5) _pausedTotal += dt;
	}

	// ---- the hooks (EBayPlugin.cs calls these)
	private void ItemsFrame(bool simulating) {
		UpdatePause(simulating);
		if (!ItemsConfig.Enabled) return;
		UpdateBoundless();
		UpdateBoundlessActive();
		UpdatePowerups();
		UpdateTrueDamage();
		UpdateEtherRunners(); UpdatePurifier();
	}

	private void ItemsAddModifier(AddModifierEvent args) {
		if (!ItemsConfig.Enabled) return;
		PerfectDeflectionParry(args);
		FullCounterParry(args);
		TwiceContainer(args);
	}

	private void ItemsNewMap() {
		_boundlessGravity.Clear(); _boundlessHolders.Clear(); _powerupDue.Clear();
		_boundlessCastSeen.Clear(); _boundlessBuff.Clear(); _etherCastSeen.Clear(); _castSeen.Clear(); _trueUntil.Clear();
		_counterReadyAt.Clear(); _counterPending.Clear(); _lastPunch.Clear(); _deflectionReadyAt.Clear();
		_punches.Clear(); _savageBuffUntil.Clear(); _blackFlashBoostUntil.Clear(); _blackFlashReadyAt.Clear(); _blackFlashSoundReadyAt.Clear();
		_sinnerHitAt.Clear();
	}

	// ---- Boundless Stamina's passive: stamina never runs out while the hero holds it, gravity is lower
	private const string BoundlessId = "upgrade_boundless_stamina";
	private readonly HashSet<int> _boundlessGravity = []; // slots whose gravity this plugin changed
	private readonly HashSet<int> _boundlessHolders = []; // slots of the players who hold it (looked up twice a second)
	private long _nextBoundless, _nextBoundlessScan;

	private void UpdateBoundless() {
		var now = Environment.TickCount64;
		if (now < _nextBoundless) return;
		_nextBoundless = now + 50;
		var scan = now >= _nextBoundlessScan;
		if (scan) { _nextBoundlessScan = now + 500; _boundlessHolders.Clear(); }
		if (!scan && _boundlessHolders.Count == 0 && _boundlessGravity.Count == 0) return; // nobody holds it: nothing to look at
		foreach (var c in Players.GetAllControllers()) {
			if (c == null || (!scan && !_boundlessHolders.Contains(c.Slot) && !_boundlessGravity.Contains(c.Slot))) continue;
			var pawn = c.GetHeroPawn()?.As<CCitadelPlayerPawn>();
			var holds = pawn != null && pawn.Health > 0 && (scan ? Holds(pawn, BoundlessId) : _boundlessHolders.Contains(c.Slot));
			if (holds && scan) _boundlessHolders.Add(c.Slot);
			if (holds) {
				if (ItemsConfig.BoundlessInfiniteStamina && pawn!.AbilityComponent?.ResourceStamina is { } stamina && stamina.CurrentValue < stamina.MaxValue - 0.001f)
					pawn.SetStamina(stamina.MaxValue);
				if (ItemsConfig.BoundlessGravityScale > 0 && Math.Abs(pawn!.GravityScale - ItemsConfig.BoundlessGravityScale) > 0.001f) {
					pawn.SetGravityScale(ItemsConfig.BoundlessGravityScale);
					_boundlessGravity.Add(c.Slot);
				}
			} else if (_boundlessGravity.Remove(c.Slot) && pawn != null)
				pawn.SetGravityScale(1f);
		}
	}

	// ---- Soul Harvester (lane Troopers, Haunt camps) and Greed's Crate (Crates, the Sinner's Sacrifice, the Soul Urn): more souls from those sources.
	// Called from OnModifyCurrency for every souls gain; the extra souls are a gain of their own (it comes back through OnModifyCurrency: skipped).
	private const string SoulHarvesterId = "upgrade_soul_harvester";
	private const string GreedsCrateId = "upgrade_greeds_crate";
	private bool _inSoulBonus;
	private int _soulBonusLogs;

	private void ItemsSoulBonus(ModifyCurrencyEvent args) {
		if (!ItemsConfig.Enabled || _inSoulBonus || args.CurrencyType != ECurrencyType.EGold || args.Amount <= 0 || args.Pawn is not { } pawn) return;
		var source = args.Source.ToString();
		var steamId = pawn.Controller?.PlayerSteamId ?? 0;
		string item; int percent;
		var sinnerHit = source == "ENeutralTrooperKill" && _sinnerHitAt.TryGetValue(steamId, out var sinnerAt) && Environment.TickCount64 - sinnerAt < ItemsConfig.GreedsCrateSinnerWindowSeconds * 1000 && Holds(pawn, GreedsCrateId);
		if (sinnerHit)
			(item, percent) = ("Greed's Crate", IsEnhanced((steamId, GreedsCrateId)) ? ItemsConfig.GreedsCrateEnhancedPercent : ItemsConfig.GreedsCratePercent);
		else if (ItemsConfig.SoulHarvesterSources.Contains(source) && Holds(pawn, SoulHarvesterId))
			(item, percent) = ("Soul Harvester", IsEnhanced((steamId, SoulHarvesterId)) ? ItemsConfig.SoulHarvesterEnhancedPercent : ItemsConfig.SoulHarvesterPercent);
		else if (ItemsConfig.GreedsCrateSources.Contains(source) && Holds(pawn, GreedsCrateId))
			(item, percent) = ("Greed's Crate", IsEnhanced((steamId, GreedsCrateId)) ? ItemsConfig.GreedsCrateEnhancedPercent : ItemsConfig.GreedsCratePercent);
		else return;
		var extra = (int)Math.Round(args.Amount * percent / 100.0);
		if (extra <= 0) return;
		_inSoulBonus = true;
		try { pawn.ModifyCurrency(ECurrencyType.EGold, extra, args.Source, forceGain: true); }
		finally { _inSoulBonus = false; }
		if (_soulBonusLogs++ < 40) Log($"[ebay] {item}: {args.Source} {args.Amount} souls +{extra} ({percent}%)");
	}

	// ---- Twice Container: every Permanent Buff the hero gets (modifier "modifier_permanent_pickup" of a *_permanent_pickup) is added again
	// (x2 in all, x3 Enhanced). The permanent buffs stack on their own, so another copy adds the buff again.
	private const string TwiceContainerId = "upgrade_twice_container";
	private bool _inTwice;

	private void TwiceContainer(AddModifierEvent args) {
		if (_inTwice || !ItemsConfig.TwiceContainerEnabled) return;
		var name = args.ModifierVData?.Name;
		if (name == null || !name.Contains("permanent_pickup", StringComparison.OrdinalIgnoreCase)) return;
		var pawn = args.ModifierProperty?.Owner?.As<CCitadelPlayerPawn>();
		if (pawn == null || !Holds(pawn, TwiceContainerId)) return;
		var slot = pawn.Controller?.Slot ?? -1;
		var designer = args.Caster?.DesignerName;
		var casterName = args.Caster?.Name;
		var team = args.Team;
		var copies = Math.Max(1, IsEnhanced((pawn.Controller?.PlayerSteamId ?? 0, TwiceContainerId)) ? ItemsConfig.TwiceContainerEnhancedMultiplier : ItemsConfig.TwiceContainerMultiplier) - 1;
		// after the game added this one; the hero is looked up again (a kept one may have been freed by the game, and touching it crashes the server)
		Timer.NextTick(() => {
			if (slot < 0 || Players.FromSlot(slot)?.GetHeroPawn()?.As<CCitadelPlayerPawn>() is not { } now) return;
			var names = new List<string>();
			if (!string.IsNullOrEmpty(designer)) names.Add($"{designer}/{name}");
			if (!string.IsNullOrEmpty(casterName)) names.Add($"{casterName}/{name}");
			names.Add(name);
			string? worked = null; // the way of naming that the game took: the other copies use it straight away
			for (var copy = 0; copy < copies; copy++) {
				foreach (var n in worked != null ? [worked] : names.Distinct().ToList()) {
					_inTwice = true;
					try { if (now.AddModifier(n, new KeyValues3(), now, null, team) != null) { worked = n; break; } }
					finally { _inTwice = false; }
				}
				if (worked == null) return;
			}
			Log($"[ebay] Twice Container: permanent buff \"{name}\" given {copies} more time(s)");
		});
	}

	// ---- Powerups Paradox: every cooldown, PowerupsCount random Powerups (Casting, Gun, Movement, Survival: the game's own bridge buffs) for the
	// duration. The cooldown and duration count the hero's Cooldown / Duration items (GameItems.Scaling, from the game's data).
	private const string PowerupsId = "upgrade_powerups_paradox";
	private static readonly string[] PowerupKinds = ["casting", "gun", "movement", "survival"];
	private readonly Dictionary<ulong, float> _powerupDue = []; // SteamID -> match clock of the next Powerups
	private readonly Dictionary<string, string> _powerupModifier = []; // kind -> the modifier name that worked
	private long _nextPowerupCheck;

	private (float Cooldown, float Duration) PowerupTimes(CCitadelPlayerPawn pawn) {
		var enhanced = IsEnhanced((pawn.Controller?.PlayerSteamId ?? 0, PowerupsId));
		var cooldown = ItemsConfig.PowerupsCooldownSeconds - (enhanced ? ItemsConfig.PowerupsEnhancedCooldownReduction : 0);
		var duration = ItemsConfig.PowerupsDurationSeconds + (enhanced ? ItemsConfig.PowerupsEnhancedDurationBonus : 0);
		double keep = 1, extra = 0;
		foreach (var (item, _, itemEnhanced) in HeldItems(pawn))
			if (GameItems.Scaling.TryGetValue(item.Id, out var s)) {
				keep *= 1 - Math.Clamp(s.Cdr + (itemEnhanced ? s.CdrEnhanced : 0), 0, 100) / 100;
				extra += s.Dur + (itemEnhanced ? s.DurEnhanced : 0);
			}
		return (Math.Max(5f, (float)(cooldown * keep)), Math.Max(1f, (float)(duration * (1 + extra / 100))));
	}

	private void UpdatePowerups() {
		var now = Environment.TickCount64;
		if (now < _nextPowerupCheck) return;
		_nextPowerupCheck = now + 250;
		if (GameRules.GameState != EGameState.GameInProgress) return;
		var clock = MatchClock();
		foreach (var c in Players.GetAllControllers()) {
			if (c == null || c.GetHeroPawn()?.As<CCitadelPlayerPawn>() is not { Health: > 0 } pawn || !Holds(pawn, PowerupsId)) continue;
			// the first Powerups come as soon as the item is held; the cooldown runs from each grant
			if (_powerupDue.TryGetValue(c.PlayerSteamId, out var due) && clock < due) continue;
			var (cooldown, duration) = PowerupTimes(pawn);
			GivePowerups(c, pawn, duration);
			_powerupDue[c.PlayerSteamId] = clock + cooldown;
		}
	}

	private void GivePowerups(CCitadelPlayerController c, CCitadelPlayerPawn pawn, float duration) {
		var given = new List<string>();
		foreach (var kind in PowerupKinds.OrderBy(_ => Random.Shared.Next()).Take(Math.Clamp(ItemsConfig.PowerupsCount, 1, PowerupKinds.Length))) {
			// the item carries copies of the game's 4 powerup modifiers; the other names are fallbacks
			var names = new List<string>();
			if (_powerupModifier.TryGetValue(kind, out var known)) names.Add(known);
			names.AddRange([$"{PowerupsId}/{kind}_powerup_pickup", $"{kind}_powerup_pickup/{kind}_powerup_pickup", $"{kind}_powerup_pickup", $"modifier_citadel_powerup_{kind}"]);
			foreach (var name in names.Distinct()) {
				var kv = new KeyValues3();
				kv.SetFloat("duration", duration);
				// (never keep the modifier object: touching it after the game freed it crashes the server)
				if (pawn.AddModifier(name, kv, pawn, null, pawn.TeamNum) == null) continue;
				_powerupModifier[kind] = name;
				given.Add(kind);
				break;
			}
		}
		Log($"[ebay] {c.PlayerName}: Powerups Paradox: {(given.Count > 0 ? string.Join(" + ", given) : "the game wouldn't hand out the Powerups")} for {duration:0}s (match {Clock(MatchClock())})");
		if (given.Count == 0) return;
		var list = string.Join(" + ", given.Select(k => char.ToUpper(k[0]) + k[1..]));
		Chat.PrintToChat(c, Config.ItemCardLanguage == "thai" ? $"[eBay] Powerups Paradox: {list} นาน {duration:0} วิ" : $"[eBay] Powerups Paradox: {list} for {duration:0}s.");
	}
}
