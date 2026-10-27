DEADLOCK eBay MODE
==================

The shop doesn't sell items. Instead, a random item goes up for auction (from 1:30, a new one every 45s) and
everyone in the match bids souls on it. Highest bid when the timer runs out gets the item.
Late in the match, Legendary items come up too.

  To bid, type in chat:   /b 500      (any amount from 50 up, as many souls as you have)
  With the auction panel: hold Tab and click +50 / +250 / +1000 (left of the skill bar)

- Souls are paid the moment you bid. Your bids on one item add up (/b 200 then /b 300 = 500).
- Win: you get the item and pay everything you bid.
- Lose: you get 50% of your bid back.
- Panel at the bottom centre: item icon, top bid, your bid.
  Green frame = you are winning, red frame = someone bid more than you.
- You can still SELL items. Selling an item you won at auction gives back 50% of what you paid.
- Items get stronger as the match goes on (800-soul items early, 3200/6400 later; cheap ones never vanish).
- A Legendary is guaranteed every 15 minutes (15:00, 30:00, 45:00 ...).
- Each hero can only be picked once, and you can't switch hero (or team) after you pick.
- You can't bid on an item your hero can't use (e.g. Extra Charge without a skill that has charges),
  an item you already have, or a part of an upgrade you already have.
- Upgrades replace their parts like in the shop: win Improved Spirit with Extra Spirit -> Extra Spirit is gone.
- Imbue items (Mystic Expansion, Echo Shard ...): after you win, pick the skill - hold Tab and click,
  or type /imbue 1-4. No pick in 30s = it goes on the first skill that fits.


PLAYERS
-------
To play: nothing to install. Join the eBay server (F7:  connect <address>) and type /b <souls> in chat.
To also see the auction panel (item icon, green/red frame), either:
  - copy client\pak92_dir.vpk into  Deadlock\game\citadel\addons\  and restart the game, or
  - join through the Deadworks launcher (it installs the same thing).
Without it you still get every auction in chat and as a banner, and /b works the same.
client\pak92_dir.vpk is Deadworks' client UI (GPLv3, see client\DEADWORKS_UI_LICENSE.txt,
source: https://github.com/Deadworks-net/deadworks/tree/main/client-bootstrap).


HOST (server)
-------------
Needs Deadworks (Deadlock server plugin loader) installed into your Deadlock folder.
1. server\EBayPlugin.dll        ->  Deadlock\game\bin\win64\managed\plugins\
2. server\server.cfg            ->  Deadlock\game\citadel\cfg\  (or let the start script copy it)
3. server\start_ebay_server.bat ->  Deadlock\game\bin\win64\   (next to deadworks.exe), double-click it
4. Join with F7:  connect localhost:27016

Settings: Deadlock\game\bin\win64\configs\EBayPlugin\EBayPlugin.jsonc (created on first start)
  AuctionSeconds, PauseSeconds, MinBid, MaxBid, LoserRefundPercent, SellRefundPercent,
  TierPhases (which tiers come up at which minute; the 5th number = Legendary), ExcludedItems,
  PanelBottomPx (panel height above the bottom of the screen),
  NoDuplicateHeroes / DuplicateCheckBothTeams, LockHeroAfterPick ...
Type  dw_reloadconfig  in the server window after editing (no restart needed).


ภาษาไทย
-------
ร้านค้าซื้อ item ไม่ได้ จะมี item สุ่มขึ้นมาให้ประมูลเรื่อยๆ (ช่วงท้ายเกมมี Legendary ด้วย)
ทุกคนในเกมลง Souls แข่งกัน หมดเวลาแล้วใครลงเยอะสุดได้ไป
  ลงเงิน: พิมพ์ในแชท   /b 500   (ลงเท่าไรก็ได้ ตั้งแต่ 50 ขึ้นไป ตามที่มี Souls)
  ถ้ามีแผง: กด Tab ค้างแล้วคลิกปุ่ม +50 / +250 / +1000 (ซ้ายของแถบสกิล)
- Souls ถูกหักทันทีที่ลง ลงหลายครั้งยอดจะรวมกัน
- ชนะ: ได้ item และจ่ายเต็มจำนวนที่ลงไป
- แพ้: ได้คืน 50%
- กรอบ icon สีเขียว = เรากำลังชนะ, สีแดง = มีคนลงมากกว่าเรา
- ขาย item ได้ตามปกติ (item ที่ได้จากประมูล ขายได้คืน 50% ของราคาที่จ่ายไป)
- เลือกตัวซ้ำกับคนอื่นไม่ได้ และเลือกแล้วเปลี่ยนตัว (หรือย้ายทีม) ไม่ได้
- item ที่ฮีโร่เราใช้ไม่ได้ (เช่น Extra Charge แต่ไม่มีสกิลที่มี charge), item ที่มีอยู่แล้ว
  หรือ item ที่เป็นส่วนประกอบของ item ที่เรามีแล้ว จะ bid ไม่ได้
- item อัปเกรดจะแทนที่ item ส่วนประกอบเหมือนในร้าน (มี Extra Spirit แล้วได้ Improved Spirit -> Extra Spirit หายไป)
- item ผสานสกิล (Mystic Expansion, Echo Shard ...): ชนะแล้วเลือกสกิล กด Tab ค้างแล้วคลิก หรือพิมพ์ /imbue 1-4
  ไม่เลือกใน 30 วิ จะใส่สกิลแรกที่ใส่ได้ให้

ผู้เล่น: ไม่ต้องลงอะไรก็เล่นได้ เข้าเซิร์ฟแล้วพิมพ์ /b ตามด้วยจำนวน Souls ในแชท
  อยากเห็นแผง icon: ก๊อป client\pak92_dir.vpk ไปที่ Deadlock\game\citadel\addons\ แล้วเปิดเกมใหม่
  (หรือเข้าเซิร์ฟผ่าน Deadworks launcher)
เจ้าของเซิร์ฟ: ต้องมี Deadworks แล้วก๊อปไฟล์ในโฟลเดอร์ server ตามขั้นตอน HOST ด้านบน
