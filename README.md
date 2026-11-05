# Deadlock eBay

A Deadlock game mode: the shop can't buy items, only sell them. Items go up for auction one after another and
everyone in the match bids souls on them (Tab + click the bid buttons, or `/b 500` in chat). Highest bid when the
timer ends gets the item and pays everything; everyone else gets 50% of their bid back. A Legendary is guaranteed
every 10 minutes, auctions can be Enhanced or Corrupted, and players can put their own items up for auction.

It's a [Deadworks](https://deadworks.net) server plugin. Players need nothing to play (chat bidding); the HUD panel
needs Deadworks' client UI.

> ไทย: โหมดประมูล item — ร้านค้าซื้อไม่ได้ (ขายได้) item ขึ้นประมูลทีละชิ้น ทุกคนลง Souls แข่งกัน
> แพ้ได้คืน 50% ชนะจ่ายเต็ม มี Legendary ทุก 10 นาที และเอาของตัวเองลงประมูลได้

- Rules for players: [server_kit/README.txt](server_kit/README.txt)
- Hosting a server: download the Server Kit from
  [Releases](https://github.com/JONE500I007/Deadlock-but-eBay-Server/releases), guide in
  [server_kit/README_SERVER.txt](server_kit/README_SERVER.txt)

## Project layout

| Path | What it is |
|---|---|
| `tools/ebayplugin/EBayPlugin.cs` | The Deadworks server plugin: auctions, bids, shop block, hero/team rules, HUD panels, config |
| `tools/ebayplugin/Items.g.cs` | Item pool, skill icons, charged skills and item cards. **Generated** by `ebaytool items` (not in git) |
| `tools/ebaytool/` | C# tool: reads the game's items, packs the release zips |
| `server_kit/` | What goes into the zips: READMEs, setup / start scripts (PowerShell), Deadworks UI license |
| `server.cfg` | Dedicated server cvars |
| `config.json` | Default game folder, UI VPK file name |
| `local.example.bat` | Copy to `local.bat` and set your Deadlock folder (`DEADLOCK_DIR`) |

## Requirements

- Windows, Deadlock, [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Deadworks installed into the Deadlock folder (the plugin references its `game\bin\win64\managed\*.dll`)

Copy `local.example.bat` to `local.bat` and set `DEADLOCK_DIR` if Deadlock isn't in the default Steam folder.
Building with `dotnet` directly: `dotnet build tools/ebayplugin -p:DEADLOCK_DIR="D:\...\Deadlock"`.

## Build

```bat
build.bat              :: item data from the game -> plugin -> out\Deadlock_eBay.zip + out\Deadlock_eBay_ServerKit.zip
build_and_install.bat  :: same, then copies the UI VPK into game\citadel\addons and the plugin into Deadworks' plugins
start_server.bat       :: Deadworks server on port 27016 (join: F7, connect localhost:27016)
mode_ebay.bat          :: only the eBay plugin loads (another mode's dll parked in managed\plugins_disabled)
mode_x10.bat           :: the other way round, for the author's Deadlock x10 mode
```

Release zips:

```
Deadlock_eBay.zip              players (GameBanana), optional; mod managers install it like any mod
  pak92_dir.vpk                  Deadworks client UI = the HUD panel, -> game\citadel\addons
  DEADWORKS_UI_LICENSE.txt
  README.txt
Deadlock_eBay_ServerKit.zip    hosts (GitHub releases); extract anywhere
  setup_server.bat / .ps1        finds Deadlock, checks .NET 10, installs Deadworks (latest GitHub release),
                                 EBayPlugin.dll, pak92_dir.vpk and the gameinfo.gi lines for joining over Steam;
                                 parks the x10 mode's plugin
  start_ebay_server.bat / .ps1   starts the server (friends: connect <steamid from "status">)
  ebay_common.ps1, EBayPlugin.dll, server.cfg, pak92_dir.vpk, README_SERVER.txt, README.txt
```

Rebuild after a game update: `Items.g.cs` is regenerated from the new item data.

The client VPK is Deadworks' own client UI addon (the "bootstrap" its launcher installs). The build downloads the
current version from `api.deadworks.net/api/bootstrap`, checks its SHA-256 and caches it in `out\deadworks_ui\`.
Its scripts are GPLv3: the license ships next to it, source is
[client-bootstrap](https://github.com/Deadworks-net/deadworks/tree/main/client-bootstrap).

`ebaytool` also has commands for looking inside the game's files while developing:
`dump <ability>` / `dump reqs`, `list <vpk> <text>`, `extract <vpk> <folder> [text]`.

## How it works

- **Auction loop** (`OnGameFrame`, game time, only while the match runs): first item at `FirstAuctionAtClock` (1:30),
  each runs `AuctionSeconds` (30) then `PauseSeconds` (10). Order: a due Legendary (`LegendaryEveryMinutes`), then
  player listings, then a random item by `TierPhases` weights for the match minute (no repeat within `NoRepeatCount`).
  Random items can roll Enhanced / Corrupted (`EnhancedChancePercent`, `CorruptedChancePercent`; Corrupted only for
  items with `m_CorruptedItemInfo`), given with `AddItem(id, enhanced, corrupted)`.
- **Bids**: `[Command("bid", "b")]` (`/b`, `!b`, `dw_b` ...) and the HUD buttons both go through `PlaceBid`. Souls are
  taken at once; bids on one item add up; a tie goes to whoever got there first.
- **Who can bid**: not on an item you have, a part of an upgrade you have, or your own listing; imbue items need a
  skill that takes them (`CanImbue`); items with `ERequirementChargedAbility` (Extra Charge, Rapid Recharge, Recharging
  Rush) need a skill that has charges or gets them from an upgrade (`ChargedSkills`, from the hero ability data).
- **Upgrades** (`Parts`, from `m_vecComponentItems`) replace their parts, like the shop.
- **Active items**: at most `MaxActiveItems` (4), like the shop; `Active` = `m_eAbilityActivation` isn't passive. Full slots block
  the bid, and a winner whose slots filled up meanwhile gets no item and no refund.
- **Imbue items**: a skill picker styled like the shop's (`/imbue 1-4` too), default after `ImbueChoiceSeconds`.
- **Player listings**: "Sell an item" button or `/sell <item>`; the item is queued, keeps its version, and the
  winning bid goes to the seller (`SellerSharePercent`); no bids = gone.
- **Shop**: `buyitem` / `buyactiveitem` / `buydependentitem` are blocked; selling an auction item refunds
  `SellRefundPercent` of what was paid.
- **Respawn**: the game's respawn-time cvars (`citadel_player_spawn_time_*`) set to `RespawnTimePercent` (50) of their
  defaults on every map load.
- **Heroes and teams**: each hero once (`NoDuplicateHeroes`), no switching after the pick (`LockHeroAfterPick`, by
  SteamID), can't join the bigger team (`BalanceTeams`).
- **HUD** (Deadworks UI panels, each sized to its content so game tooltips still work): auction row (icon, top bid,
  your bid, green/red frame, time bar), bid buttons, Sell button, pickers. The auction icon is a button: hover shows
  the item card, a click opens it as its own panel. Cards are made from the game's own data and strings
  (stats, text, Enhanced / Corrupted changes; `ItemCardLanguage` english / thai) on the game's tooltip art.
  Players without the client UI get chat messages and a HUD banner.

## Config

`<Deadlock>\game\bin\win64\configs\EBayPlugin\EBayPlugin.jsonc`, created on first start (the saved file wins over
the defaults in the code; new settings can be added by hand). Reload without a restart: `dw_reloadconfig`.
`LogClientCommands: true` prints every client command (to find out what a game button sends).

## Credits

- [Deadworks](https://deadworks.net) - Deadlock server plugins and HUD UI
- [ValveResourceFormat](https://github.com/ValveResourceFormat/ValveResourceFormat) - reading Valve files
- Deadlock is a game by Valve. This is an unofficial fan mod.
