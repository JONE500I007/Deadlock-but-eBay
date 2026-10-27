# Deadlock eBay

A Deadlock game mode: the shop can't buy items, only sell them. Random items go up for auction and
everyone in the match bids souls on them by typing `/b 500` in chat (any amount). Highest bid when the timer
ends gets the item and pays everything; everyone else gets 50% of their bid back. A Legendary is guaranteed every 15 minutes.
Players install nothing: it's all in the server plugin.

> Thai: โหมดประมูล item — ร้านค้าซื้อไม่ได้ (ขายได้) item สุ่มขึ้นมาให้ทุกคนลง Souls แข่งกัน พิมพ์ /b 500 ในแชท
> แพ้ได้คืน 50% ชนะจ่ายเต็ม กรอบ icon เขียว = กำลังชนะ, แดง = โดนแซง ผู้เล่นไม่ต้องติดตั้งอะไร

Player / host guide (also in the zip): [server_kit/README.txt](server_kit/README.txt).

## Project layout

| Path | What it is |
|---|---|
| `tools/ebayplugin/EBayPlugin.cs` | Deadworks server plugin: auctions, bids, shop block, HUD panel, config defaults |
| `tools/ebayplugin/Items.g.cs` | Item pool (id, name, tier, slot, icon). **Generated** by `ebaytool items` |
| `tools/ebaytool/` | C# tool: reads the game's items, packs the GameBanana zip |
| `server.cfg` | Dedicated server cvars, copied into the game by the start scripts |
| `server_kit/` | Files that go into the zip: player/host README, `start_ebay_server.bat` |
| `config.json` | Game folder |

## Requirements

- Windows, Deadlock installed (default path: `D:\Steam\steamapps\common\Deadlock`)
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Deadworks installed into the Deadlock folder (the plugin references its `managed\*.dll`)

If Deadlock is somewhere else, change `game_dir` in `config.json`, `DeadlockManagedDir` in
`tools/ebayplugin/EBayPlugin.csproj`, and the path in `start_server.bat`.

## Build

```bat
build.bat              :: item list -> plugin -> Deadworks UI VPK -> out\Deadlock_eBay.zip
build_and_install.bat  :: same, then copies the UI VPK into game\citadel\addons and the plugin into Deadworks' plugins
start_server.bat       :: Deadworks server on port 27016 (join: F7, connect localhost:27016)
mode_ebay.bat          :: only the eBay plugin loads (x10's dll parked in managed\plugins_disabled), then restart the server
mode_x10.bat           :: the other way round, for the Deadlock x10 server
```

`out\Deadlock_eBay.zip` is the GameBanana upload:

```
client/pak92_dir.vpk         optional for players: -> game\citadel\addons (Deadworks client UI = the HUD panel)
client/DEADWORKS_UI_LICENSE.txt
server/EBayPlugin.dll        host: -> game\bin\win64\managed\plugins
server/server.cfg
server/start_ebay_server.bat
README.txt
```

Rebuild after a game update: `Items.g.cs` is regenerated from the new item data.

The client VPK is Deadworks' own client UI addon (the "bootstrap" its launcher installs into
`citadel\deadworks_mods`). The build downloads the current version from `api.deadworks.net/api/bootstrap`,
checks its SHA-256 and caches it in `out\deadworks_ui\` (an offline build reuses the cached one). Rebuild when
Deadworks updates. Its scripts are GPLv3: the license ships next to it, source is
[client-bootstrap](https://github.com/Deadworks-net/deadworks/tree/main/client-bootstrap).
It replaces two Panorama layouts (`hud_hideout`, `citadel_db_page_play`), so it can clash with mods that change those.

## How it works

- **Auction loop** (`OnGameFrame`, game time): only while the match is in progress. First item after
  `FirstAuctionAtClock` on the match clock (1:30), each runs `AuctionSeconds` (30), then `PauseSeconds` (15) until the next.
  A Legendary comes up every `LegendaryEveryMinutes` (15:00, 30:00 ...). Other tier chances
  follow `TierPhases` by match minute (5th weight = T5 Legendaries, which the normal shop doesn't sell);
  an item doesn't repeat within `NoRepeatCount` auctions.
- **Bids**: `[Command("bid", "b")]` creates `/b`, `/bid`, `!b`, `!bid`, `dw_b`, `dw_bid` (the chat line itself is hidden).
  Any amount from `MinBid` up (`MaxBid` 0 = no cap). Souls are taken at once; a player's bids on one item add up.
  Tie = whoever reached the amount first.
- **Who can bid**: a hero that can't use the item can't bid on it (panel says so): imbue items need a skill that
  takes them (`CanImbue`), items with `ERequirementChargedAbility` (Extra Charge, Rapid Recharge, Recharging Rush)
  need a skill with 2+ charges. Both flags come from the game data (`Imbue` / `Need` in `Items.g.cs`).
  You also can't bid on an item you already have, or on a part of an upgrade you already have.
- **Upgrades** (`Parts` in `Items.g.cs`, from `m_vecComponentItems`): winning Improved Spirit while holding Extra Spirit
  replaces it, like the shop (parts are removed before `AddItem`, and put back if the upgrade can't be given).
- **End**: the winner gets the item (`AddItem`). An imbue item that fits more than one skill opens a picker styled
  like the shop's (item header, the hero's 4 skill icons from `SkillIcons`, unusable ones greyed; Tab + click or
  `/imbue 1-4`); after `ImbueChoiceSeconds` it goes on the first
  skill that fits. If it can't be given (no free slot), the winner is refunded in full. Losers get `LoserRefundPercent` back. A match
  that stops mid-auction refunds everything.
- **Shop**: `buyitem`, `buyactiveitem`, `buydependentitem` client commands are blocked (`BlockedBuyCommands`).
  Selling an item won at auction is corrected to `SellRefundPercent` of what was paid, so a cheap win can't be
  sold for its full shop price.
- **Heroes**: each hero only once in the match (`NoDuplicateHeroes`; `DuplicateCheckBothTeams` false = teammates
  only, the game's own rule), with a chat message saying who has it. After the pick, `selecthero` / `changeteam` /
  `jointeam` / `spectate` are blocked (`LockHeroAfterPick`, by SteamID so a reconnect doesn't unlock it).
- **HUD**: Deadworks UI panel `ebay_auction`, one compact row at the bottom centre between the crosshair and the
  skill bar (`PanelBottomPx` above the screen bottom): icon from the game's own shop icons, top bid, your bid,
  status, time bar. Bid buttons (`BidButtons`, default +50 / +250 / +1000) sit left of the skill bar
  (`BidButtonsOffsetX`, `BidButtonsBottomPx`); they're clickable while the mouse is free (holding Tab) and send a
  `bid` UI event that goes through the same `PlaceBid` as `/b`. Per-player colours: green = winning, red = outbid. Players without the Deadworks client UI
  get a HUD banner and chat messages instead.

## Config

`Deadlock\game\bin\win64\configs\EBayPlugin\EBayPlugin.jsonc` is created on first start (the saved file wins
over the defaults in the code). Reload without a restart: `dw_reloadconfig`.

To find out what a shop button sends, set `LogClientCommands` to `true` and watch the server console.

## Not tested yet in a live match

The plugin builds against Deadworks 0.6.2, but these parts depend on game behaviour that can only be checked
in a real match: the shop buy command names, the HUD panel layout, `AddItem` for imbue items, and the sell
refund correction. Check the server console (`[ebay] ...` lines) on the first test.

## Credits

- [ValveResourceFormat](https://github.com/ValveResourceFormat/ValveResourceFormat) - reading Valve files
- Deadworks - Deadlock server plugins and HUD UI
- Deadlock is a game by Valve. This is an unofficial fan mod.
