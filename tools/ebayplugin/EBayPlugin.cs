// Deadlock eBay mode (Deadworks plugin)
//  - the shop can't buy items any more, only sell them
//  - a random item (Legendaries too, late game) goes up for auction, everyone in the match bids souls on it: /b 500 in chat
//  - souls are paid when you bid. Highest bid when the timer ends gets the item; everyone else gets LoserRefundPercent back
//  - HUD panel at the bottom centre (Deadworks UI): item icon, top bid, your bid, frame green = you're winning, red = outbid
//  - each hero only once per match, and no hero switching after the pick
// Config: game/bin/win64/configs/EBayPlugin/EBayPlugin.jsonc (created on first load), reload with dw_reloadconfig.
using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;

namespace EBayPlugin;

// one row of the item pool (GameItems.All in Items.g.cs, generated from the game's data by tools/ebaytool)
// Imbue: the winner picks which skill it goes on. Need: what the hero must have (ERequirementChargedAbility ...).
// Parts: the items it's upgraded from (Improved Spirit <- Extra Spirit), which it replaces.
public record ItemInfo(string Id, string Name, int Tier, string Slot, string Icon, bool Imbue = false, string Need = "", string[]? Parts = null);

public class TierPhase {
	// from this match minute on, items are picked with these weights
	public float FromMinute { get; set; }
	// chance weight of T1, T2, T3, T4, T5 items (T5 = Legendaries, not sold in the normal shop)
	public List<int> Weights { get; set; } = [];
}

public class EBayConfig {
	// timing (seconds, game time: stops while the match is paused)
	public float FirstAuctionAtClock { get; set; } = 90; // match clock of the first auction (90 = 1:30)
	public float AuctionSeconds { get; set; } = 30;
	public float PauseSeconds { get; set; } = 15; // after an auction ends, until the next one
	public float ResultSeconds { get; set; } = 5; // how long the panel shows who won
	public float LateBidExtendSeconds { get; set; } = 0; // a bid in the last N seconds sets the timer back to N (0 = off)

	// bids
	public int MinBid { get; set; } = 50;
	public int MaxBid { get; set; } = 0; // most souls in one bid command (0 = no limit, only the souls you have)
	public int LoserRefundPercent { get; set; } = 50;
	// selling an item won at auction gives back this % of what was paid (instead of the shop's sell price,
	// which would let a cheap win be sold for more than it cost)
	public int SellRefundPercent { get; set; } = 50;

	// shop: these client commands are blocked (selling stays allowed). "buyabilityupgrade" (skill points) is not a shop item.
	public bool BlockShopBuying { get; set; } = true;
	public List<string> BlockedBuyCommands { get; set; } = ["buyitem", "buyactiveitem", "buydependentitem"];

	// item pool: tier weights (in %) by match minute, T1..T4 = the 800 / 1600 / 3200 / 6400 souls items, T5 = Legendary.
	// Cheap items never drop to 0. Legendaries come from LegendaryEveryMinutes instead (their weight here is 0).
	public List<TierPhase> TierPhases { get; set; } = [
		new() { FromMinute = 0, Weights = [70, 25, 5, 0, 0] },
		new() { FromMinute = 5, Weights = [55, 30, 12, 3, 0] },
		new() { FromMinute = 10, Weights = [45, 30, 17, 8, 0] },
		new() { FromMinute = 15, Weights = [35, 30, 20, 15, 0] },
		new() { FromMinute = 20, Weights = [25, 30, 25, 20, 0] },
		new() { FromMinute = 25, Weights = [20, 25, 25, 30, 0] },
		new() { FromMinute = 30, Weights = [10, 20, 30, 40, 0] },
	];
	// a Legendary is guaranteed every N match minutes: the first auction after 15:00, 30:00, 45:00 ... (0 = off)
	public float LegendaryEveryMinutes { get; set; } = 15;
	public List<string> ExcludedItems { get; set; } = ["upgrade_goose_egg"];
	public int NoRepeatCount { get; set; } = 8; // an item doesn't come back until this many others had their turn
	// DEBUG: when not empty, auctions use only these items, in order, round and round (item id or English name,
	// e.g. "upgrade_magic_reach" or "Mystic Expansion"). Tiers, ExcludedItems and NoRepeatCount are ignored. Empty = normal.
	public List<string> DebugForceItems { get; set; } = [];

	// display
	public bool ShowPanel { get; set; } = true; // HUD panel (players need the Deadworks client UI)
	// HUD positions: *BottomPx = distance from the bottom of the screen, *OffsetX = from the centre (negative = left)
	public int PanelBottomPx { get; set; } = 280; // auction panel, above the skill bar and its Tab upgrade panel
	public int PanelOffsetX { get; set; } = 0;
	public string PanelHint { get; set; } = "hold Tab + click, or  /b 500  in chat";
	// bid buttons (click them while holding Tab, which frees the mouse); position relative to the screen's bottom centre
	public List<int> BidButtons { get; set; } = [50, 250, 1000];
	public int BidButtonsBottomPx { get; set; } = 40;
	public int BidButtonsOffsetX { get; set; } = -420; // negative = left of centre
	// imbue items (Mystic Expansion, Echo Shard ...): seconds the winner has to pick a skill, then it goes on the first that fits
	public float ImbueChoiceSeconds { get; set; } = 30;
	public int ImbueBottomPx { get; set; } = 410; // the skill picker
	public int ImbueOffsetX { get; set; } = 0;
	public bool AnnounceWithoutPanel { get; set; } = true; // HUD banner + chat for players without the panel

	// heroes: each hero only once (DuplicateCheckBothTeams false = only teammates can't share one, the game's own rule)
	public bool NoDuplicateHeroes { get; set; } = true;
	public bool DuplicateCheckBothTeams { get; set; } = true;
	// after a player has a hero, these commands are blocked (hero switch / team switch / spectate)
	public bool LockHeroAfterPick { get; set; } = true;
	public List<string> BlockedCommandsAfterPick { get; set; } = ["selecthero", "changeteam", "jointeam", "spectate"];

	// print every client command to the server console (to find out what a shop button sends)
	public bool LogClientCommands { get; set; } = false;
}

public class EBayPlugin : DeadworksPluginBase {
	public override string Name => "eBay Auction Mode";

	[PluginConfig]
	public EBayConfig Config { get; set; } = new();

	private const string PanelId = "ebay_auction";
	private static UIPanel Panel => UI.Panel(PanelId);
	private static UIPanel BidsPanel => UI.Panel("ebay_bids");

	private const string Grey = "#8a8f98", Green = "#3fd14a", Red = "#e5484d", Gold = "#f5c542";

	private sealed class Bid { public int Amount; public float At; public int Slot; public string Name = ""; }
	private sealed class Auction {
		public required ItemInfo Item;
		public float EndsAt;
		public readonly Dictionary<ulong, Bid> Bids = []; // by SteamID
		public ulong Leader; // SteamID, 0 = no bids
		public int Top => Leader == 0 ? 0 : Bids[Leader].Amount;
	}

	private Auction? _auction;
	private float _nextAuctionAt; // 0 = not scheduled yet
	private float _resultUntil; // panel shows the result until then (0 = no result showing)
	private int _lastSecond = -1;
	private readonly Queue<string> _recent = [];
	private readonly Random _rng = new();
	// slots that have the current panel layout
	private readonly HashSet<int> _panelSlots = [];
	// SteamID -> items won at auction this map and what was paid for each
	private readonly Dictionary<ulong, Dictionary<string, int>> _won = [];
	private readonly Dictionary<ulong, long> _shopMsgAt = [];
	private bool _changingGold; // our own soul changes, ignored by OnModifyCurrency

	public override void OnLoad(bool isReload) {
		UI.ClientResync += OnClientResync;
		// a bid button was clicked: "bid" event with the amount
		BidsPanel.On("bid", e => {
			if (e.Caller is not { } c || !int.TryParse(e.ArgAt(0), out var amount)) return;
			var error = PlaceBid(c, amount);
			if (error != null) Chat.PrintToChat(c, $"[eBay] {error}");
		});
		// a skill button on the imbue panel: "imbue" event with the skill number
		ImbuePanel.On("imbue", e => {
			if (e.Caller is { } c && int.TryParse(e.ArgAt(0), out var skill)) PickImbue(c, skill);
		});
		Console.WriteLine($"[ebay] loaded ({(isReload ? "reload" : "first load")}), {GameItems.All.Length} items in the pool");
		if (isReload) ApplyConVars();
	}

	public override void OnConfigReloaded() => ApplyConVars();

	// the game's own duplicate rule (teammates); the plugin adds the other team in OnClientConCommand
	private void ApplyConVars() {
		var cvar = ConVar.Find("citadel_allow_duplicate_heroes");
		if (cvar == null) { Console.WriteLine("[ebay] cvar not found: citadel_allow_duplicate_heroes"); return; }
		cvar.SetString(Config.NoDuplicateHeroes ? "0" : "1");
	}

	public override void OnUnload() {
		UI.ClientResync -= OnClientResync;
		foreach (var id in _imbue.Keys.ToList()) ResolveImbue(id, null);
		if (_auction != null) CancelAuction("the plugin was unloaded");
		HidePanel();
	}

	public override void OnStartupServer() {
		// new map: panels and items are gone, bids can't be refunded any more
		_auction = null;
		_nextAuctionAt = _resultUntil = 0;
		_panelSlots.Clear();
		_won.Clear();
		_recent.Clear();
		_legendaries = 0;
		_picked.Clear();
		_imbue.Clear();
		ApplyConVars();
	}

	// the client threw its UI away (hitch): send the panel again on the next second
	private void OnClientResync(int slot) => _panelSlots.Remove(slot);

	public override void OnClientDisconnect(ClientDisconnectedEvent args) => _panelSlots.Remove(args.Slot);

	// ---- auction loop
	public override void OnGameFrame(bool simulating, bool firstTick, bool lastTick) {
		RetryImbueCloses();
		if (!simulating) return;
		var now = GlobalVars.CurTime;
		if (GameRules.GameState != EGameState.GameInProgress) {
			if (_auction != null) CancelAuction("the match is not running");
			_nextAuctionAt = 0;
			return;
		}
		if (_auction == null) {
			if (_resultUntil > 0 && now >= _resultUntil) { HidePanel(); _resultUntil = 0; }
			// first one at FirstAuctionAtClock on the match clock (or that long from now, if the start time is unknown)
			if (_nextAuctionAt == 0) _nextAuctionAt = Math.Max(now, (GameRules.GameStartTime > 0 ? GameRules.GameStartTime : now) + Config.FirstAuctionAtClock);
			else if (now >= _nextAuctionAt) StartAuction(now);
			return;
		}
		if (now >= _auction.EndsAt) { EndAuction(now); return; }
		var second = (int)MathF.Ceiling(_auction.EndsAt - now);
		if (second != _lastSecond) { _lastSecond = second; EverySecond(_auction, now); }
	}

	private void StartAuction(float now) {
		var minute = Math.Max(0, now - GameRules.GameStartTime) / 60f;
		var item = Config.DebugForceItems.Count > 0 ? NextForcedItem() : LegendaryDue(minute) ?? PickItem(minute);
		if (item == null) {
			Console.WriteLine("[ebay] no item to auction (check TierPhases / ExcludedItems)");
			_nextAuctionAt = now + 10;
			return;
		}
		_auction = new Auction { Item = item, EndsAt = now + Config.AuctionSeconds };
		_recent.Enqueue(item.Id);
		while (_recent.Count > Config.NoRepeatCount) _recent.Dequeue();
		_resultUntil = 0;
		_lastSecond = -1;
		_panelSlots.Clear();
		Console.WriteLine($"[ebay] auction: {item.Name} ({item.Id}, T{item.Tier}) at minute {minute:0.0}");
		EverySecond(_auction, now); // shows the panel to everyone who has the Deadworks UI
		Console.WriteLine($"[ebay] panel shown to {_panelSlots.Count} of {Humans().Count()} players (the others have no Deadworks client UI)");

		var tier = item.Tier == 5 ? $"LEGENDARY {item.Slot}" : $"T{item.Tier} {item.Slot}";
		if (item.Tier == 5) Chat.PrintToChatAll($"[eBay] LEGENDARY up for auction: {item.Name}!");
		if (!Config.AnnounceWithoutPanel) return;
		foreach (var c in Humans()) {
			if (_panelSlots.Contains(c.Slot)) continue;
			c.HudAnnounce($"eBay: {item.Name}", $"{tier} - {Config.AuctionSeconds:0}s. Type /b <souls> in chat to bid");
			Chat.PrintToChat(c, $"[eBay] Up for auction: {item.Name} ({tier}), {Config.AuctionSeconds:0}s. Bid: type /b <souls> in chat, e.g. /b 500");
		}
	}

	private int _forcedIndex;

	// DebugForceItems in order, skipping names that aren't items
	private ItemInfo? NextForcedItem() {
		var list = Config.DebugForceItems;
		for (var tries = 0; tries < list.Count; tries++) {
			var key = list[_forcedIndex++ % list.Count].Trim();
			var item = GameItems.All.FirstOrDefault(i => i.Id.Equals(key, StringComparison.OrdinalIgnoreCase) || i.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
			if (item != null) return item;
			Console.WriteLine($"[ebay] DebugForceItems: no item called \"{key}\"");
		}
		return null;
	}

	// Legendaries handed out so far this map (the guaranteed ones)
	private int _legendaries;

	private ItemInfo? LegendaryDue(float minute) {
		if (Config.LegendaryEveryMinutes <= 0 || (int)(minute / Config.LegendaryEveryMinutes) <= _legendaries) return null;
		var pool = GameItems.All.Where(i => i.Tier == 5 && !Config.ExcludedItems.Contains(i.Id)).ToList();
		var fresh = pool.Where(i => !_recent.Contains(i.Id)).ToList();
		if (fresh.Count > 0) pool = fresh;
		if (pool.Count == 0) return null;
		_legendaries++;
		return pool[_rng.Next(pool.Count)];
	}

	private ItemInfo? PickItem(float minute) {
		var phase = Config.TierPhases.Where(p => p.FromMinute <= minute).OrderBy(p => p.FromMinute).LastOrDefault()
			?? Config.TierPhases.FirstOrDefault();
		if (phase == null) return null;
		int Weight(int tier) => tier >= 1 && tier <= phase.Weights.Count ? phase.Weights[tier - 1] : 0;
		var pool = GameItems.All.Where(i => Weight(i.Tier) > 0 && !Config.ExcludedItems.Contains(i.Id)).ToList();
		var fresh = pool.Where(i => !_recent.Contains(i.Id)).ToList();
		if (fresh.Count > 0) pool = fresh;
		if (pool.Count == 0) return null;
		// first the tier (by weight), then any item of that tier
		var tiers = pool.Select(i => i.Tier).Distinct().ToList();
		var roll = _rng.Next(tiers.Sum(Weight));
		var tier = tiers.First(t => (roll -= Weight(t)) < 0);
		var inTier = pool.Where(i => i.Tier == tier).ToList();
		return inTier[_rng.Next(inTier.Count)];
	}

	private void EverySecond(Auction a, float now) {
		var left = Math.Max(0, a.EndsAt - now);
		if (Config.ShowPanel)
			foreach (var c in Humans())
				if (!_panelSlots.Contains(c.Slot) && UI.HasClientBootstrap(c.Slot)) ShowPanel(a, c);
		if (_panelSlots.Count == 0) return;
		var all = PanelFilter();
		Panel.Set(all, "time", $"{Math.Ceiling(left):0}s");
		// the bar slides to the new width in 1s (transition declared on the node)
		Panel.SetStyle(all, "bar", "width", $"{100 * left / Config.AuctionSeconds:0.#}%");
	}

	private void EndAuction(float now) {
		var a = _auction!;
		_auction = null;
		_nextAuctionAt = now + Math.Max(Config.PauseSeconds, 1);
		_resultUntil = now + Config.ResultSeconds;

		// winner: highest bid, earliest wins a tie, must still be here with a hero
		CCitadelPlayerController? winner = null;
		ulong winnerId = 0;
		foreach (var (id, bid) in a.Bids.OrderByDescending(b => b.Value.Amount).ThenBy(b => b.Value.At)) {
			var c = FindPlayer(id);
			if (c?.GetHeroPawn()?.As<CCitadelPlayerPawn>() == null) continue;
			winner = c; winnerId = id;
			break;
		}
		var paid = winnerId == 0 ? 0 : a.Bids[winnerId].Amount;
		var given = false;
		if (winner?.GetHeroPawn()?.As<CCitadelPlayerPawn>() is { } pawn) {
			// imbue item that fits more than one skill: the winner picks (it's handed over then)
			if (a.Item.Imbue && ImbueSlots(pawn, a.Item.Id) is { Count: > 1 } slots) {
				AskImbue(winner, a.Item, paid, slots);
				given = true;
			} else if (given = GiveUpgrade(pawn, winnerId, a.Item.Id)) {
				RecordWin(winnerId, a.Item.Id, paid);
			} else {
				ChangeGold(pawn, paid, ECurrencySource.EItemSale); // couldn't hand it over (no free slot?): full refund
				Chat.PrintToChat(winner, $"[eBay] Couldn't give you {a.Item.Name} (no free item slot?). Your {paid} souls were refunded.");
			}
		}

		// everyone else gets part of their bid back
		var refunds = new Dictionary<ulong, int>();
		foreach (var (id, bid) in a.Bids) {
			if (id == winnerId) continue;
			var back = bid.Amount * Config.LoserRefundPercent / 100;
			var p = FindPlayer(id)?.GetHeroPawn()?.As<CCitadelPlayerPawn>();
			if (p == null || back <= 0) continue;
			ChangeGold(p, back, ECurrencySource.EItemSale);
			refunds[id] = back;
		}

		var result = winner == null ? $"No bids - {a.Item.Name} is gone."
			: given ? $"{winner.PlayerName} won {a.Item.Name} for {paid} souls."
			: $"{winner.PlayerName} won {a.Item.Name} but had no free slot (refunded).";
		Console.WriteLine($"[ebay] {result} ({a.Bids.Count} bidders)");

		// result on the panel, per player
		if (_panelSlots.Count > 0) {
			var all = PanelFilter();
			Panel.Set(all, "time", winner == null ? "NO BIDS" : "SOLD");
			Panel.SetStyle(all, "bar", "width", "0%");
		}
		foreach (var c in Humans()) {
			var id = c.PlayerSteamId;
			var (text, color) = id == winnerId && given ? ("YOU WON!", Green)
				: refunds.TryGetValue(id, out var back) ? ($"Lost - {back} souls back", Red)
				: (winner == null ? "No one bid" : $"Sold to {winner.PlayerName}", Grey);
			if (_panelSlots.Contains(c.Slot)) {
				var to = RecipientFilter.Single(c.Slot);
				Panel.Set(to, "status", text);
				Panel.SetStyle(to, "status", "color", color);
				Panel.SetStyle(to, "frame", "border", $"4px solid {color}");
			} else if (Config.AnnounceWithoutPanel && id == winnerId && given) {
				c.HudAnnounce("You won!", $"{a.Item.Name} for {paid} souls");
			}
			if (refunds.TryGetValue(id, out var r)) Chat.PrintToChat(c, $"[eBay] You lost {a.Item.Name}. {r} souls refunded.");
		}
		Chat.PrintToChatAll($"[eBay] {result}");
	}

	// stop the auction without a winner and give every bid back in full
	private void CancelAuction(string reason) {
		var a = _auction!;
		_auction = null;
		foreach (var (id, bid) in a.Bids)
			if (FindPlayer(id)?.GetHeroPawn()?.As<CCitadelPlayerPawn>() is { } p) ChangeGold(p, bid.Amount, ECurrencySource.EItemSale);
		Console.WriteLine($"[ebay] auction for {a.Item.Name} cancelled ({reason}), {a.Bids.Count} bids refunded");
		HidePanel();
	}

	// items that must be imbued (Echo Shard ...) go on the first skill that takes them
	private static readonly EAbilitySlot[] SignatureSlots = [EAbilitySlot.Signature1, EAbilitySlot.Signature2, EAbilitySlot.Signature3, EAbilitySlot.Signature4];

	private static bool GiveItem(CCitadelPlayerPawn pawn, string item) {
		foreach (var slot in SignatureSlots)
			if (pawn.CanImbue(item, slot)) return pawn.AddItem(item, slot) != null;
		return pawn.AddItem(item) != null;
	}

	private void RecordWin(ulong steamId, string item, int paid) {
		if (!_won.TryGetValue(steamId, out var items)) _won[steamId] = items = [];
		items[item] = paid;
	}

	private static List<EAbilitySlot> ImbueSlots(CCitadelPlayerPawn pawn, string item) =>
		SignatureSlots.Where(s => pawn.CanImbue(item, s)).ToList();

	// ---- upgrades: Extra Spirit -> Improved Spirit -> Boundless Spirit
	private static readonly Dictionary<string, ItemInfo> ItemsById = GameItems.All.ToDictionary(i => i.Id);

	// every item this one is built from, all the way down
	private static IEnumerable<string> AllParts(string id) {
		if (!ItemsById.TryGetValue(id, out var item) || item.Parts == null) yield break;
		foreach (var part in item.Parts) {
			yield return part;
			foreach (var deeper in AllParts(part)) yield return deeper;
		}
	}

	// part -> the items built from it (directly or further up)
	private static readonly Dictionary<string, List<ItemInfo>> UpgradesOf = GameItems.All
		.SelectMany(u => AllParts(u.Id).Distinct().Select(p => (part: p, up: u)))
		.GroupBy(x => x.part).ToDictionary(g => g.Key, g => g.Select(x => x.up).ToList());

	private static bool Owns(CCitadelPlayerPawn pawn, string item) => pawn.AbilityComponent?.FindAbilityByName(item) != null;

	// the upgrade takes the place of its parts, like in the shop. Returns what was removed (to put back if the upgrade fails).
	private List<string> RemoveParts(CCitadelPlayerPawn pawn, ulong steamId, string item) {
		var removed = new List<string>();
		foreach (var part in AllParts(item).Distinct())
			if (Owns(pawn, part) && pawn.RemoveItem(part)) {
				removed.Add(part);
				_won.GetValueOrDefault(steamId)?.Remove(part);
			}
		if (removed.Count > 0) Console.WriteLine($"[ebay] {item} replaces {string.Join(", ", removed)}");
		return removed;
	}

	// hand over the item (replacing its parts); on failure the parts come back
	private bool GiveUpgrade(CCitadelPlayerPawn pawn, ulong steamId, string item, EAbilitySlot? imbueSlot = null) {
		var removed = RemoveParts(pawn, steamId, item);
		var ok = imbueSlot is { } s ? pawn.CanImbue(item, s) && pawn.AddItem(item, s) != null : GiveItem(pawn, item);
		if (!ok) foreach (var part in removed) pawn.AddItem(part);
		return ok;
	}

	// why this hero can't use the item, or null
	private static string? CantUse(CCitadelPlayerPawn pawn, ItemInfo item) {
		if (Owns(pawn, item.Id)) return "you already have it";
		if (UpgradesOf.GetValueOrDefault(item.Id)?.FirstOrDefault(u => Owns(pawn, u.Id)) is { } upgrade)
			return $"you already have {upgrade.Name}, its upgrade";
		if (item.Imbue && ImbueSlots(pawn, item.Id).Count == 0) return "none of your skills can take it";
		if (item.Need == "ERequirementChargedAbility"
			&& !SignatureSlots.Any(s => pawn.GetAbilityBySlot(s)?.As<CCitadelBaseAbility>()?.MaxCharges >= 2))
			return "your hero has no skill with charges";
		return null;
	}

	// ---- imbue items: the winner picks the skill (Tab + click, or /imbue 1-4); after ImbueChoiceSeconds the first one
	private sealed class ImbueChoice { public required ItemInfo Item; public int Paid; public List<EAbilitySlot> Slots = []; }
	private readonly Dictionary<ulong, ImbueChoice> _imbue = []; // by SteamID
	private const string ImbuePanelId = "ebay_imbue";
	private static UIPanel ImbuePanel => UI.Panel(ImbuePanelId);

	private static string SkillList(List<EAbilitySlot> slots) => string.Join(" / ", slots.Select(s => (int)s + 1));

	private void AskImbue(CCitadelPlayerController c, ItemInfo item, int paid, List<EAbilitySlot> slots) {
		var id = c.PlayerSteamId;
		if (_imbue.ContainsKey(id)) ResolveImbue(id, null); // an older choice still open: it takes the default
		var choice = _imbue[id] = new ImbueChoice { Item = item, Paid = paid, Slots = slots };
		var panel = Config.ShowPanel && UI.HasClientBootstrap(c.Slot);
		if (panel && c.GetHeroPawn()?.As<CCitadelPlayerPawn>() is { } pawn) {
			// all 4 skills with their icons, the ones the item can't go on greyed out (like the shop's picker)
			var skills = SignatureSlots.Select(s => {
				var ability = pawn.GetAbilityBySlot(s);
				var name = ability?.SubclassVData?.Name ?? ability?.DesignerName ?? "";
				return ((int)s + 1, GameItems.SkillIcons.GetValueOrDefault(name), slots.Contains(s));
			}).ToList();
			ImbuePanel.BuildLayout(RecipientFilter.Single(c.Slot), ImbueLayout(item, paid, skills));
			_imbueCloseRetries.Remove(c.Slot); // a close still being re-sent would take the new picker down
		}
		Chat.PrintToChat(c, $"[eBay] Pick the skill for {item.Name}: " + (panel ? "hold Tab and click, or " : "")
			+ $"type /imbue {SkillList(slots)} ({Config.ImbueChoiceSeconds:0}s, then it goes on skill {(int)slots[0] + 1}).");
		Timer.Once(((double)Config.ImbueChoiceSeconds).Seconds(), () => {
			if (_imbue.GetValueOrDefault(id) == choice) ResolveImbue(id, null);
		});
	}

	private void PickImbue(CCitadelPlayerController c, int skill) {
		if (!_imbue.TryGetValue(c.PlayerSteamId, out var choice)) { Chat.PrintToChat(c, "[eBay] You have no item waiting for a skill."); return; }
		var slot = (EAbilitySlot)(skill - 1);
		if (!choice.Slots.Contains(slot)) { Chat.PrintToChat(c, $"[eBay] {choice.Item.Name} can go on skill {SkillList(choice.Slots)}."); return; }
		ResolveImbue(c.PlayerSteamId, slot);
	}

	private void ResolveImbue(ulong steamId, EAbilitySlot? slot) {
		if (!_imbue.Remove(steamId, out var choice)) return;
		var c = FindPlayer(steamId);
		if (c == null) {
			Console.WriteLine($"[ebay] imbue {choice.Item.Name}: winner left before picking a skill");
			return; // the item and the souls are gone
		}
		CloseImbuePanel(c.Slot);
		if (c.GetHeroPawn()?.As<CCitadelPlayerPawn>() is not { } pawn) return;
		var target = slot ?? choice.Slots[0];
		var ok = GiveUpgrade(pawn, steamId, choice.Item.Id, target);
		Console.WriteLine($"[ebay] imbue {choice.Item.Name} -> skill {(int)target + 1} ({(slot == null ? "auto" : "picked")}, {(ok ? "ok" : "failed, refunded")})");
		if (ok) {
			RecordWin(steamId, choice.Item.Id, choice.Paid);
			Chat.PrintToChat(c, $"[eBay] {choice.Item.Name} is on skill {(int)target + 1}.");
		} else {
			ChangeGold(pawn, choice.Paid, ECurrencySource.EItemSale);
			Chat.PrintToChat(c, $"[eBay] Couldn't put {choice.Item.Name} on skill {(int)target + 1}. Your {choice.Paid} souls were refunded.");
		}
	}

	// Closing the picker: hide it, destroy it, and send the destroy again for a few seconds. One destroy sometimes
	// doesn't reach the client (seen after a UI hitch) and the picker then stays up after the choice is made.
	private readonly Dictionary<int, int> _imbueCloseRetries = []; // slot -> seconds of re-sending left
	private long _nextImbueRetryAt;

	private void CloseImbuePanel(int slot) {
		var to = RecipientFilter.Single(slot);
		ImbuePanel.SetStyle(to, "box", "visibility", "collapse");
		ImbuePanel.DestroyLayout(to);
		_imbueCloseRetries[slot] = 3;
	}

	private void RetryImbueCloses() {
		var now = Environment.TickCount64;
		if (_imbueCloseRetries.Count == 0 || now < _nextImbueRetryAt) return;
		_nextImbueRetryAt = now + 1000;
		foreach (var slot in _imbueCloseRetries.Keys.ToList()) {
			var c = Players.FromSlot(slot);
			// gone, or waiting on a new choice (its picker must stay)
			if (c == null || _imbue.ContainsKey(c.PlayerSteamId) || --_imbueCloseRetries[slot] < 0) { _imbueCloseRetries.Remove(slot); continue; }
			ImbuePanel.DestroyLayout(RecipientFilter.Single(slot));
		}
	}

	[Command("imbue", Description = "Pick the skill (1-4) for the imbue item you won, e.g. /imbue 2", SuppressChat = true)]
	public void ImbueCommand(Caller caller, int skill) {
		if (caller.Player is { } c) PickImbue(c, skill);
	}

	// ---- bidding: /b 500 or /bid 500 in chat (also !b, and dw_b / dw_bid in the console). Any amount from MinBid up.
	[Command("bid", "b", Description = "Bid souls on the current eBay auction, e.g. /b 500", SuppressChat = true)]
	public void BidCommand(Caller caller, int amount) {
		if (caller.Player is not { } c) { caller.Reply("Only players can bid."); return; }
		var error = PlaceBid(c, amount);
		if (error != null) Chat.PrintToChat(c, $"[eBay] {error}");
	}

	private string? PlaceBid(CCitadelPlayerController c, int amount) {
		var a = _auction;
		if (a == null) return "No item is up for auction right now.";
		if (amount < Config.MinBid) return $"The smallest bid is {Config.MinBid} souls.";
		if (Config.MaxBid > 0 && amount > Config.MaxBid) return $"The biggest bid is {Config.MaxBid} souls at a time.";
		if (c.TeamNum is not (2 or 3) || c.GetHeroPawn()?.As<CCitadelPlayerPawn>() is not { } pawn) return "You need a hero to bid.";
		if (CantUse(pawn, a.Item) is { } why) return $"Your hero can't use {a.Item.Name}: {why}.";
		if (_imbue.TryGetValue(c.PlayerSteamId, out var waiting) && waiting.Item.Id == a.Item.Id)
			return $"You already won {a.Item.Name} - pick its skill first (/imbue).";
		var gold = pawn.GetCurrency(ECurrencyType.EGold);
		if (gold < amount) return $"Not enough souls ({gold}).";
		ChangeGold(pawn, -amount, ECurrencySource.EItemPurchase);

		var now = GlobalVars.CurTime;
		var id = c.PlayerSteamId;
		if (!a.Bids.TryGetValue(id, out var bid)) a.Bids[id] = bid = new Bid();
		bid.Amount += amount;
		bid.At = now;
		bid.Slot = c.Slot;
		bid.Name = c.PlayerName;
		var oldLeader = a.Leader;
		a.Leader = a.Bids.OrderByDescending(b => b.Value.Amount).ThenBy(b => b.Value.At).First().Key;
		if (Config.LateBidExtendSeconds > 0 && a.EndsAt - now < Config.LateBidExtendSeconds) a.EndsAt = now + Config.LateBidExtendSeconds;

		var leaderName = a.Bids[a.Leader].Name;
		if (_panelSlots.Count > 0) Panel.Set(PanelFilter(), "top", $"Top bid: {a.Top} ({leaderName})");
		UpdateStatus(a, c);
		if (!_panelSlots.Contains(c.Slot))
			Chat.PrintToChat(c, $"[eBay] Your bid on {a.Item.Name}: {bid.Amount} souls" + (a.Leader == id ? " - winning!" : $" - top bid is {a.Top}."));
		if (oldLeader != 0 && oldLeader != a.Leader && FindPlayer(oldLeader) is { } outbid) {
			UpdateStatus(a, outbid);
			Chat.PrintToChat(outbid, $"[eBay] Outbid on {a.Item.Name}: {leaderName} bid {a.Top} souls.");
		}
		return null;
	}

	// add/remove souls; checks the result so the totals stay exact
	private void ChangeGold(CCitadelPlayerPawn pawn, int delta, ECurrencySource source) {
		var want = pawn.GetCurrency(ECurrencyType.EGold) + delta;
		_changingGold = true;
		try { pawn.ModifyCurrency(ECurrencyType.EGold, delta, source, forceGain: delta > 0); }
		finally { _changingGold = false; }
		if (pawn.GetCurrency(ECurrencyType.EGold) != want) pawn.SetCurrency(ECurrencyType.EGold, Math.Max(0, want));
	}

	// ---- shop: no buying; selling an auction item refunds SellRefundPercent of what was paid
	public override HookResult OnClientConCommand(ClientConCommandEvent args) {
		var cmd = args.Command?.ToLowerInvariant() ?? "";
		var c = args.Controller;
		if (Config.LogClientCommands)
			Console.WriteLine($"[ebay] cmd from {c?.PlayerName}: {args.Command} {string.Join(' ', args.Args ?? [])}");
		if (c == null) return HookResult.Continue;
		if (HeroRules(c, cmd, args.Args ?? []) == HookResult.Stop) return HookResult.Stop;
		if (!Config.BlockShopBuying || !Config.BlockedBuyCommands.Contains(cmd)) return HookResult.Continue;
		var now = Environment.TickCount64;
		if (!_shopMsgAt.TryGetValue(c.PlayerSteamId, out var last) || now - last > 3000) {
			_shopMsgAt[c.PlayerSteamId] = now;
			Chat.PrintToChat(c, "[eBay] The shop doesn't sell items in eBay mode - win them at the auction! (Selling still works.)");
		}
		return HookResult.Stop;
	}

	// ---- heroes: no duplicates, no switching after the pick
	// SteamID -> hero picked this map (kept across disconnect/reconnect, cleared on map load)
	private readonly Dictionary<ulong, string> _picked = [];

	private HookResult HeroRules(CCitadelPlayerController c, string cmd, string[] args) {
		var steamId = c.PlayerSteamId;
		var onTeam = c.TeamNum is 2 or 3;
		// a player only counts as "picked" while they are really on a team
		if (!onTeam) _picked.Remove(steamId);
		// the hero name is the last argument: "selecthero hero_haze"
		var hero = cmd == "selecthero" && args.Length > 0 && args[^1].StartsWith("hero_", StringComparison.OrdinalIgnoreCase)
			? args[^1].ToLowerInvariant() : null;

		// someone already has it: the game ignores the pick without a word and the pick screen waits, so say who
		if (Config.NoDuplicateHeroes && hero != null) {
			var taker = Players.GetAllControllers().FirstOrDefault(o =>
				o != null && o.Slot != c.Slot && o.TeamNum is 2 or 3 && (Config.DuplicateCheckBothTeams || o.TeamNum == c.TeamNum) && HeroOf(o) == hero);
			if (taker != null) {
				Console.WriteLine($"[ebay] {c.PlayerName} tried {hero}, already played by {taker.PlayerName}");
				Chat.PrintToChat(c, $"[eBay] {taker.PlayerName} is already playing that hero. Please pick another one.");
				return HookResult.Stop;
			}
		}

		// no hero switch after the first pick (by SteamID, survives reconnect; cleared on map load)
		if (Config.LockHeroAfterPick && onTeam && _picked.TryGetValue(steamId, out var pickedHero)) {
			// re-sending the same hero (e.g. after a reconnect) is fine
			if (hero != pickedHero && Config.BlockedCommandsAfterPick.Contains(cmd)) {
				Console.WriteLine($"[ebay] blocked {cmd} from {c.PlayerName} (already playing {pickedHero})");
				Chat.PrintToChat(c, "[eBay] Hero switching is disabled in this match.");
				return HookResult.Stop;
			}
		}
		if (hero != null && onTeam && !_picked.Any(p => p.Key != steamId && p.Value == hero))
			_picked[steamId] = hero;
		return HookResult.Continue;
	}

	// "hero_xxx" the player is playing right now, or null
	private static string? HeroOf(CCitadelPlayerController c) {
		var pawn = c.GetHeroPawn()?.As<CCitadelPlayerPawn>();
		return pawn == null || (int)pawn.HeroID == 0 ? null : "hero_" + pawn.HeroID.ToString().ToLowerInvariant();
	}

	// keep the lock pointing at the hero the player really ended up with
	public override void OnPawnHeroInitialized(CCitadelPlayerPawn pawn) {
		var c = pawn.Controller;
		if (c == null || (int)pawn.HeroID == 0 || c.TeamNum is not (2 or 3)) return;
		_picked[c.PlayerSteamId] = "hero_" + pawn.HeroID.ToString().ToLowerInvariant();
	}

	public override HookResult OnModifyCurrency(ModifyCurrencyEvent args) {
		if (_changingGold || args.CurrencyType != ECurrencyType.EGold || args.Source != ECurrencySource.EItemSale || args.Amount <= 0)
			return HookResult.Continue;
		var c = args.Pawn?.Controller;
		if (c == null || !_won.TryGetValue(c.PlayerSteamId, out var items) || items.Count == 0) return HookResult.Continue;
		// the sold item is gone from the hero right after this: correct the refund on the next tick
		var slot = c.Slot;
		var steamId = c.PlayerSteamId;
		var gotFromShop = args.Amount;
		Timer.NextTick(() => {
			var pawn = Players.FromSlot(slot)?.GetHeroPawn()?.As<CCitadelPlayerPawn>();
			if (pawn == null || pawn.Controller?.PlayerSteamId != steamId) return;
			var sold = items.Keys.FirstOrDefault(i => pawn.AbilityComponent?.FindAbilityByName(i) == null);
			if (sold == null) return; // a normal item was sold
			var refund = items[sold] * Config.SellRefundPercent / 100;
			items.Remove(sold);
			ChangeGold(pawn, refund - gotFromShop, ECurrencySource.EItemSale);
			Console.WriteLine($"[ebay] {pawn.Controller?.PlayerName} sold auction item {sold}: {gotFromShop} -> {refund} souls");
		});
		return HookResult.Continue;
	}

	// ---- HUD panel
	private void ShowPanel(Auction a, CCitadelPlayerController c) {
		var to = RecipientFilter.Single(c.Slot);
		var left = Math.Max(0, a.EndsAt - GlobalVars.CurTime);
		Panel.BuildLayout(to, AuctionRow(a.Item, 100 * left / Config.AuctionSeconds));
		if (Config.BidButtons.Count > 0) BidsPanel.BuildLayout(to, BidButtonsLayout());
		if (a.Leader != 0) Panel.Set(to, "top", $"Top bid: {a.Top} ({a.Bids[a.Leader].Name})");
		Panel.Set(to, "time", $"{Math.Ceiling(left):0}s");
		_panelSlots.Add(c.Slot);
		UpdateStatus(a, c);
	}

	// this player's bid, text and frame colour: green = winning, red = outbid, grey = no bid
	private void UpdateStatus(Auction a, CCitadelPlayerController c) {
		if (!_panelSlots.Contains(c.Slot)) return;
		var to = RecipientFilter.Single(c.Slot);
		var mine = a.Bids.GetValueOrDefault(c.PlayerSteamId);
		var pawn = c.GetHeroPawn()?.As<CCitadelPlayerPawn>();
		var (text, color) = mine == null && pawn != null && CantUse(pawn, a.Item) != null ? ("Your hero can't use this", Grey)
			: mine == null ? ("", Grey)
			: a.Leader == c.PlayerSteamId ? ("WINNING", Green)
			: ("OUTBID", Red);
		Panel.Set(to, "mine", mine == null ? "Your bid: -" : $"Your bid: {mine.Amount}");
		Panel.Set(to, "status", text);
		Panel.SetStyle(to, "status", "color", color);
		Panel.SetStyle(to, "frame", "border", $"4px solid {color}");
	}

	private void HidePanel() {
		if (_panelSlots.Count > 0) {
			Panel.DestroyLayout(PanelFilter());
			BidsPanel.DestroyLayout(PanelFilter());
		}
		_panelSlots.Clear();
	}

	// Each part is its own panel, sized to its content: a full-screen container would sit over the whole HUD and
	// swallow the mouse (no item / skill tooltips while holding Tab). Position: *BottomPx from the bottom of the screen,
	// *OffsetX from the centre (negative = left).

	// bid buttons left of the skill bar, clickable while the mouse is free (holding Tab)
	private UINode BidButtonsLayout() {
		var buttons = UI.Horizontal("bids").WithStyles(
			("horizontal-align", "center"), ("vertical-align", "bottom"), ("margin-bottom", $"{Config.BidButtonsBottomPx}px"),
			("transform", $"translatex({Config.BidButtonsOffsetX}px)"));
		foreach (var amount in Config.BidButtons)
			buttons.Add(GoldButton($"bid{amount}", $"+{amount}", "bid", amount.ToString()));
		return buttons;
	}

	private static UIButton GoldButton(string id, string text, string clickEvent, string arg) =>
		UI.Button(id, text).OnClick(clickEvent, arg)
			.WithStyles(("padding", "6px 12px"), ("margin-right", "6px"), ("background-color", "#1f2937e6"),
				("border", $"2px solid {Gold}"), ("border-radius", "6px"))
			.WithHoverStyles(("background-color", "#3a3f1ee6"))
			.WithPressStyles(("background-color", Gold))
			.WithTextStyles(("font-size", "16px"), ("color", Gold), ("font-weight", "bold"));

	// looks like the shop's imbue picker: item header, "Choose a skill to imbue", the 4 skill icons with their key number
	private UINode ImbueLayout(ItemInfo item, int paid, List<(int Number, string? Icon, bool Fits)> skills) {
		const string Paper = "#e8e4dc";
		var row = UI.Horizontal("skills").WithStyles(("horizontal-align", "center"), ("margin-top", "14px"));
		foreach (var (n, icon, fits) in skills) {
			UINode circle = fits
				? UI.Button($"skill{n}", "").OnClick("imbue", n.ToString())
					.WithHoverStyles(("border", $"3px solid {Gold}"))
					.WithPressStyles(("background-color", Gold))
				: UI.Container($"skill{n}").WithStyles(("opacity", "0.3"));
			circle.WithStyles(("width", "80px"), ("height", "80px"), ("border-radius", "50%"), ("background-color", Paper),
				("border", "3px solid #00000000"), ("horizontal-align", "center"));
			// the skill images are white glyphs: tint them dark and leave a margin, like the shop's picker
			circle.Add(icon != null
				? UI.Image($"skillicon{n}", icon).WithStyles(("width", "58px"), ("height", "58px"),
					("horizontal-align", "center"), ("vertical-align", "center"), ("wash-color", "#2e2c29"))
				: UI.Label($"skillno{n}", n.ToString()).WithStyles(("font-size", "28px"), ("color", "#222222"), ("horizontal-align", "center"), ("vertical-align", "center")));
			row.Add(UI.Vertical($"skillbox{n}").WithStyles(("margin-left", "14px"), ("margin-right", "14px")).Add(
				circle,
				UI.Label($"skillkey{n}", n.ToString()).WithStyles(
					("font-size", "13px"), ("font-weight", "bold"), ("color", "#222222"), ("background-color", fits ? Paper : "#e8e4dc55"),
					("padding", "0px 5px"), ("border-radius", "3px"), ("horizontal-align", "center"), ("margin-top", "-10px"))));
		}
		return UI.Vertical("box").WithStyles(
					("width", "560px"), ("horizontal-align", "center"), ("vertical-align", "bottom"),
					("margin-bottom", $"{Config.ImbueBottomPx}px"), ("transform", $"translatex({Config.ImbueOffsetX}px)"),
					("background-color", "#2d2b27f2"), ("border-radius", "4px"))
				.Add(
					UI.Horizontal("head").WithStyles(("width", "100%"), ("padding", "18px 0px"), ("background-color", "#3a2350"))
						.Add(
							UI.Image("itemicon", item.Icon).WithStyles(("width", "68px"), ("height", "68px"), ("margin-left", "150px")),
							UI.Vertical("itemtext").WithStyles(("margin-left", "14px"), ("vertical-align", "center")).Add(
								UI.Label("itemname", item.Name).WithStyles(("font-size", "24px"), ("font-weight", "bold"), ("color", "#ffffff")),
								UI.Label("itempaid", $"Won for {paid} souls").WithStyles(("font-size", "17px"), ("color", "#f4e27a")))),
					UI.Container("line").WithStyles(("width", "100%"), ("height", "5px"), ("background-color", "#9b5fd0")),
					UI.Label("choose", "Choose a skill to imbue").WithStyles(
						("font-size", "20px"), ("font-weight", "bold"), ("color", "#f3ead8"), ("horizontal-align", "center"), ("margin-top", "18px")),
					row,
					UI.Label("hint", $"hold Tab + click, or /imbue {SkillList(skills.Where(s => s.Fits).Select(s => (EAbilitySlot)(s.Number - 1)).ToList())}"
							+ $"   -   {Config.ImbueChoiceSeconds:0}s, then the first skill")
						.WithStyles(("font-size", "13px"), ("color", "#9a958a"), ("horizontal-align", "center"), ("margin-top", "14px"), ("margin-bottom", "16px")));
	}

	// the auction: one compact row at the bottom centre, between the crosshair and the skill bar:
	// [icon]  name / tier / top bid / your bid + status / time bar / time + hint
	private UINode AuctionRow(ItemInfo item, float barPercent) {
		(string, string)[] small = [("font-size", "14px"), ("color", "#c9d1d9")];
		var hint = Config.PanelHint;
		return UI.Horizontal("auction").WithStyles(
				("horizontal-align", "center"), ("vertical-align", "bottom"), ("margin-bottom", $"{Config.PanelBottomPx}px"),
				("transform", $"translatex({Config.PanelOffsetX}px)"),
				("padding", "8px"), ("background-color", "#0d1117d9"),
				("border-radius", "8px"), ("border", "1px solid #ffffff30"))
			.Add(
				UI.Container("frame").WithStyles(
						("width", "84px"), ("height", "84px"), ("vertical-align", "center"),
						("border", $"4px solid {Grey}"), ("border-radius", "8px"), ("background-color", "#00000099"))
					.Add(UI.Image("icon", item.Icon).WithStyles(("width", "100%"), ("height", "100%"))),
				UI.Vertical("info").WithStyles(("width", "250px"), ("margin-left", "10px"), ("vertical-align", "center"))
					.Add(
						UI.Label("item", item.Name).WithStyles(("font-size", "18px"), ("color", "#ffffff"), ("font-weight", "bold")),
						UI.Label("tier", item.Tier == 5 ? $"LEGENDARY {item.Slot}" : $"Tier {item.Tier} {item.Slot}")
							.WithStyles(("font-size", "13px"), ("color", item.Tier == 5 ? "#ff9f1a" : "#8b949e")),
						UI.Label("top", "No bids yet").WithStyles(("font-size", "16px"), ("color", Gold)),
						UI.Horizontal("minerow").Add(
							UI.Label("mine", "Your bid: -").WithStyles(small),
							UI.Label("status", "").WithStyles(("font-size", "14px"), ("color", Grey), ("font-weight", "bold"), ("margin-left", "8px"))),
						UI.Container("barbg").WithStyles(("width", "100%"), ("height", "5px"), ("margin-top", "4px"), ("background-color", "#ffffff22"))
							.Add(UI.Container("bar").WithStyles(("width", $"{barPercent:0.#}%"), ("height", "100%"), ("background-color", Gold))
								.WithTransition("width", "1s")),
						UI.Horizontal("timerow").Add(
							UI.Label("time", "").WithStyles(("font-size", "14px"), ("color", "#ffffff"), ("font-weight", "bold")),
							UI.Label("hint", hint).WithStyles(("font-size", "13px"), ("color", "#8b949e"), ("margin-left", "10px")))));
	}

	// ---- helpers
	private RecipientFilter PanelFilter() {
		var f = new RecipientFilter();
		foreach (var slot in _panelSlots) f.Add(slot);
		return f;
	}

	private static IEnumerable<CCitadelPlayerController> Humans() =>
		Players.GetAllControllers().Where(c => c != null && !c.IsBot);

	private static CCitadelPlayerController? FindPlayer(ulong steamId) =>
		Humans().FirstOrDefault(c => c.PlayerSteamId == steamId);
}
