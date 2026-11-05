Deadlock eBay - Server Kit
==========================
(English below)

ดาวน์โหลดเวอร์ชันล่าสุด / Latest version: https://github.com/JONE500I007/Deadlock-but-eBay-Server/releases

ชุดนี้ใช้เปิดเซิร์ฟเวอร์โหมดประมูล Deadlock eBay บนเครื่องตัวเอง แล้วให้เพื่อนเข้ามาเล่นผ่าน Steam
ไม่ต้องเปิดพอร์ตเราเตอร์

---------------------------------------------------------------
สิ่งที่ต้องมี
---------------------------------------------------------------
1. Windows 10/11 และ Deadlock ที่ติดตั้งผ่าน Steam
2. .NET Runtime 10 (x64)  https://dotnet.microsoft.com/download/dotnet/10.0
   (setup จะเช็กให้ ถ้าไม่มีจะเปิดหน้าดาวน์โหลดให้เอง)
3. Deadworks (ตัวรันเซิร์ฟเวอร์และ plugin ของ Deadlock)  https://deadworks.net/
   setup จะดาวน์โหลดเวอร์ชันล่าสุดจาก GitHub ของ Deadworks ให้เอง (ต้องต่อเน็ต) ไม่ต้องโหลดเอง
   ถ้าดาวน์โหลดไม่ได้: โหลดไฟล์ deadworks-vX.X.X.zip จาก
   https://github.com/Deadworks-net/deadworks/releases  แล้ววางไว้ในโฟลเดอร์นี้
   (ปุ่ม "DOWNLOAD CLIENT" บนหน้าเว็บคือ launcher สำหรับผู้เล่น ไม่ใช่ตัวเซิร์ฟเวอร์)

---------------------------------------------------------------
ติดตั้ง (ครั้งแรก)
---------------------------------------------------------------
1. แตก zip ชุดนี้ไว้ที่ไหนก็ได้ เช่น Desktop\Deadlock_eBay_ServerKit
2. ปิด Deadlock ก่อน แล้วดับเบิลคลิก  setup_server.bat
   มันจะ: หาโฟลเดอร์ Deadlock เอง, ดาวน์โหลดและติดตั้ง Deadworks, ใส่ plugin eBay,
   ใส่แผงประมูลให้เครื่องนี้ (pak92_dir.vpk ถ้ายังไม่มี) และแก้ gameinfo.gi
   ให้เพื่อนเข้าผ่าน Steam ได้ (สำรองไฟล์เดิมเป็น gameinfo.gi.before_ebay)
   ถ้ามี plugin โหมด x10 อยู่ จะย้ายไปไว้ที่ managed\plugins_disabled ให้ (สองโหมดเปิดพร้อมกันไม่ได้)

---------------------------------------------------------------
เปิดเซิร์ฟเวอร์และเข้าเล่น
---------------------------------------------------------------
1. ดับเบิลคลิก  start_ebay_server.bat  รอจนหน้าต่างเซิร์ฟเวอร์โหลดแมพเสร็จ
2. ตัวเองเข้า: เปิด Deadlock -> Settings เปิด "Dev command console"
   -> กด F7 พิมพ์   connect localhost:27016
3. เพื่อนเข้า: ในหน้าต่าง "เซิร์ฟเวอร์" พิมพ์  status  แล้วคัดลอก steamid
   เช่น [A:1:1234567890:12345] ส่งให้เพื่อน
   เพื่อนกด F7 พิมพ์   connect [A:1:1234567890:12345]
   (steamid เปลี่ยนทุกครั้งที่เปิดเซิร์ฟเวอร์ใหม่)
4. แผงประมูล (ไอคอน item, ปุ่ม bid, การ์ดรายละเอียด) ผู้เล่นแต่ละคนต้องมี UI ของ Deadworks:
   ลง Deadlock_eBay.zip จาก GameBanana (mod manager หรือก๊อป pak92_dir.vpk ไปที่ Deadlock\game\citadel\addons)
   หรือเข้าผ่าน Deadworks launcher
   ไม่ลงก็เข้าเล่นได้: ประกาศ item ขึ้นในแชท และ bid โดยพิมพ์ /b 500 ในแชท
5. เกมเริ่มเหมือนแมตช์ปกติ item แรกขึ้นประมูลตอน 1:30 (กติกาทั้งหมดอยู่ใน README.txt)

---------------------------------------------------------------
ตั้งค่าเซิร์ฟเวอร์
---------------------------------------------------------------
ไฟล์: Deadlock\game\bin\win64\configs\EBayPlugin\EBayPlugin.jsonc (สร้างเองตอนเปิดเซิร์ฟครั้งแรก)
แก้แล้วพิมพ์  dw_reloadconfig  ในหน้าต่างเซิร์ฟเวอร์ (ไม่ต้องปิดเปิดใหม่)
ค่าที่ยังไม่มีในไฟล์ พิมพ์เพิ่มเองได้ ค่าที่ไม่ได้ใส่จะใช้ค่าเริ่มต้น
- "AuctionSeconds": 30 / "PauseSeconds": 10   เวลาประมูล / เวลาพักระหว่างชิ้น
- "LoserRefundPercent": 50                      คนแพ้ได้คืนกี่ %
- "LegendaryEveryMinutes": 10                   มี Legendary ทุกกี่นาที
- "EnhancedChancePercent": 25 / "CorruptedChancePercent": 25
- "ItemCardLanguage": "thai"                    การ์ดรายละเอียด item เป็นภาษาไทย ("english" = อังกฤษ)
- "BalanceTeams": true                          ฝั่งที่คนเยอะกว่าเข้าไม่ได้
- "MaxActiveItems": 4                           item กดใช้มีได้สูงสุดกี่ชิ้น (0 = ไม่จำกัด)
- "RespawnTimePercent": 50                      เวลารอเกิดกี่ % ของเกมปกติ (50 = เร็วขึ้น 2 เท่า, 100 = ปกติ)
- "LockHeroAfterPick": true                     เลือกฮีโร่แล้วเปลี่ยนไม่ได้
- "PanelBottomPx" / "PanelOffsetX"              ตำแหน่งแผงประมูล (จากขอบล่าง / จากกลางจอ, ลบ = ซ้าย)
(รายชื่อค่าทั้งหมดอยู่ในส่วนภาษาอังกฤษด้านล่าง)

---------------------------------------------------------------
ปัญหาที่เจอบ่อย
---------------------------------------------------------------
- หลังเกมอัปเดต เปิดเซิร์ฟเวอร์ไม่ได้ / เพื่อนเข้าไม่ได้:
  รัน setup_server.bat ใหม่ (อัปเดต Deadworks และใส่ค่าใน gameinfo.gi กลับ) แล้วโหลด kit เวอร์ชันล่าสุด
- ไม่เห็นแผงประมูล: ผู้เล่นคนนั้นไม่มี UI ของ Deadworks (ดูข้อ 4) แต่ยังพิมพ์ /b 500 ในแชทได้
- จะกลับไปเล่นโหมด x10: ในโฟลเดอร์ Deadlock\game\bin\win64\managed
  ย้าย EBayPlugin.dll จาก plugins ไป plugins_disabled และย้าย X10ServerPlugin.dll จาก plugins_disabled กลับไป plugins
  แล้วเปิดเซิร์ฟด้วย kit ของ x10  (กลับมาเล่น eBay: แค่เปิด start_ebay_server.bat มันสลับให้เอง)
- บรรทัดที่ขึ้นต้นด้วย [ebay] ในหน้าต่างเซิร์ฟคือ log ของ plugin ส่งมาด้วยเวลาแจ้งบั๊ก


=======================================================================
ENGLISH
=======================================================================

This kit runs the Deadlock eBay auction mode on a server on your own PC. Friends join over Steam:
no port forwarding needed.

WHAT YOU NEED
1. Windows 10/11 and Deadlock (Steam).
2. .NET Runtime 10 (x64)  https://dotnet.microsoft.com/download/dotnet/10.0
   (the setup checks it and opens the download page if it's missing)
3. Deadworks (runs Deadlock dedicated servers with plugins)  https://deadworks.net/
   The setup downloads the latest release from Deadworks' GitHub by itself (needs internet).
   If that fails: download deadworks-vX.X.X.zip from https://github.com/Deadworks-net/deadworks/releases
   and put it in this folder. (The site's "DOWNLOAD CLIENT" button is the players' launcher, not the server.)

INSTALL (first time)
1. Extract this kit anywhere, e.g. Desktop\Deadlock_eBay_ServerKit
2. Close Deadlock, then double-click  setup_server.bat
   It finds your Deadlock folder, downloads and installs Deadworks, installs the eBay plugin,
   adds the auction panel for this PC (pak92_dir.vpk, if you don't have it yet) and edits gameinfo.gi
   so friends can join over Steam (backup: gameinfo.gi.before_ebay).
   An x10 mode plugin, if present, is moved to managed\plugins_disabled (the two modes can't run together).

START AND JOIN
1. Double-click  start_ebay_server.bat  and wait until the server window has loaded the map.
2. You: start Deadlock -> Settings -> enable "Dev command console" -> press F7 and type
        connect localhost:27016
3. Friends: in the SERVER window type  status  and copy the steamid, e.g. [A:1:1234567890:12345]
   Friends press F7 and type   connect [A:1:1234567890:12345]
   (the steamid changes every time the server starts)
4. The auction panel (item icon, bid buttons, item cards) needs Deadworks' client UI on each player's PC:
   Deadlock_eBay.zip from GameBanana (mod manager, or copy pak92_dir.vpk into Deadlock\game\citadel\addons),
   or join through the Deadworks launcher. Without it you can still play: auctions show in chat, bid with /b 500.
5. The match starts like a normal match. First auction at 1:30 (all rules: README.txt).

SETTINGS
File: Deadlock\game\bin\win64\configs\EBayPlugin\EBayPlugin.jsonc (made on the first server start).
Edit it, then type  dw_reloadconfig  in the server window (no restart needed).
Settings that aren't in the file yet can be added by hand; the rest keep their defaults.

  AuctionSeconds / PauseSeconds      length of an auction / the break between two (30 / 10)
  FirstAuctionAtClock                match clock of the first auction in seconds (90 = 1:30)
  MinBid / MaxBid                    smallest bid / biggest single bid (0 = no limit)
  LoserRefundPercent                 what losers get back (50)
  SellRefundPercent                  selling an auction item gives back this % of what was paid (50)
  TierPhases                         chance of 800 / 1600 / 3200 / 6400 / Legendary items by match minute
  LegendaryEveryMinutes              a Legendary every N minutes (10, 0 = off)
  EnhancedChancePercent / CorruptedChancePercent   chance of the Enhanced / Corrupted version (25 / 25)
  ExcludedItems                      item ids that never come up
  MaxActiveItems                     active items a player can have, like the shop (4, 0 = no limit)
  RespawnTimePercent                 respawn wait in % of a normal match (50 = twice as fast, 100 = normal)
  PlayerListings, MaxListingsPerPlayer, MaxListingQueue   players selling their own items (on, 3, 12)
  NoDuplicateHeroes, LockHeroAfterPick                    each hero once, no switching after the pick
  BalanceTeams, BalanceCountsBots                         can't join the bigger team (on, bots not counted)
  ItemCardLanguage                   language of the item card on the auction icon: "english" or "thai"
  PanelBottomPx / PanelOffsetX       auction panel position (pixels from the bottom / from the centre, - = left)
  BidButtonsBottomPx / BidButtonsOffsetX, SellButtonBottomPx / SellButtonOffsetX   button positions
  BidButtons                         the bid buttons' amounts ([50, 250, 1000])

PROBLEMS
- After a Deadlock update the server won't start / friends can't join: run setup_server.bat again
  (updates Deadworks, puts the gameinfo.gi lines back) and get the latest kit.
- No auction panel: that player has no Deadworks client UI (see 4). /b 500 in chat still works.
- Back to x10 mode: in Deadlock\game\bin\win64\managed move EBayPlugin.dll from plugins to plugins_disabled
  and X10ServerPlugin.dll from plugins_disabled back to plugins, then start the server with x10's kit.
  (Back to eBay: just run start_ebay_server.bat, it switches by itself.)
- Lines starting with [ebay] in the server window are the plugin's log: send them along when reporting a bug.

Credits: Deadworks (server plugins + HUD UI, https://deadworks.net), ValveResourceFormat.
pak92_dir.vpk is Deadworks' client UI (GPLv3, see DEADWORKS_UI_LICENSE.txt).
Deadlock is a game by Valve. Unofficial fan mod.
