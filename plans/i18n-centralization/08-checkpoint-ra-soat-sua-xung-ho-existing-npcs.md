# Checkpoint Chặng 2: Rà soát Toàn diện & Kế hoạch Sửa Xưng hô Toàn bộ Existing NPCs

> **Loại tài liệu:** Checkpoint kiểm định xưng hô & chất lượng thoại trên toàn bộ các mod NPC hiện có (Existing NPCs) trong modpack *Stardew Valley Very Expanded Android*. Ghi đầy đủ mọi phát hiện, số liệu đo đạc, key mẫu bị lỗi và phương án sửa chi tiết để triển khai theo từng lô không sót hạng mục.
> **Mốc Git tham chiếu:** Commit `234f3d03` (`v1.0.8`, 2026-12-14).
> **Phạm vi quét:** Toàn bộ **96 mod** (`76.173` keys) trong `i18n/vi/mods/`, tập trung sâu vào **14 mod NPC hiện có** và đối chiếu chéo với 5 mod mới (chi tiết mod mới nằm ở [07-checkpoint-viet-hoa-not-mod-moi.md](07-checkpoint-viet-hoa-not-mod-moi.md)).
> **Tài liệu chuẩn hóa nền:** [03-quy-tac-dich-va-chong-ai-slop.md](03-quy-tac-dich-va-chong-ai-slop.md), [04-mang-luoi-quan-he-nhan-vat.md](04-mang-luoi-quan-he-nhan-vat.md), `i18n/character-graph.json`, `tools/i18n.py`.

---

## 1. Số liệu Đo đạc Phân bổ Xưng hô Toàn Modpack (Baseline `v1.0.8`)

Thống kê trực tiếp trên `dialogue.json`, `events.json`, `festivals.json` (hoặc tệp JSON đơn với mod nhỏ). Cột **`tôi` (%)** tính trên tổng số lần xuất hiện đại từ ngôi thứ nhất (`tôi, tớ, mình, ta, cháu, em, anh, chị, cô, chú, bác, ông, bà`).

| Mod UniqueID | Nhóm | Tổng key thoại | `tôi` (% ngôi 1) | `tớ` | `mình` | `anh` | `em` | `cháu` | `cậu` | `bạn` | `ta` | Nhận định tổng quan |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| `Rafseazz.RSVCP` | Existing | 15.585 | **3,4%** (1.318) | 28 | 4.618 | 9.416 | 10.016 | 2.183 | 855 | 1.622 | 2.632 | Rất đa dạng; có lỗi cứng `em-anh` ở Maddie/Paula/Alissa, 6 NPC `mình-bạn`, Louie/Torts/Kiwi |
| `FlashShifter.StardewValleyExpandedCP` | Existing | 6.732 | **6,3%** (983) | 119 | 928 | 2.997 | 3.581 | 1.352 | 509 | 699 | 2.072 | Rất đa dạng; có 166 key viết hoa `Anh/Em` giữa câu + lỗi cứng `em-anh`/`chị` ở Olivia/Claire/Sophia/Abigail/Martin + lệch Leah/Penny |
| `Lemurkat.EastScarpNPCs` | Existing | 9.838 | **39,3%** (5.417) | 208 | 931 | 1.322 | 826 | 941 | 457 | **3.117** | 776 | **Nặng nhất nhóm Existing:** đóng khung `tôi-bạn` khắp dàn NPC + spam ~1.032 từ `cưng/cục cưng` ở 8 NPC hôn nhân + teen/elder/sinh vật lệch vai |
| `DN.SnS` | Existing | 4.093 | **21,8%** (1.943) | 30 | 627 | 1.722 | 1.857 | 19 | 883 | 346 | 630 | Mateo & Cirrus tốt; Hector/nhóm Guild dùng `${cậu^cô}$` tới 460 key (vế `cô` nghe sượng với Farmer nữ ngang tuổi) |
| `TenebrousNova.EliDylan.CP` | Existing | 2.363 | **8,2%** (650) | 10 | 355 | 4.461 | 1.375 | 41 | 297 | 224 | 430 | **Lỗi kỹ thuật nặng:** 926 key viết hoa `Anh/Em/Tôi` giữa câu; Eli & Dylan đều xưng `Anh-Em` từ 0 tim; Dylan gọi Eli lúc `cậu ấy` lúc `anh ấy` |
| `Nom0ri.RomRas` | Existing | 1.869 | **17,5%** (624) | 18 | 317 | 296 | 534 | 236 | 96 | 323 | 516 | Lọt `ta – bạn` (`RomRasSVE`) và `em – cưng` (`Magnus.MarriageDialogue`), làm mất khí chất pháp sư cổ điển |
| `7thAxis.LitD.CP` | Existing | 1.078 | **81,1%** (1.278) | 4 | 140 | 14 | 5 | 2 | 714 | 65 | 77 | **Hợp persona** (Sen là tộc bóng tối lịch sự, rụt rè giống Krobus — khuyến nghị giữ nguyên) |
| `Solariaze.ChildhoodSweetheartCaroline` | Existing | 1.022 | **2,2%** (45) | 571 | 466 | 92 | 635 | 2 | 484 | 7 | 66 | **Rất tốt** (`tớ – cậu` thuở nhỏ → `em – ${anh^chị}$`); chỉ soát nhẹ 15 key có chữ `anh` không có `${}` |
| `SoftPandaBoi.ClintReforged` | Existing | 282 | **35,9%** (117) | 1 | 26 | 94 | 64 | 0 | 65 | 6 | 5 | **Hợp persona** (`tôi – cậu` lúc rụt rè → `anh – em` khi hẹn hò/cưới — giữ nguyên) |
| `TheFrenchDodo.RodneyOBrien` | Existing | 763 | **53,0%** (819) | 3 | 117 | 192 | 103 | 31 | 352 | 33 | 35 | Nhà văn trung niên, chú của Elliott (`tôi – cậu` → `anh – em`); giữ hoặc chuyển `tôi – cậu` sang ấm hơn khi thân, tránh nhảy `chú – cháu` → `anh – em` |
| `Bagi.Nora.CP` | Existing | 883 | **18,2%** (355) | 938 | 197 | 88 | 32 | 48 | 582 | 36 | 26 | **Ổn** (`tớ – cậu` sôi nổi); chỉ soát nhẹ chỗ lẫn `tôi` ở 0 tim và nhánh hôn nhân/hẹn hò |
| `ZoeDoll.NPCLeilani` | Existing | 186 | **29,0%** (62) | 0 | 16 | 9 | 20 | 29 | 21 | 2 | 2 | **Lệch vai với chồng (Pika):** lẫn `tôi – cậu` và `chị – em` trong khi Pika bên RSV xưng `chú – cháu` |
| `mistyspring.GiEXredux` | Existing | 804 | **46,8%** (237) | 0 | 28 | 17 | 18 | 43 | 94 | 28 | 33 | Javi (`tôi – cậu` phóng khoáng — ổn, có thể nâng nhẹ sang `tớ – cậu` ở tim cao) |
| `DH.Kiyuga.Characters` | Existing | 521 | **40,8%** (315) | 0 | 58 | 14 | 6 | 82 | 119 | 9 | 24 | **Lệch cụm tuổi tác:** Julia xưng `bà – cháu`, nhưng Anderson & Arthur (tự nhận mình già) lại xưng `tôi – cậu` |
| *Đối chiếu: 5 mod mới* | *New* | *8.510* | *3,1%–63,6%* | *826* | *1.059* | *3.767* | *1.986* | *565* | *2.567* | *935* | *576* | *Xử lý ở Chặng 1 (Plan 07)* |

---

## 2. Phân loại Đầy đủ 5 Nhóm Vấn đề & Phương án Sửa chi tiết

### NHÓM 1 (P0 — Nghiêm trọng nhất): Lỗi Kỹ thuật Viết hoa & Vỡ Giới tính Farmer

Các lỗi này hiển thị sai trực tiếp trước mặt người chơi (đặc biệt khi chơi Farmer nữ hoặc khi đọc thoại bị viết hoa `Anh/Em` giữa câu do regex cũ).

#### 1.1. `TenebrousNova.EliDylan.CP` — 926 key viết hoa `Anh/Em/Tôi` giữa câu + lệch xưng hô anh em
- **Số liệu chính xác theo tệp:**
  - `dialogue.json`: **753 / 1.093 keys** bị viết hoa giữa câu (`Anh`, `Em`, `Tôi`).
  - `misc.json`: **80 / 287 keys** (VD: `Betas.NovaEli.KillLavaCrab.1`: *"Em vừa tiết kiệm cho Anh khối công sức đấy!"*).
  - `festivals.json`: **76 / 148 keys** (VD: `Core.NovaDylan.EggFestivalDialogue`).
  - `items-locations.json`: **16 / 227 keys** (một số là tên vật phẩm viết hoa Title Case hợp lệ như `Core.Items.Bluffshroom`: *Nấm ‘Đừng Tin Tôi’* — cần loại trừ khỏi quy tắc hạ chữ hoa!).
  - `quests-mail.json`: **1 / 36 keys** (`CT.NovaEli.elliott_writing_letter1`: *"Elliott đã viết thư cho cả Dylan VÀ Anh!"*).
- **Vấn đề persona & quan hệ kèm theo:**
  - Cả **Eli** (anh trai, hướng ngoại) lẫn **Dylan** (em trai, hướng nội, ít giao tiếp) đều bị ép xưng **`Anh – Em`** ngay từ mốc **0–4 tim** (`Core.NovaEli.0-4.1`: *"Nghề nghiệp của Anh à? Anh là một nhà động vật học bí ẩn..."*; `Core.NovaDylan.0-4.10`: *"Tại sao Anh lại bị đau nửa đầu liên tục à? Ừm, tất cả những gì Anh có chỉ là sự nghi ngờ thôi."*).
  - Trong lời Dylan nói về anh trai Eli bị nhảy ngôi: `Core.NovaDylan.0-4.18` gọi Eli là **`Cậu ấy`**, ngay câu sau `Core.NovaDylan.0-4.19` lại gọi Eli là **`anh ấy`** (*"Eli có kể với Em về cách anh ấy ép bọn Anh nuôi Soot chưa?"*).
  - Tường thuật Soot (`CC.Soot.Dialogue.1`) vẫn dùng `nhìn bạn ... khi bạn vuốt ve` hơi máy móc.
- **Phương án sửa:**
  1. Hạ toàn bộ chữ hoa `Anh` / `Em` / `Tôi` / `Cậu` giữa câu (loại trừ đầu câu, sau `#$b#`/`#$e#`/`...`/dấu kết câu và tên riêng/tên vật phẩm Title Case).
  2. Tách persona hai anh em cho ra nét riêng:
     - **Eli (`Nova.Eli`)**: hướng ngoại, nhiệt tình, hay đùa → **`tớ – cậu`** (hoặc **`anh – em`** từ mức thân nếu muốn giữ vai đàn anh trẻ, nhưng tuyệt đối hạ chữ hoa và tách bạch 0–4 tim).
     - **Dylan (`Nova.Dylan`)**: hướng nội, khép kín, hay đau đầu → **`tôi – cậu`** ở 0–4 tim → **`tớ – cậu`** từ 6+ tim khi mở lòng (hợp đúng hồ sơ `04-mang-luoi-quan-he-nhan-vat.md`).
  3. Chuẩn hóa **100% chỗ Dylan nhắc tới Eli** thành **`anh Eli / anh ấy`** (không gọi anh trai là `cậu ấy`), và Eli gọi Dylan là **`em trai / thằng bé / Dylan`**.
  4. Rà soát và lược `bạn` trong đoạn tường thuật hành động của `CC.Soot.*`.

#### 1.2. `FlashShifter.StardewValleyExpandedCP` — 166 key viết hoa giữa câu + vỡ giới tính cứng ở 5 NPC
- **Lỗi A — Viết hoa `Anh / Em` giữa câu (166 keys trên 3 tệp):**
  - `dialogue.json` (**117 keys**): `Claire` (**53**), `Lance` (**35**), `Sophia` (**27**), `Victor` (**2**).
    - Mẫu lỗi: `Claire.funLeave.12`: *"Mùi của bữa sáng đánh thức Anh? Vâng, hãy ăn đi! ... Em đã làm theo cách anh thích"*; `Lance.funLeave.Spring_10`: *"Jolyne đã yêu cầu Anh hôm nay. Em biết Anh sẽ ở đâu."*
  - `misc.json` (**46 keys**): `Claire` (**28**), `Lance` (**8**), `Sophia` (**8**), `Edmund` (**1**), `Olivia` (**1**).
  - `items-locations.json` (**3 keys**): `Sophia` (**2**), `Lance` (**1**).
- **Lỗi B — Khóa cứng `em – anh` (bỏ quên `${anh^chị}$`) trên NPC nữ hẹn hò/cưới được:**
  - **Olivia (`113` keys toàn mod / `51` keys ở `dialogue.json`):** Trước cưới xưng **`cô – cháu`** (289 `cô`, 196 `cháu`), sang hẹn hò/cưới nhảy đột ngột sang **`em – anh` cứng** không chia giới tính (`Olivia.Fri.001`: *"Em sẽ gặp được anh ở đó..."*; `Olivia.12hearts1.01`: *"Chào buổi sáng, anh yêu."* ; `Olivia.Marriage.002`: *"Gặp anh sau nhé anh yêu!"*).
    - **Giải pháp:** Chuyển toàn bộ nhánh yêu/cưới của Olivia sang **`em – ${anh^chị}$`** hoặc **`chị – em`** (phương án **`chị – em`** rất hợp khí chất quý bà chín chắn của Olivia, tránh cú sốc chuyển từ `cô – cháu` sang `em – anh`, đồng thời trung tính an toàn cho cả Farmer Nam & Nữ).
  - **Claire (`72` keys toàn mod / `51` keys ở `dialogue.json`):** Lúc thường & một phần hôn nhân xưng **`chị – em`** (`Claire.MarriageDialogue.006`: *"Đừng lo lắng, chị sẽ chăm sóc nó"*), nhưng rải rác `Claire.MarriageDialogue.005`, `Claire.funLeave.*` lại đổi sang **`em – anh` cứng** (*"Mùi của bữa sáng đánh thức Anh?... Em đã làm theo cách anh thích"*). Lưu ý loại trừ các key mà NPC nam khác nói trong event Claire như `Claire.14hearts3.Victor` / `Claire.14hearts3.Elliott`.
    - **Giải pháp:** Chốt nhất quán **`chị – em`** xuyên suốt từ 0 tim tới hôn nhân + hạ toàn bộ chữ hoa `Anh` giữa câu.
  - **Sophia (`12` keys toàn mod / `5` keys ở `dialogue.json`):** Phần lớn Sophia chia rất tốt (`94` `${}` + `158` `^`), nhưng còn sót các sự kiện 12–14 tim gọi cứng `anh` (`Sophia.12hearts1.01`: *"Chào buổi sáng, anh!"*).
    - **Giải pháp:** Bổ sung `${anh^chị}$` vào đủ 12 key sót + hạ chữ hoa ở 27+8 key `funLeave`.
  - **Abigail mở rộng của SVE (`10` keys):** Các cảnh 12–14 tim SVE gọi cứng `anh / anh yêu` (`Abigail.12hearts.02`: *"Ồ, chào anh yêu!"*; `Abigail.14hearts.10`: *"Em chỉ có thể chọn nó hoặc anh, phải không..."*).
    - **Giải pháp:** Chuyển sang **`em – ${anh^chị}$`** khớp với Abigail Vanilla & các nhánh khác.
- **Lỗi C — `Martin` gọi cứng Player là `chị` (`21` keys toàn mod / `16` keys ở `dialogue.json`):**
  - Martin là nhân viên thiếu niên (có 45 key đã dùng `${anh^chị}$`), nhưng còn 16–21 key bị gọi cứng là **`chị`** bất kể giới tính Farmer (`Martin.2hearts.14`: *"Uh. Cảm ơn chị vì đã giúp đỡ em."*; `Martin.8hearts.10`: *"Có một số thứ em muốn nói với chị."*). Lưu ý phân biệt với câu Martin gọi **chị Claire** (`Martin.6hearts.15`: *"Em lo lắng cho chị Claire"* — phải GIỮ NGUYÊN!).
  - **Giải pháp:** Chỉ đổi các chỗ Martin gọi Player thành **`${anh^chị}$`**, giữ nguyên `chị Claire`.

#### 1.3. `Rafseazz.RSVCP` — Vỡ giới tính cứng `em – anh` ở Maddie, Paula và Alissa
- **Maddie (hôn nhân `58` keys toàn mod / `54–65` keys trong `Maddie.MarriageDialogue.*`):**
  - Trước cưới xưng **`chị – em`** (`Maddie.Dialogue.Introduction`: *"Chị chưa thấy em ở quanh đây bao giờ"*).
  - Sau cưới đảo sang **`em – anh` cứng** không có `${anh^chị}$` (`Maddie.MarriageDialogue.Bad_1`: *"Ờm, anh là ai mà bảo em đừng ra ngoài?"*; `Bad_2`: *"Anh hết thuốc chữa thật luôn!"*; `Bad_3`: *"Nếu biết lấy anh rồi sẽ thế này..."*).
  - **Giải pháp:** Đổi toàn bộ `Maddie.MarriageDialogue.*` sang **`chị – em`** (nhất quán với tính cách nhà khoa học đàn chị sắc sảo) HOẶC **`em – ${anh^chị}$`** nếu muốn giữ sắc thái dịu lại sau cưới.
- **Paula (hôn nhân `53` keys lọc chéo / `76` keys có `anh` trong `Paula.MarriageDialogue.*`):**
  - Trước cưới xưng **`chị – em`** (149 `chị`), sau cưới nhảy sang **`em – anh` cứng** (`Paula.MarriageDialogue.Bad_3`: *"Anh thay đổi rồi, @..."*; `Bad_4`: *"%Paula không để ý đến anh... Anh cần gì sao?"*; `Bad_5`: *"Anh đổ mồ hôi nhiều quá."*).
  - **Giải pháp:** Tương tự Maddie — đổi sang **`em – ${anh^chị}$`** hoặc chốt nhất quán **`chị – em`** (đồng thời bỏ `đến anh` trong tường thuật `%Paula...`).
- **Alissa (sót `5–7` keys trong `Alissa.MarriageDialogue.Bad_0..4`):**
  - Toàn bộ 95+ key hôn nhân khác của Alissa đều dùng `${anh^chị}$` rất chuẩn, chỉ sót 5–7 key lời bài hát/cãi nhau (`Alissa.MarriageDialogue.Bad_0`: *"cảm giác khi anh rời xa em..."*, `Bad_1`, `Bad_2`).
  - **Giải pháp:** Bổ sung `${anh^chị}$` vào 5–7 key sót để Alissa đạt chuẩn 100%.

#### 1.4. `DN.SnS` — Vỡ giới tính cứng `em – anh` & `em – cưng` ở `Marriage.Cirrus.*` *(phát hiện qua luật `female_hard_anh` mới)*
- **Cirrus (`56` keys `female_hard_anh` + `2` keys `cung_spam` `em – cưng`):**
  - Trước cưới & khi hẹn hò, Cirrus xưng **`chị – em`** rất nhất quán (`Core.Cirrus.*`), nhưng bước sang hôn nhân (`Marriage.Cirrus.*`: `Fall16`, `Fall27`, `funLeave.1..3`, `funReturn.1`, `Good.3..8`, `Indoor.Day.*`, `Indoor.Night.*`) lại nhảy sang **`em – anh` cứng** (không có `${anh^chị}$`) khiến Farmer nữ cưới Cirrus bị gọi là `anh` (*"Chà, anh vẫn đẹp trai như mọi khi đấy, @!"*, *"Lát nữa gặp lại anh nhé?"*), kèm 2 dòng `em – cưng` (`Marriage.Cirrus.funReturn.3`, `Marriage.Cirrus.Patio.3`). Ngoài ra `Marriage.Mateo.Bad.0` và `Bad.3` có `cưng / cục cưng` trong lúc đang cãi nhau.
  - **Giải pháp:** Chuyển toàn bộ `Marriage.Cirrus.*` về **`chị – em`** (giữ đúng phong thái đàn chị xuyên suốt từ 0 tim đến sau cưới) hoặc **`em – ${anh^chị}$`** nếu muốn đổi ngôi sau cưới, đồng thời dọn `cưng` ở `Marriage.Cirrus.funReturn.3`, `Patio.3` và `Marriage.Mateo.Bad.0/.3`.

#### 1.5. Lỗi kỹ thuật dư dấu `$` trước ngắt thoại (`...$#$b#` / `...$#$e#`, `dot_dollar`) *(phát hiện qua luật `TYPO` mới)*
- **11 keys còn lại ở Existing mods** *(7 keys ở `Himetarts.ARV.CP` đã được sửa sạch)*:
  - **`Rafseazz.RSVCP` (10 keys):** `dialogue.json`: `Anton.Dialogue.Sat8.dating`, `Anton.Dialogue.Thu10.dating`, `Blair.MarriageDialogue.OneKid_1`, `Faye.MarriageDialogue.Rainy_Day_1`, `Ian.Dialogue.winter_17`, `Maddie.MarriageDialogue.Neutral_4`, `Paula.MarriageDialogue.patio_Paula.5`; `festivals.json`: `Festivals.Jellies.Shiro_spouse`, `Festivals.Jellies.Ysabelle`, `Festivals.Jellies.Ysabelle_spouse`.
  - **`Nom0ri.RomRas` (1 key):** `dialogue.json:roommate.funreturn.sun4`.
- **Giải pháp:** Xóa ký tự `$` dư trước `#$b#`/`#$e#` trong Lô 2C (`RSVCP`) và Lô 2D (`RomRas`).

---

### NHÓM 2 (P1): Lạm dụng `"cưng / cục cưng"` & Dịch né giới tính sượng

#### 2.1. `Lemurkat.EastScarpNPCs` — Spam ~1.032 từ `cưng / cục cưng` ở 8 NPC cưới được
- **Số liệu đo đạc toàn mod:** `dialogue.json`: **803**, `events.json`: **146**, `festivals.json`: **41**, `strings.json`: **31**, `movies.json`: **3**, `mail.json`: **2**, `gifttastes.json`: **1** (**tổng 1.027 lượt**).
- **Mức độ dày đặc bất thường trên từng NPC hôn nhân:**
  - **Jasper:** `208` lần `cưng` trên `225` key Marriage (tổng `249` lần cả thoại).
  - **Tori:** `82` lần trên `76` key Marriage (tổng `92`).
  - **Kataryna:** `82` lần trên `88` key Marriage.
  - **Corwin:** `59` lần trên `72` key Marriage (tổng `86`).
  - **Jade:** `57` lần trên `79` key Marriage (tổng `69`).
  - **Juliet:** `47` lần trên `64` key Marriage (tổng `53`).
  - **Aideen:** `44` lần trên `60` key Marriage (tổng `46` — VD `Aideen_Marriage_Bad_5`: *"Ồ, hôm nay cuối cùng cục cưng cũng chịu hạ cố nói chuyện với em cơ đấy."*).
  - **MarriageDialogue (chung / Tristan / khác):** `50` lần trên `75` key.
  - **Dale:** `15` lần trên `73` key Marriage.
- **Vấn đề:** Dùng `cưng` để né chia giới tính dẫn tới các NPC nữ xưng **`em – cưng`** (ngược vai trong tiếng Việt tự nhiên) và ngay cả lúc cãi nhau (`Marriage_Bad`) vẫn gọi *"cục cưng"* rất sượng.
- **Phương án sửa:**
  - **Nhóm Nam (`Jasper`, `Corwin`, `Dale`, `Tristan`):** Hôn nhân dùng **`anh – em`** (chỉ giữ `cưng` tối đa 5–10% ở câu trêu đùa ngọt ngào thật sự hợp cảnh; xóa sạch ở `Marriage_Bad`).
  - **Nhóm Nữ (`Tori`, `Aideen`, `Jade`, `Juliet`, `Kataryna`):** Hôn nhân dùng **`em – ${anh^chị}$`** (hoặc `em – mình` ở các câu mềm mại; riêng `Kataryna` cá tính có thể dùng `chị – em` nếu muốn tách tông).

#### 2.2. `Nom0ri.RomRas` (Romanceable Rasmodia) — Lọt `ta – bạn` và `em – cưng` mất khí chất pháp sư
- **Số liệu theo tệp:**
  - `dialogue.json` (748 keys): `tôi:449, ta:303, bạn:212, cưng:130`.
  - `misc.json` (807 keys): `tôi:158, ta:225, bạn:193, cưng:33`.
  - `events.json` (1.097 keys): `tôi:171, ta:211, bạn:107, cưng:30`.
  - `quests-mail.json` (67 keys): `tôi:40, ta:48, bạn:68, cưng:9`.
- **Ví dụ thực tế bị lệch:**
  - `RomRasSVE.8heart.11`: *"...?#$b#Bạn muốn ta thử đi ngủ sao?#$b#Ta cam đoan là ta đã thử rồi.$2"* (pháp sư cổ đại xưng `ta` nhưng gọi người yêu là `bạn`!).
  - `Magnus.MarriageDialogue.001`: *"Hôm nay trời đẹp thật để dạo chơi bên ngoài. Cưng muốn đi cùng em không?$1"* (xưng `em – cưng` làm mất hoàn toàn chất Rasmodia).
  - *Lưu ý đối chiếu lore (KHÔNG sửa nhầm):* Các dòng `RomRas.MagicInk.2` và `RomRasSVE.MagicInk.2` có cụm `"vợ cũ của ta"` khớp nguyên văn tiếng Anh `"my ex-wife"` (ám chỉ Phù thủy/Witch — Rasmodia nữ vẫn có vợ cũ là Witch trong canon của mod `RomRas`, không phải lỗi sót giới tính nam!). Ngược lại cần tiếp tục kiểm tra các câu của NPC khác nhắc tới Rasmodia để chắc chắn không sót `"ông pháp sư / lão pháp sư"` (các hit `ông ấy` tìm được trong `Daia.Dialogue.random.32`, `Maddie...AguarBasement`, `Raeriyala.Dialogue.random.3` đều là nói về ông Aguar và ông nội Farmer — hợp lệ).
- **Phương án sửa:**
  - Chốt lộ trình giọng Rasmodia: **0–4 tim: `ta – cháu` / `ta – ngươi`** → **5–7 tim: `ta – cậu`** → **8–10 tim & Hôn nhân: `ta – em`** (hoặc **`chị – em`** ở những khoảnh khắc đời thường mềm mại).
  - Xóa sạch mọi cặp `ta – bạn` và `em – cưng` trong `RomRasSVE.*` và `Magnus.MarriageDialogue.*`.
  - Kiểm lại các sự kiện phụ trong `Nom0ri.RomRas/events.json` (`event-75160022.01`, `event-75160033.01` đang dùng `mình – bạn`, `ghê` phương ngữ Nam) để đồng bộ chuẩn Bắc + vai vế nhân vật nói trong cảnh.

---

### NHÓM 3 (P1): Lỗi Lệch Tuổi tác, Vai vế Gia đình & Sinh vật Phi-nhân

| Mod | NPC | Vai trò / Gia hệ thực tế | Xưng hô hiện tại & Bằng chứng | Đề xuất sửa |
| --- | --- | --- | --- | --- |
| `Lemurkat.EastScarpNPCs` | **Oliver** (`OliverK`) | Thiếu niên (`Age=Teen`), con trai Josephine | **`tôi – bạn`** (`117 tôi`, `37 bạn`) | **`em – ${anh^chị}$`** *(đúng lứa tuổi thiếu niên)* |
| `Lemurkat.EastScarpNPCs` | **Kennedy** (`KennedyLK`) | Thiếu niên (`Age=Teen`), hay viết bài phụ cho cô Kataryna | **`tôi – bạn`** (`41 tôi`, `9 bạn`; `Kennedy_fall_Fri`: *"Thỉnh thoảng tôi nhận viết phụ..."*) | **`em – ${anh^chị}$`** |
| `Lemurkat.EastScarpNPCs` | **Vivienne** (`VivienneLK`) | Phụ nữ cao tuổi nhà Jacob & Eloise | **`tôi – bạn`** (`102 tôi`, `47 bạn`) | **`bà – cháu`** |
| `Lemurkat.EastScarpNPCs` | **Beatrice** (`Beatrice`) | Phụ nữ lớn tuổi, thích trà, quen Captain Rod | **`tôi – bạn`** (`72 tôi`, `42 bạn`) | **`cô – cháu`** *(hoặc **`bà – cháu`**)* |
| `Lemurkat.EastScarpNPCs` | **Rosa**, **Jessie**, **Edith**, **Josephine** | Trung niên / bậc phụ huynh (chủ quán trọ Rosa; mẹ Juliet; mẹ Stella & Ethan; mẹ Oliver) | Toàn bộ **`tôi – bạn`** (`Rosa:138/54`, `Jessie:70/43`, `Edith:75/30`, `Josephine:51/29`) | **`cô – cháu`** (`Jessie`, `Edith`, `Josephine`), **`chị – em` / `cô – cháu`** (`Rosa`) |
| `Lemurkat.EastScarpNPCs` | **Jacob**, **Michael** | Trung niên / bố trẻ em (Jacob là bố Eloise, bác sĩ thú y; Michael là bố Stella & Ethan) | Toàn bộ **`tôi – bạn`** (`Jacob:127/65`, `Michael:60/44`) | **`chú – cháu`** (`Michael`), **`anh – em` / `chú – cháu`** (`Jacob`) |
| `Lemurkat.EastScarpNPCs` | **Luma** (`LumaJunimo`) | Tinh linh Junimo | **`tôi / chúng tôi – bạn`** (`69 tôi`, `57 bạn`; `Luma_AcceptGift_(O)Raisins`: *"Chúng tôi mê tít..."*) | Tự xưng **`Luma`** / **`chúng mình – cậu`** *(hồn nhiên như Apples)* |
| `Lemurkat.EastScarpNPCs` | **Dwarf** (East Scarp) | Người Lùn | **`tôi – bạn`** (`60 tôi`, `50 bạn`) | **`ta – ngươi / cậu`** *(đồng bộ Dwarf Vanilla)* |
| `Lemurkat.EastScarpNPCs` | **Lexi** (`Leximonster`) | Quái vật thiếu niên (`Age=Teen`) | **`tớ – bạn`** (`67 tớ`, `36 bạn`) | **`tớ – cậu`** *(bỏ chữ `bạn` sượng)* |
| `Rafseazz.RSVCP` | **Louie** | Trẻ em (`Child`), cháu trai bà Maive | Xưng **`tôi`** ở **`65` keys** kể cả mốc **10 tim** (`Louie.Dialogue.Fri10`: *"Tôi xin lỗi vì trước đây ${anh^chị}$ phải chịu đựng tính cách của tôi..."*) | Giữ **`tôi`** ở **0–4 tim** (để giữ tính cậu ấm kiêu kỳ như đã ghi ở `character-graph.json`), nhưng từ **6–10 tim** chuyển sang **`em – ${anh^chị}$`** *(hoặc `cháu`)* khi cậu bé hạ cái tôi |
| `Rafseazz.RSVCP` | **Torts** | Cụ rùa cổ đại | **`tôi – bạn`** (`13 tôi`, `19 bạn`; hành động `*Lăn quả bóng về phía bạn*`) | **`ta – cháu`** *(hoặc `ta – nhóc`)*, lược `bạn` trong đoạn hành động `*...*` |
| `Rafseazz.RSVCP` | **Kiwi** | Tinh linh/sinh vật nhỏ | **`Kiwi – bạn`** (`25` keys chứa `bạn`; `Kiwi.Dialogue.Fri8`: *"Bạn @ có nhào lộn được không?"*) | **`Kiwi – cậu`** *(hoặc gọi thẳng `@`, bỏ `Bạn @`)* |
| `ZoeDoll.NPCLeilani` | **Leilani** | Vợ **Pika**, mẹ **Keahi** | Lẫn lộn **`tôi – cậu`** (`62 tôi`, `21 cậu`) và **`chị – em`** (`31 chị`, `20 em`), **lệch vai với chồng Pika** (`chú – cháu` bên RSV) | **`cô – cháu`** *(đồng bộ cặp vợ chồng với Pika; hoặc nếu muốn trẻ hơn chút thì chốt duy nhất **`chị – em`**, bỏ sạch `tôi – cậu`)* |
| `DH.Kiyuga.Characters` | **Anderson**, **Arthur** | Nông dân & thợ mỏ lớn tuổi (cùng cụm với bà **Julia** `bà – cháu`; `Art.Mon.ColDays`: *"Trời rét hay tại tôi già rồi?"*) | **`tôi – cậu`** (`315 tôi`, `119 cậu` toàn mod) | **`bác – cháu`** (`Anderson`), **`chú/lão – cháu`** (`Arthur`) — khớp đúng thế hệ với bà **Julia** |
| `TheFrenchDodo.RodneyOBrien` | **Rodney O'Brien** | Nhà văn trung niên, **chú ruột của Elliott**, hẹn hò & cưới được | **`tôi – cậu`** (`819 tôi`, `352 cậu`) → **`anh – em`** khi yêu/cưới | **Giữ `tôi – cậu` ở 0–4 tim** (hợp khí chất nhà văn phóng khoáng, lịch lãm, tránh bị sượng nếu để `chú – cháu` rồi cưới lại chuyển `anh – em`) → chuyển dần sang **`anh – em`** từ mức thân/hẹn hò; soát Meredith giữ nhất quán `cô – cháu` |
| *(Tham chiếu Chặng 1)* | **Silas**, **Moon**, **Raccoon** (`SBVCP`) | Vợ chồng Miyoung–Silas; sinh vật Moon; gấu trúc Raccoon | Đã ghi đầy đủ tại [Plan 07](07-checkpoint-viet-hoa-not-mod-moi.md) | Silas → `chú – cháu`; Moon → `Moon – cậu/@`; Raccoon → ngôi 3 `nó` |

---

### NHÓM 4 (P2): Đồng phục hóa `tôi – bạn` / `mình – bạn` / `${cậu^cô}$` trái Persona & Đứt mạch Tình cảm

#### 4.1. Đại tu toàn diện `Lemurkat.EastScarpNPCs` (11.096 keys — 13 tệp JSON)
Đây là mod Existing có chất lượng xưng hô thấp nhất toàn pack: **`5.417` lượt `tôi` + `3.117` lượt `bạn`** chỉ tính riêng `dialogue + events + festivals`, toàn bộ 20+ nhân vật từ thiếu niên, thanh niên đến người già đều nói cùng một giọng `"tôi – bạn"` dịch sát chữ.

**Phân bổ lỗi theo 13 tệp JSON của `Lemurkat.EastScarpNPCs`:**
| Tệp | Keys | `tôi` | `bạn` | `cưng` | `${}` hiện có |
| --- | ---: | ---: | ---: | ---: | ---: |
| `dialogue.json` | 3.942 | 2.701 | 1.533 | 803 | 114 |
| `events.json` | 5.485 | 2.411 | 1.488 | 146 | 190 |
| `festivals.json` | 411 | 305 | 96 | 41 | 21 |
| `strings.json` | 301 | 162 | 83 | 31 | 27 |
| `movies.json` | 295 | 73 | 9 | 3 | 11 |
| `specialorders.json` | 186 | 22 | 14 | 0 | 0 |
| `gifttastes.json` | 175 | 70 | 7 | 1 | 4 |
| `mail.json` | 149 | 117 | 22 | 2 | 0 |
| `dispositions.json` / `quests.json` / `config*.json` / `items-locations.json` | 152 | 2 | 21 | 0 | 0 |

**Bảng phân vai xưng hô chuẩn cho toàn bộ NPC East Scarp Core:**
| Nhóm | NPC | Hẹn hò | Hiện tại | Đề xuất mới (Thường → Thân → Yêu/Cưới) | Ghi chú tính cách |
| --- | --- | :---: | --- | --- | --- |
| **Trẻ em** | **Eloise**, **EthanHart** | ❌ | `cháu – ${chú^cô}$` *(sót `38 bạn` ở Eloise)* | **`cháu – ${chú^cô}$`** *(dọn sạch 38 `bạn` sót ở Eloise)* | Ngây thơ, lễ phép |
| **Thiếu niên** | **Oliver**, **Kennedy** | ❌ | `tôi – bạn` | **`em – ${anh^chị}$`** | Học sinh / thiếu niên |
| **Độc thân nữ trẻ** | **Tori**, **Aideen**, **Jade**, **Juliet** | ✅ *(Juliet ❌)* | `tôi – bạn` → `em – cưng` | **0–3 tim: `tôi – cậu`** *(hoặc `tớ – cậu`)* → **4+ tim: `tớ – cậu`** → **Yêu/Cưới: `em – ${anh^chị}$`** | Bỏ sạch `tôi – bạn` và `em – cưng` |
| **Nữ trưởng thành cá tính** | **Kataryna** | ❌ *(có nhánh Marriage cũ)* | `tôi – bạn` → `em – cưng` | **Thường: `tôi – cậu` / `chị – em`** → **Hôn nhân: `chị – em`** *(hoặc `em – ${anh^chị}$`)* | Phóng viên sắc sảo, tự lập |
| **Nữ trẻ nông trại** | **StellaHart** | ❌ | `tôi – bạn` | **`tớ – cậu`** | Con gái lớn nhà Hart, gần gũi |
| **Độc thân nam** | **Jasper** | ❌/✅ *(225 key Marriage)* | `tôi – bạn` → `anh – cưng` | **0–5 tim: `tôi – cậu`** *(quý ông học giả Anh)* → **Yêu/Cưới: `anh – em`** | Giữ nét học giả lịch thiệp, xóa spam 208 `cưng` |
| | **Corwin**, **Dale**, **Tristan** | ✅ | `tôi – bạn` → `anh – cưng/em` | **0–3 tim: `tôi – cậu`** → **Bạn thân: `tớ – cậu`** → **Yêu/Cưới: `anh – em`** | Tristan là anh/chú thân với bé Jas; bỏ `bạn` và spam `cưng` |
| **Nam dân làng** | **Keanu**, **Cameron** | ❌ | `tôi – bạn` | **Keanu: `tớ – cậu`**; **Cameron: `tôi – cậu`** | Tách rõ Keanu trẻ trung với học giả Cameron |
| **Trung niên / Phụ huynh** | **Jacob**, **Michael**, **Rosa**, **Jessie**, **Edith**, **Josephine** | ❌ | `tôi – bạn` | **Michael: `chú – cháu`**; **Jacob: `anh – em` / `chú – cháu`**; **Jessie, Edith, Josephine: `cô – cháu`**; **Rosa: `chị – em` / `cô – cháu`** | Đúng vai vế cha mẹ / chủ quán trọ |
| **Cao tuổi / Cổ xưa** | **Vivienne**, **Beatrice**, **Captain Rod**, **Eyvinder** | ❌ | Vivienne/Beatrice `tôi – bạn`; Eyvinder `ta – ngươi` | **Vivienne: `bà – cháu`**; **Beatrice: `cô/bà – cháu`**; **Captain Rod: `lão/ta – cháu`**; **Eyvinder: giữ `ta – ngươi`** *(dọn 11 `bạn` sót)* | Đậm chất vai bề trên |
| **Sinh vật** | **Luma**, **Dwarf**, **Lexi** | ❌ | `tôi – bạn` / `tớ – bạn` | **Luma: `Luma / chúng mình – cậu`**; **Dwarf: `ta – ngươi/cậu`**; **Lexi: `tớ – cậu`** | Khớp chuẩn loài |

#### 4.2. `Rafseazz.RSVCP` — 6 NPC dùng `mình – bạn` tới tận lúc hẹn hò + `Jio`
- **6 NPC bị kẹt `mình – bạn` quá lâu rồi nhảy sốc lúc cưới:**
  - **Faye** (`58` keys chứa `bạn` — kể cả `Faye.Dialogue.Mon10.dating` 10 tim hẹn hò vẫn viết *"khi ngày nào bạn cũng có thể thức dậy..."* rồi cưới cái bụp chuyển sang `em – ${anh^chị}$`).
  - **Irene** (`47` keys chứa `bạn`), **Jeric** (`49` keys), **Ian** (`36` keys), **Sean** (`37` keys), **Zayne** (`23` keys).
- **Phương án sửa:**
  - Chuyển toàn bộ đoạn bạn bè (`0–7 tim`) từ **`mình – bạn`** sang **`tớ – cậu`** hoặc **`mình – cậu`** (riêng **Zayne** cậu ấm tự trọng có thể dùng `tôi – cậu` lúc 0–4 tim → `tớ – cậu`).
  - Ở mốc **hẹn hò (`8–10 tim / .dating`)**: chuyển dần sang **`em – ${anh^chị}$`** (**Faye, Irene**) và **`anh – em`** (**Jeric, Ian, Sean, Zayne**) để không bị gãy mạch lúc đám cưới.
- **Jio (`42` keys `tôi` trước cưới):** Hiện trước cưới dùng `tôi – ${cậu^cô}$` (nhất là vế `cô` cho Farmer nữ nghe khá lạnh/sượng), sau cưới chuyển `anh – em`. **Đề xuất:** Giữ `ta – cậu` hoặc `tôi – cậu` ở 0–6 tim (đúng chất ninja lạnh lùng trọng nghĩa, bỏ `${cậu^cô}$` sượng), từ 8+ tim / cưới sang `anh – em`.

#### 4.3. `FlashShifter.StardewValleyExpandedCP` — Lệch Vanilla ở `Leah` & `Penny`
- **Leah (`55` keys SVE):** `Leah.6heart.02/03/05` để Leah tự xưng **`chị – em`** (*"Nhưng chị không với tới nó... Cám ơn em"*), lệch với Leah Vanilla (`tôi/mình – cậu`). → **Đổi về `mình – cậu` / `tớ – cậu`**.
- **Penny (`59` keys SVE):** `Penny.2hearts.01..` dùng `mình – bạn` (33 `mình`, 12 `bạn`), lệch với Penny Vanilla (`em – ${anh^chị}$` / `tôi – cậu`), và `Penny.Teaching.Relationship.04` cần rà `${anh^chị}$`. → **Đồng bộ theo Penny Vanilla**.
- **Apples (`355` keys SVE):** Tự xưng `Apples`, gọi Player là **`Bạn-Apples`** (`236` lượt `bạn` là phần cố ý của cụm *"Friend-Apples"* trong EN). → **GIỮ NGUYÊN** (đúng đặc trưng ngôn ngữ Junimo, KHÔNG xóa `Bạn-Apples`!).

#### 4.4. `DN.SnS` (Sword & Sorcery) — 460 key dùng `${cậu^cô}$`
- **Vấn đề:** Có tới **460 key** trong `DN.SnS` (tập trung ở **Hector**, **Roslin**, **Dandelion**, **Solomon** và các event chung) dùng cú pháp **`${cậu^cô}$`**. Với Farmer nam là `cậu` nghe bình thường, nhưng với Farmer nữ ngang hàng bị gọi là **`cô`** nghe xa cách, già dặn và có chút sượng (VD `CT.Hector.HectorBookQuest`: *"${Cậu^Cô}$ đã bao giờ thấy một quyển sách khóc chưa?"*).
- **Phương án sửa:**
  - Với các câu nói ngang hàng của **Hector**, **Roslin**, **Dandelion**, **Solomon**: đổi **`${cậu^cô}$`** → **`cậu`** (giữ `tôi – cậu` lúc chưa thân rất hợp giọng học giả/Guild, sau đó **Hector** lên `anh – em` khi hẹn hò/cưới).
  - Chỉ giữ `${cậu^cô}$` ở các nhân vật lớn tuổi / trang trọng cổ điển thực sự (nếu có trong event).

---

## 3. Nhóm Existing NPCs đang ổn (Khuyến nghị Giữ nguyên + Soát nhẹ)

Không đảo trục xưng hô các mod dưới đây vì đã đúng persona, tự nhiên và khớp ngữ cảnh:

| Mod | NPC | Xưng hô hiện tại | Việc cần làm (nếu có) |
| --- | --- | --- | --- |
| `Solariaze.ChildhoodSweetheartCaroline` (1.289 keys) | **Caroline** | `tớ – cậu` (bạn thuở nhỏ) → `em – ${anh^chị}$` (yêu/cưới) | **Giữ nguyên.** Chỉ soát nhanh **15 key** có `em ... anh` không chứa `${}` (như `Caroline.BrokenFrame.11` đang mắng chồng cũ Pierre — hợp lệ) để chắc chắn không key nào gọi nhầm Farmer nữ là `anh`. |
| `SoftPandaBoi.ClintReforged` (282 keys) | **Clint** | `tôi – cậu` (rụt rè 0–8 tim) → `anh – em` (yêu/cưới) | **Giữ nguyên.** Rất hợp diễn biến tâm lý của Clint. |
| `7thAxis.LitD.CP` (1.420 keys) | **Sen** (`SenS`) | `tôi – cậu` (81,1%) | **Giữ nguyên.** Đúng chất người tộc Bóng Tối lịch sự, rụt rè giống Krobus Vanilla. |
| `Bagi.Nora.CP` (883 keys) | **Nora** | `tớ – cậu` (938 `tớ`, 582 `cậu`) | **Giữ nguyên.** Rà nhẹ các đoạn 0 tim lẫn `tôi` và soát nhánh hôn nhân/hẹn hò để chắc không khóa cứng giới tính. |
| `mistyspring.GiEXredux` (804 keys) | **Javi** (`JaviGiex`) | `tôi – cậu` (phóng khoáng; với Birdie `cháu – bà`, với Leo `anh/chú – em`) | **Giữ nguyên** (tùy chọn nâng nhẹ sang `tớ – cậu` ở tim cao). |
| `DolphINaF.VendorPortraits` (168 keys) | **Daena**, **Naufal** | `tớ – cậu` trẻ trung, mua bán lịch sự | **Giữ nguyên.** |
| `DN.SnS` (phần còn lại) | **Mateo**, **Cirrus** (trước cưới) | Mateo: `anh – em`; Cirrus (trước cưới): `chị – em` | **Giữ nguyên phần trước cưới.** Lưu ý nhánh hôn nhân **`Marriage.Cirrus.*`** (56 keys `female_hard_anh` + 2 `cung_spam`) và `Marriage.Mateo.Bad.0/.3` đã đưa vào **Mục 1.4 / Lô 2E** để sửa. |
| `joiinks.IFixedHim` (50 keys) | **Shane** | `tôi – cậu` → `anh – em` | **Giữ nguyên.** |
| `CasualInvidia.SpousesReactToDeath` (390 keys) | Vợ/chồng phản ứng khi Farmer gục | Vợ/chồng dùng `mình – em/anh` rất ấm; ly hôn chuyển `tôi – cậu`; Leo xưng `cháu` | **Giữ nguyên.** Rà nhanh các nhánh vợ nữ xem có nhánh nào gọi cứng `anh` thiếu `^` hay không. |
| `Rafseazz.RSVCP` & `SVE` (phần còn lại) | Đại đa số NPC không nằm trong Nhóm 1–4 | Đã phân tầng tốt (`em – ${anh^chị}$`, `anh – em`, `chú/cô/bác/ông/bà/ta – cháu`) | **Giữ nguyên.** |

---

## 4. Lỗi Metadata & Đề xuất Nâng cấp Công cụ Tự động (`character-graph.json` + `tools/i18n.py`)

### 4.1. Lỗi dữ liệu cần sửa trong `i18n/character-graph.json` và `04-mang-luoi-quan-he-nhan-vat.md`
- **Lenny (`Rafseazz.RSVCP`):** Hiện `i18n/character-graph.json` (dòng 17) và `04-mang-luoi-quan-he-nhan-vat.md` đang ghi **sai** rằng Lenny là **`em gái`** của Thị trưởng Lewis.
  - **Bằng chứng nguồn EN (`i18n/en/mods/Rafseazz.RSVCP/dialogue.json:Lenny.Dialogue.Fri4`):** `"You'd never know it, but I'm actually Lewis's older sister.$h#$e#I guess stress really does age a person.$s"`
  - Bản dịch VI trong `RSVCP` đã dịch đúng là **`chị gái`** (*"ta thật ra là chị gái của Lewis đấy"*).
  - **Cần sửa:** Đổi `"relations": { "Lenny": "chị gái" }` (ở Lewis) và `"relations": { "Lewis": "em trai" }` (ở Lenny) trong `i18n/character-graph.json` và cập nhật tài liệu `04-mang-luoi-quan-he-nhan-vat.md`.
- **Mở rộng danh sách nhân vật trong `i18n/character-graph.json`:**
  - Thêm toàn bộ **31 NPC mới** (Sunberry, ARV, Jonghyuk, SASS, Metalcore).
  - Thêm các NPC Existing còn thiếu nhóm tuổi để tự động kiểm định: `OliverK` (`teen`), `KennedyLK` (`teen`), `VivienneLK` (`elder`), `Beatrice` (`elder`), `CaptainRod` (`elder`), `Anderson` (`elder`), `Arthur` (`elder`), `Julia` (`elder`), `Torts` (`elder`), `Louie` (quy tắc tách `0-4` tim vs `6-10` tim), `Martin` (`teen`), `SilasSBV` (`adult_older`), `MiyoungSBV` (`adult_older`), `JumanaSBV` (`elder`), `AminaSBV` (`child`), `MoonSBV` (`child`).

### 4.2. Luật mới nên bổ sung vào `tools/i18n.py lint-vi` để chặn hồi quy vĩnh viễn
1. **`MID-CAP-PRONOUN`:** Cảnh báo/báo lỗi khi gặp `[chữ thường tiếng Việt] + khoảng trắng + (Anh|Em|Tôi|Cậu|Chị)` giữa câu (loại trừ `nước Anh`, `tiếng Anh`, `người Anh`, `Vườn Anh Đào`, `Thạch Anh`, `Bồ Công Anh`, `Anh Hùng`, và tên vật phẩm Title Case trong `items-locations.json`). -> Bắt trọn 926 key `EliDylan` và 166 key `SVE`.
2. **`FEMALE-HARD-ANH`:** Cảnh báo khi NPC có `gender: "female"` và `romanceable: true` trong `character-graph.json` dùng cả `em` lẫn `anh` (loại trừ `anh ấy/anh ta/anh trai/anh chàng/anh họ/anh bạn/anh em/anh hùng/anh đào`) trong chuỗi thoại **không có `${...^...}$` và không có `^`** -> Bắt trọn lỗi ở `Olivia`, `Claire`, `Sophia`, `Abigail`, `Maddie`, `Paula`, `Alissa`.
3. **`TEEN-TOI`:** Cảnh báo khi NPC `ageGroup: "teen"` (`OliverK`, `KennedyLK`, `Martin`) tự xưng `tôi` với Player.
4. **`CUNG-SPAM`:** Báo thống kê cảnh báo nếu một NPC hôn nhân dùng `cưng` / `cục cưng` ở quá 25% số dòng Marriage, hoặc xuất hiện `em ... cưng` từ NPC nữ, hoặc xuất hiện `cưng` trong key `Bad_*` (đang cãi nhau).
5. **`PEER-CAU-CO`:** Cảnh báo khi NPC ngang hàng (`DN.SnS` Hector/Roslin/Dandelion/Solomon, `RSV` Jio) dùng `${cậu^cô}$`.

---

## 5. Kế hoạch Triển khai Chặng 2 theo từng Lô (Execution Batches)

Ưu tiên **lỗi kỹ thuật & vỡ giới tính (P0)** trước → **lỗi vai vế & khí chất cục bộ (P1)** → **đại tu diện rộng East Scarp & RSV (P2)**.

| Lô | Mod / Phạm vi | Khối lượng ước tính | Hành động chính |
| --- | --- | ---: | --- |
| **Lô 2A (P0)** *(✅ Xong — 0 lỗi & 0 cảnh báo ngôn ngữ)* | **`TenebrousNova.EliDylan.CP`** | 1.050+ keys ròng đã chuẩn hóa trên 6 tệp | Đã hạ sạch 947 `mid_cap_pronoun` (giữ nguyên Title Case vật phẩm/game), tách persona **Dylan 0–4 tim (`tôi – cậu`)** vs **5–10 tim & Eli (`anh – em`)**, sửa 8 key Eli lệch `em – @`, chuẩn hóa anh em Eli ↔ Dylan (`em ấy` vs `anh ấy`), vai chú Gus/Keahi/Soot, khôi phục 30 `[LocalizedText ...]` + Việt hóa 50 `Profanity_*`, sửa `Compat.Rasmodia.3.True` (`Rasmodia`) & xóa `$0` thừa (`Compat.Rasmodia.8`), xóa khoảng trắng `[ (O)223 ... ]`, dọn sạch 54 `calque`, 13 `ai_slop`, 14 `token_drop`, 8 `south_review`, 6 `peer_cau_co`, 5 `player_gender_hardcode`, 4 `glossary` (`Biển Ngọc`), 3 `south_safe`. Đạt **0 lỗi `--strict` & 0 cảnh báo ngôn ngữ** (chỉ còn `untranslated: 60` tên riêng/âm thanh và `token_split: 26`). |
| **Lô 2B (P0)** | **`FlashShifter.StardewValleyExpandedCP`** | ~400 keys | Hạ chữ hoa giữa câu ở **166 keys** (`Claire`, `Lance`, `Sophia`, `Victor`, `Olivia`, `Edmund`); sửa vỡ giới tính cứng ở **Olivia** (113 keys → `chị – em` hoặc `em – ${anh^chị}$`), **Claire** (72 keys → chốt nhất quán `chị – em`), **Sophia** (12 keys → `${anh^chị}$`), **Abigail** (10 keys → `${anh^chị}$`), **Martin** (21 keys → `${anh^chị}$`, giữ nguyên `chị Claire`); đồng bộ **Leah** (`tớ/mình – cậu`) & **Penny** (theo Vanilla). |
| **Lô 2C (P0)** | **`Rafseazz.RSVCP` — cụm vỡ giới tính, vai vế nhỏ & 10 lỗi `dot_dollar`** | ~240 keys | Sửa cứng `em – anh` sau cưới ở **Maddie** (~58–65 keys), **Paula** (~53–76 keys), **Alissa** (5–7 keys `Bad_0..4`); sửa **Louie** mốc 6–10 tim (chuyển `tôi` → `em – ${anh^chị}$`), **Torts** (`ta – cháu`, bỏ `*với bạn*`), **Kiwi** (`Kiwi – cậu/@`, bỏ `Bạn @`); xóa 10 lỗi dư `$` trước `#$b#`/`#$e#` (Mục 1.5). |
| **Lô 2D (P1)** | **`Nom0ri.RomRas`** | ~450 keys | Xóa `ta – bạn` (`RomRasSVE.*`) và `em – cưng` (`Magnus.MarriageDialogue.*`), chuẩn hóa lộ trình `ta – cháu/ngươi` → `ta – cậu` → `ta/chị – em`; dọn `mình – bạn` & từ Nam (`ghê`) ở các event phụ; xóa 1 lỗi `dot_dollar` (`roommate.funreturn.sun4`); giữ nguyên canon `vợ cũ của ta` (`MagicInk.2`). |
| **Lô 2E (P1)** | **Mod vừa & nhỏ: `ZoeDoll.NPCLeilani`, `DH.Kiyuga.Characters`, `DN.SnS` (`Marriage.Cirrus` + `${cậu^cô}$`), soát nhẹ `Caroline` / `Nora` / `Rodney`** | ~810 keys | **Leilani** → `cô – cháu` (khớp Pika); **Downhill** Anderson (`bác – cháu`) & Arthur (`chú/lão – cháu`); **SnS** sửa **56 keys `Marriage.Cirrus.*`** (`chị – em` hoặc `em – ${anh^chị}$`) + 4 `cung_spam` (`Cirrus`/`Mateo.Bad`) và đổi **460 key `${cậu^cô}$`** của nhóm ngang hàng (`Hector`, `Roslin`, `Dandelion`, `Solomon`) sang `cậu` (Hector hôn nhân giữ `anh – em`); kiểm 15 key `anh` ở Caroline & 0 tim của Nora. |
| **Lô 2F (P2)** | **`Rafseazz.RSVCP` — 6 NPC `mình – bạn` & `Jio`** | ~310 keys | Chuyển **Faye, Irene, Jeric, Ian, Sean, Zayne** từ `mình – bạn` sang `tớ/mình – cậu` ở mốc bạn bè và chuyển sang `em – ${anh^chị}$` / `anh – em` ngay từ mốc hẹn hò (`8–10 tim / .dating`); đổi **Jio** trước cưới từ `tôi – ${cậu^cô}$` sang `ta/tôi – cậu`. |
| **Lô 2G (P2 — Đợt lớn)** | **`Lemurkat.EastScarpNPCs` — Phần 1 (`dialogue.json` 3.942 keys, `gifttastes.json`, `festivals.json`, `movies.json`, `mail.json`, `strings.json`)** | ~5.270 keys | Áp dụng bảng vai vế Mục 4.1 cho toàn bộ 25+ NPC East Scarp Core: xóa `tôi – bạn` đồng phục, xóa spam ~880 `cưng/cục cưng` ở 8 NPC hôn nhân (Nam → `anh – em`, Nữ → `em – ${anh^chị}$`), sửa teen (`Oliver`, `Kennedy`), elder (`Vivienne`, `Beatrice`), phụ huynh (`Jacob`, `Michael`, `Rosa`, `Jessie`, `Edith`, `Josephine`), sinh vật (`Luma`, `Dwarf`, `Lexi`) và 38 `bạn` sót ở `Eloise`. |
| **Lô 2H (P2 — Đợt lớn)** | **`Lemurkat.EastScarpNPCs` — Phần 2 (`events.json` 5.485 keys) + Cập nhật `character-graph.json` & `tools/i18n.py`** | 5.485 keys + tooling | Đối chiếu actor trong patch sự kiện East Scarp để đồng bộ xưng hô `events.json` khớp 100% với `dialogue.json`; sửa lỗi metadata `Lenny` (`chị gái` Lewis) trong `character-graph.json` & `04-mang-luoi-quan-he-nhan-vat.md`; thêm 5 luật lint mới vào `tools/i18n.py`. |
| **Lô 2I (Đóng sổ VH toàn repo)** | **Dịch nốt key sót EN ở 4 mod Existing/UI + dọn nốt cảnh báo `lint-vi` ngoài 3 mod mới** | ~125 keys | Dịch đủ **53 keys** `Pathoschild.LookupAnything`, **11 keys** `Pathoschild.Automate`, **9 keys** `Bouhm.NPCMapLocations`, **9+7 keys** sót thực sự ở `Rafseazz.RSVCP` (giữ 53 ngoại lệ hợp lệ); dọn sạch **31 cảnh báo `ai_slop`** ở `DN.SnS` (6), `Rafseazz.RSVCP` (12), `TenebrousNova.EliDylan.CP` (13) cùng các key `glossary` (ngoài SBVCP/ARV), `num_mismatch` (1) và `len_anomaly` (3) — xem kiểm kê từng key tại **Mục 7**. |
| **Lô 2J (Đóng gói & QA đầu cuối)** | **Đóng gói `i18n.zip`, hot-reload Android/Emulator & phát hành cập nhật** | Toàn kho `i18n/` | Chạy `verify` + `lint-vi` toàn repo (0 lỗi); đóng gói `build/bundle/i18n.zip` qua `tools/pack-bundle.py` (`make bundle`), đối chiếu SHA-256 `bundle-manifest.json`; đẩy thử qua `make push-i18n`, kiểm in-game trên Farmer Nam & Nữ; chuẩn bị & phát hành gói cập nhật (`make release TAG=v1.0.x`) — xem quy trình chi tiết tại **Mục 8**. |

---

## 6. Checklist Xác minh & Tiêu chí Hoàn tất Chặng 2

### 6.1. Nguyên tắc an toàn khi sửa hàng loạt trên Existing NPCs
1. **Không bao giờ replace mù theo toàn tệp:** Mọi thay đổi đại từ phải lọc theo **actor đang nói** (dựa trên key prefix hoặc lệnh `speak <Actor>` trong event), đặc biệt tránh sửa nhầm thoại của NPC khách mời xuất hiện trong tệp của NPC khác (như `Claire.14hearts3.Victor`, `Martin.6hearts.15` nói về `chị Claire`, `Caroline.BrokenFrame.11` mắng `Pierre`).
2. **Bảo vệ ngoại lệ hợp lệ:**
   - Giữ nguyên `Bạn-Apples` của `Apples` (SVE).
   - Giữ nguyên `vợ cũ của ta` trong `RomRas.MagicInk.2` (canon Witch).
   - Giữ nguyên Title Case của tên vật phẩm/địa danh (`Nấm ‘Đừng Tin Tôi’`, `Vườn Anh Đào`, `Thạch Anh`, `Tượng Anh Hùng Làng`, `Rau Bồ Công Anh`).
   - Giữ nguyên `^` xuống dòng trong `mail.json` / `quests-mail.json` (không chèn `nam^nữ` trần vào thư).
3. **Giữ đúng thứ tự & số lượng token:** Mọi key chỉnh sửa phải qua kiểm tra `TOKEN-CRIT`, `GENDER-TOKEN`, `UNICODE-NFD`, `SLASH` bằng `tools/i18n.py verify` và `lint-vi`.

### 6.2. Lệnh kiểm định sau mỗi lô Chặng 2
```bash
python3 tools/i18n.py verify
python3 tools/i18n.py lint-vi --mod TenebrousNova.EliDylan.CP --strict
python3 tools/i18n.py lint-vi --mod FlashShifter.StardewValleyExpandedCP --strict
python3 tools/i18n.py lint-vi --mod Rafseazz.RSVCP --strict
python3 tools/i18n.py lint-vi --mod Nom0ri.RomRas --strict
python3 tools/i18n.py lint-vi --mod Lemurkat.EastScarpNPCs --strict
python3 tools/i18n.py lint-vi --mod DN.SnS --strict
python3 tools/i18n.py lint-vi --mod ZoeDoll.NPCLeilani --strict
python3 tools/i18n.py lint-vi --mod DH.Kiyuga.Characters --strict
python3 tools/i18n.py lint-vi
```

### 6.3. Tiêu chí nghiệm thu (Exit Criteria)
- [ ] `TenebrousNova.EliDylan.CP`: **0 key** viết hoa `Anh/Em/Tôi/Cậu` giữa câu; Dylan gọi Eli nhất quán `anh ấy / anh Eli`; tách rõ persona Eli vs Dylan.
- [ ] `FlashShifter.StardewValleyExpandedCP`: **0 key** viết hoa giữa câu (166 → 0); **0 key** vợ nữ gọi cứng Farmer nữ là `anh` (`Olivia`, `Claire`, `Sophia`, `Abigail`); **0 key** `Martin` gọi cứng Farmer nam là `chị`; `Leah` & `Penny` khớp Vanilla.
- [ ] `Rafseazz.RSVCP`: `Maddie`, `Paula`, `Alissa` chia đúng giới tính 100% sau cưới; 6 NPC (`Faye, Irene, Jeric, Ian, Sean, Zayne`) bỏ hẳn `mình – bạn` ở bạn bè/hẹn hò; `Louie` 6–10 tim, `Torts`, `Kiwi`, `Jio` đúng vai vế.
- [ ] `Nom0ri.RomRas`: **0** câu `ta – bạn` và **0** câu `em – cưng` ở Rasmodia.
- [ ] `Lemurkat.EastScarpNPCs`: dứt điểm đồng phục `tôi – bạn` và spam `cưng / cục cưng` trên cả 13 tệp JSON; teen, elder, phụ huynh, sinh vật đều đúng vai vế.
- [ ] `DN.SnS`: sửa **56 keys `Marriage.Cirrus.*`** (hết vỡ giới tính `em – anh` cứng) + 4 `cung_spam` (`Cirrus`/`Mateo.Bad`), và xóa cảnh gọi sượng `${cậu^cô}$` (460 → chỉ giữ nơi hợp ngữ cảnh).
- [ ] `ZoeDoll.NPCLeilani` khớp vai vế Pika (`cô – cháu`); `DH.Kiyuga.Characters` (`Anderson`, `Arthur`) khớp thế hệ với `Julia`.
- [x] *(✅ Đã hoàn tất 2026-12-14)* `i18n/character-graph.json` đã sửa `Lenny` thành `chị gái` Lewis và bổ sung đủ 31 NPC mới + teen/elder (tổng 110 nhân vật); đã tích hợp đủ 5 luật lint mới + parity `$t`/`#$action`/`%item`/`[ID]`/`$y` vào `tools/i18n.py` và từ điển Sunberry vào `i18n/glossary.json`.
- [ ] Chạy `tools/i18n.py verify` + `lint-vi` toàn repo đạt **0 lỗi** (bao gồm dọn sạch 11 lỗi `dot_dollar` ở `RSVCP` & `RomRas`).
- [ ] **Lô 2I (Đóng sổ VH toàn repo):** Đã dịch trọn bộ 53 keys `Pathoschild.LookupAnything`, 11 keys `Pathoschild.Automate`, 9 keys `Bouhm.NPCMapLocations`, 9+7 keys sót ở `Rafseazz.RSVCP` (giữ nguyên 53 ngoại lệ hợp lệ); dọn sạch 31 cảnh báo `ai_slop` Existing (`DN.SnS` 6, `RSVCP` 12, `EliDylan` 13), 1 key `glossary` (`Caroline.StardropTea`), 1 key `num_mismatch` (`MapString.rsv.aguarbasement3`), và xác nhận 3 key UI ngắn `len_anomaly` ở `WorldNavigator`.
- [ ] **Lô 2J (Đóng gói & QA đầu cuối):** Đã chạy `tools/pack-bundle.py` cập nhật `build/bundle/i18n.zip` + `bundle-manifest.json`, kiểm chứng thực tế qua `make push-i18n` trên save Farmer Nam & Nữ (không lỗi SMAPI/JSON, không tràn UI) và sẵn sàng đóng gói phát hành `make release TAG=v1.0.x`.

---

## 7. Đóng sổ Việt hóa Toàn Repo (Lô 2I): Các Key sót Tiếng Anh & Cảnh báo `lint-vi` còn lại

Kiểm kê đầy đủ mọi phần còn sót tiếng Anh ngoài 3 mod mới của Chặng 1 (xác nhận `_launcher.json` 114/114 keys và `_smapi.json` 29/29 keys đã đạt 0 key sót EN; các mod khác có trùng EN như `jibb.minecarts` 75 keys, `7eventy7.StandardizedSeedSprites` 35 keys, `SVE` 23 `ext.festival.*.set-up` đều là tên mod/ID kỹ thuật hoặc lệnh dựng cảnh không có thoại nên giữ nguyên).

### 7.1. Danh sách Đầy đủ Các Key còn sót Tiếng Anh ở 4 Mod Existing / UI

#### A. `Pathoschild.LookupAnything` — 53 keys còn nguyên EN (cần dịch 100%, giữ nguyên `{{...}}`)
1. **Thành tựu & Quán mũ (3 keys):**
   - `achievement.hat-shop` → `"Hat shop"`
   - `achievement.hat-shop.hats-added` → `"These hats are added to the Hat Mouse shop when the achievement is unlocked:"`
   - `achievement.hat-shop.no-hats-added` → `"No hats are unlocked by this achievement."`
2. **Thú nuôi, Chuồng trại & Ngữ cảnh (6 keys):**
   - `added-by-mod` → `"Added by mod"`
   - `animal.golden-cracker` → `"Golden animal cracker"`
   - `animal.golden-cracker.applied` → `"Applied; produced items are doubled."`
   - `animal.golden-cracker.none` → `"None. Add a golden animal cracker to double produced items."`
   - `building.construction-costs` → `"Construction costs"`
   - `condition.raw-context-tag` → `'context tag "{{tag}}"'`
3. **Cấu hình GMCM (13 keys):**
   - `config.progression.show-uncaught-fish-spawn-rules.name` → `"Show uncaught fish spawn rules"`
   - `config.progression.show-uncaught-fish-spawn-rules.desc` → `"Whether to show spawn conditions for fish you haven't caught yet."`
   - `config.show-invalid-recipes.name` → `"Show invalid recipes"`
   - `config.show-invalid-recipes.desc` → `"Whether to show recipes which require or produce broken items."`
   - `config.theme.name` → `"Visual theme"`
   - `config.theme.desc` → `"The appearance to apply for the lookup and search menu."`
   - `config.theme.values.MenuBox_Border` → `"Menu box (border)"`
   - `config.theme.values.MenuBox_Inset` → `"Menu box (inset)"`
   - `config.theme.values.MenuBox_Raised` → `"Menu box (raised)"`
   - `config.toggle-lookup-on-double-click.name` → `"Toggle lookup on double click"`
   - `config.toggle-lookup-on-double-click.description` → `"Whether to toggle the lookup UI by clicking the left mouse button twice..."`
   - `config.toggle-lookup-on-double-tap.name` → `"Toggle lookup on double tap"`
   - `config.toggle-lookup-on-double-tap.description` → `"Whether to toggle the lookup UI by tapping the screen twice. This looks up the tapped position if possible."`
4. **Cây trồng, Vật phẩm, Biểu tượng & Dữ liệu thô (15 keys):**
   - `crop.summary.farming-xp` → `"gives +{{amount}} farming XP per harvest"`
   - `crop.summary.foraging-xp` → `"gives +{{amount}} foraging XP per harvest"`
   - `data-mining.name` → `"Raw data"`
   - `data-mining.name.map-location` → `"Raw data (location)"`
   - `data-mining.name.map-tile` → `"Raw data (map tile)"`
   - `icon.toggle-search.name` → `"Lookup Anything"`
   - `icon.toggle-search.desc` → `"Toggle Lookup Anything Search"`
   - `internal-id` → `"Internal ID"`
   - `item.fish-spawn-rules.extended-family-quest-active` → `'"Extended Family" quest active'`
   - `item.internal-id.summary` → `"{{itemId}} (globally unique 'qualified ID': {{qualifiedItemId}})"`
   - `item.needed-for.monoculture` → `"monoculture achievement (ship {{count}} more)"`
   - `item.needed-for.trash-bear` → `"trash bear (deliver one)"`
   - `item.number-owned-flavored.summary` → `"you own {{count}} ({{name}}) or {{baseCount}} ({{baseName}}) of these"`
   - `item.uncaught-fish` → `"{{count}} uncaught fish"`
   - `item.wild-seeds` → `"Wild Seeds (Any)"`
5. **Địa điểm & Lịch trình NPC (9 keys):**
   - `location.HarveyRoom` → `"Harvey's Room"`
   - `location.SebastianRoom` → `"Sebastian's Room"`
   - `npc.schedule` → `"Today's schedule"`
   - `npc.schedule.current-position` → `"Currently at {{locationName}} ({{x}}, {{y}})."`
   - `npc.schedule.entry` → `"{{time}}: walk to {{locationName}} ({{x}}, {{y}})."`
   - `npc.schedule.farmhand.unknown-position` → `"Currently in an unknown location on the host."`
   - `npc.schedule.farmhand.unknown-schedule` → `"In multiplayer, NPCs are managed by the host so their schedule isn't available."`
   - `npc.schedule.no-entries` → `"No schedule loaded."`
   - `npc.schedule.not-following-schedule` → `"Currently not following a schedule. This usually means the NPC is doing special behaviors (e.g. at the movie theater)..."`
6. **Hang pha lê, Screen Reader & Thuộc tính bản đồ (7 keys):**
   - `puzzle.island-crystal-cave.crystal-id` → `"Crystal ID"`
   - `search-menu.screen-reader.instructions` → `"Lookup Anything search menu. Search box selected. Enter text to search."`
   - `search-menu.screen-reader.search-empty` → `"Search box. Currently empty."`
   - `search-menu.screen-reader.search-no-results` → `'Search box. No results found for "{{search}}".'`
   - `search-menu.screen-reader.search-results` → `'Search box. {{count}} results found for "{{search}}". Navigate down for results.'`
   - `tile.layer-tile.appearance` → `"index {{index}} from tilesheet '{{tilesheetId}}' (path: '{{tilesheetPath}}')"`
   - `tile.map-properties` → `"Map properties"`

#### B. `Pathoschild.Automate` — 11 keys cấu hình GMCM còn nguyên EN (cần dịch 100%, giữ `{{...}}`)
- `config.title.chest-settings` → `"Chest settings"`
- `config.default-chest-override.name` → `"Default behavior"`
- `config.default-chest-override.desc` → `"Whether chests should be enabled or disabled by default (except those you set below)..."`
- `config.chest-override.desc` → `"Whether placed {{chestName}} items should be enabled as chests. See the tooltip on '{{defaultBehaviorField}}'."`
- `config.chest-override.name.take-only` → `"{{chestName}} (take items only)"`
- `config.chest-override.desc.take-only` → `"{{description}} (When enabled, this chest type only allows taking items out of the chest.)"`
- `config.custom-connectors.desc` → `"The items which connect adjacent machines together. You can specify either the internal English name..."`
- `config.junimo-hut-ignore-items.name` → `"Ignore item IDs"`
- `config.junimo-hut-ignore-items.desc` → `"The items which should be ignored (not moved regardless of other fields like {{gemFieldName}})..."`
- `config.junimo-hut-move-items-into-hut.name` → `"Move item IDs into hut"`
- `config.junimo-hut-move-items-into-hut.desc` → `"The items which should be moved into Junimo huts (regardless of other fields like {{gemFieldName}})..."`

#### C. `Bouhm.NPCMapLocations` — 9 keys còn nguyên EN (cần dịch 100%)
- `config.minimap-x.name` → `"Minimap X position"`
- `config.minimap-x.desc` → `"The X pixel position of the minimap when shown on-screen."`
- `config.minimap-y.name` → `"Minimap Y position"`
- `config.minimap-y.desc` → `"The Y pixel position of the minimap when shown on-screen."`
- `config.npc-marker-style.name` → `"NPC marker style"`
- `config.npc-marker-style.desc` → `"The NPC map marker style to draw. The 'Default' style uses a tailored crop position for each NPC..."`
- `config.npc-marker-style.options.vanilla` → `"Vanilla (experimental)"`
- `marker-names.mister-raccoon` → `"Mr. Raccoon"` → dịch theo tên Việt gấu trúc Vanilla (`Ông Gấu Trúc` / kiểm khớp Vanilla XNB)
- `marker-names.mrs-raccoon` → `"Mrs. Raccoon"` → dịch khớp Vanilla (`Bà Gấu Trúc`)

#### D. `Rafseazz.RSVCP` — Phân loại Đầy đủ Toàn bộ 69 keys trùng EN
1. **Nhóm THỰC SỰ sót chưa dịch — bắt buộc dịch (9 keys):**
   - `dialogue.json:Offering.foxbloomOffering` → `"Is this--!?$h#$b#Thank you for returning a piece of my heart, @!$h#$b#I can't wait to show Belinda!$h#$b#I'll..."`
   - `dialogue.json:Olga.Dialogue.Sat6` → `"I sometimes visit Lola and knit with her.#$e#She has some amazing stories to tell.#$b#She and her husband..."` *(xưng `cô – cháu`)*
   - `festivals.json:MovieData.Blair.WinterMovie1.Like.BeforeMovie` → `"I think this movie is gonna be a bomb.#$b#It looks so cool in black and white!$h"` *(xưng `em – ${anh^chị}$`)*
   - `festivals.json:RSV.SpecialOrder.SpiritRealmFlames_Objective1_Text` → `"Extinguish the Corrupted Flames"`
   - `festivals.json:Romance.give.flowersB.Jio` → `"You... wish to be with me? But I have... so little experience in matters of the heart...$2#$b#...$2#$b#...But..."` *(khớp vai vế Jio)*
   - `items-locations.json:MapString.rsv.alissa3` → `"'Romance or Friends'#by the Cyan Amaranth"`
   - `events.json:event-75160228.07.3` → `"Ridgeside Village"` → `"Làng Ridgeside"`
   - `events.json:event-75160228.07.4` → `"Pelican Town"` → `"Thị trấn Pelican"`
   - `events.json:event-75160228.07.5` → `"Ginger Islands"` → `"Đảo Gừng"`
2. **Nhóm nhãn tên / quan hệ ở `misc.json` — kiểm tham chiếu trong patch CP trước khi dịch (7 keys):**
   - `misc.json:Name.Acorn` (`"Lil Acorn"`), `misc.json:Name.Aguar` (`"Mr. Aguar"`), `misc.json:cousin_trinnie` (`"cousin Trinnie"`), `misc.json:eldest_son` (`"eldest son"`), `misc.json:niece_alissa` (`"niece Alissa"`), `misc.json:oldest_brother` (`"oldest brother"`), `misc.json:youngest_son` (`"youngest son"`).
3. **Nhóm ngoại lệ GIỮ NGUYÊN (53 keys — không dịch / tránh phá dữ liệu nội bộ):**
   - **`items-locations.json:NPC.Data.*` & `NPC_Data.*` (35 keys):** `NPC.Data.Anton`, `NPC.Data.Blair`, `NPC.Data.Carmen`, `NPC.Data.Kiarra`, `NPC.Data.Lorenzo`, `NPC_Data.Alissa`, `NPC_Data.Ariah`, `NPC_Data.Bert`, `NPC_Data.Bryle`, `NPC_Data.Corine`, `NPC_Data.Ezekiel`, `NPC_Data.Faye`, `NPC_Data.Freddie`, `NPC_Data.Helen`, `NPC_Data.Irene`, `NPC_Data.Keahi`, `NPC_Data.Kimpoi`, `NPC_Data.Lenny`, `NPC_Data.Lola`, `NPC_Data.Louie`, `NPC_Data.Maive`, `NPC_Data.Malaya`, `NPC_Data.Naomi`, `NPC_Data.Olga`, `NPC_Data.Pika`, `NPC_Data.Pipo`, `NPC_Data.Richard`, `NPC_Data.Sari`, `NPC_Data.Shanice`, `NPC_Data.Shiro`, `NPC_Data.Sonny`, `NPC_Data.Trinnie`, `NPC_Data.Ysabelle`, `NPC_Data.Yuuma`, `NPC_Data.Zayne` *(dữ liệu quan hệ nội bộ, giữ nguyên để không vỡ chuỗi parser)* + `items-locations.json:objects.matcha-latte.name` (`"Matcha Latte"`).
   - **Ngoại ngữ / thán từ / âm thanh cố ý (17 keys):** `dialogue.json:Torts.Dialogue.friend3` (`*Tuh-turt, tuh-turt*$1`), `dialogue.json:Torts.Dialogue.friend5` (`Tuh-turt!$1`), `dialogue.json:Ysabelle.MarriageDialogue.Rainy_Night_5` (tiếng Pháp), `events.json:event-75160064.06` (`ET LIGNUM DEBET MORI!$4`), `events.json:event-75160112.02`, `.21`, `events.json:event-75160170.11`, `.16` (`Onii-san`), `events.json:event-75160125.31` (`Urrgh!!!!$7#$b#AAAHHH!$7`), `events.json:event-75160255.04` (`Buhayin muli.`), `events.json:event-75160308.17` (`Hup hup!`), `events.json:event-75160313.19` (`Oh! Hola, @!$h`), `events.json:event-75160351.42` (`*hic* Oopsie!$l`), `events.json:event-75160351.PaulaVsAnton.31` (`*glug* Ah!$h`), `festivals.json:MovieData.Trinnie.FallMovie1.Dislike.DuringMovie` (`MAMA!! PAPA!!! WAAAAAAAAAAAAH!!$s`), `misc.json:Animations.Corine.Train` (`*huff huff*$7`), `misc.json:Animations.Philip.Gym` (`*huff huff*$8`).

### 7.2. Danh sách Đầy đủ Cảnh báo `lint-vi` còn lại ngoài 3 Mod mới

#### A. `south_safe` (49/49 toàn repo)
- **Xác nhận kiểm đếm:** **100% (49/49)** cảnh báo `south_safe` nằm trong 3 mod mới của Chặng 1 (`skellady.SBVCP`: 29, `Arknir.Jonghyuk`: 12, `Himetarts.ARV.CP`: 8). **Toàn bộ nhóm Existing hiện có `0` cảnh báo `south_safe`.**

#### B. `ai_slop` ở Existing mods — Đầy đủ 31/52 keys toàn repo *(21 key còn lại thuộc `skellady.SBVCP`: 20 và `Himetarts.ARV.CP`: 1 ở Chặng 1)*

1. **`DN.SnS` (6 keys):**
   - `dialogue.json:Core.Solomon.Generic.4` (*"Hư Không đơn giản chỉ là 'Thứ Lấp Đầy'; nó khuếch đại cảm xúc..."*)
   - `events.json:Events.SnS.Ch3.Cirrus.8_JJ.Jessie.16` (*"Em chính là một minh chứng rõ ràng cho điều đó đấy, @."*)
   - `festivals.json:Festivals.Mateo.summer28.True.3` (*"Khi rời khỏi Thung lũng, anh từng nghĩ mình sẽ chẳng bao giờ được nhìn thấy cảnh tượng này..."*)
   - `items-locations.json:Strings.DeepDark.DDLakeSign9` (*'"Cú nói gì khi đang vui vẻ?"#"Thật là một ngày vui hết nấc!" - Cậu Bé Cú'*)
   - `misc.json:Core.Solomon.Epilogue.1` (*"Mọi thứ đều chứa đựng ma thuật, @. Không chỉ là phép thuật hay mấy thứ tương tự đâu..."*)
   - `misc.json:MEEP.BookOutside.4` (*"Mỗi khi đi dạo bên ngoài, cậu luôn là điều đáng yêu nhất mà tôi được nhìn thấy, @. Thật là..."*)
2. **`Rafseazz.RSVCP` (12 keys):**
   - `dialogue.json:Blair.Dialogue.spring_1` (*"Ah! Hôm nay thật là một ngày tuyệt vời. Mấy bông hoa nhỏ xinh làm em vui ghê!"* — dính thêm từ Nam `ghê`)
   - `dialogue.json:Jio.MarriageDialogue.Bad_0` (*"Chúng ta đến từ những thế giới khác nhau, @... Có lẽ chúng ta nên ở yên trong thế giới của..."*)
   - `dialogue.json:June.Resort` (*"Công nhận ở đây đẹp thật, nhưng nắng nóng cứ như đứng ngay trên mặt trời ấy..."*)
   - `dialogue.json:Shiro.Dialogue.Sun6` (*"Đôi khi, lúc bầu trời thật quang đãng, anh và Yuuma sẽ ngồi ngoài trời ban đêm..."*)
   - `dialogue.json:Torts.Dialogue.realm10` (*"Chào bạn, người bạn của tôi. Tôi mong cậu tìm được sự bình yên trong ngôi nhà kỳ lạ này..."* — sửa đồng bộ cùng vai `ta – cháu` của Torts)
   - `events.json:event-75160073.11` (*"Này, @. Cảm ơn vì đã lắng nghe hôm trước. Điều đó thật sự có ý nghĩa rất lớn với ta."*)
   - `events.json:event-75160143.18` (*"Cảm ơn X vì đã lắng nghe em. Điều đó thật sự có ý nghĩa với em lắm. Em rất vui vì X ở đây."*)
   - `events.json:event-75160153.11` (*"Phải nói thật nhé, @, mình rất ngưỡng mộ đôi tay của bạn. Chúng cho thấy bạn đã làm việc..."* — đồng thời bỏ `mình – bạn`)
   - `events.json:event-75160267.01` (*"Một luồng khí lạnh chạy dọc sống lưng bạn."*)
   - `events.json:event-75160326.13` (*"Hầu hết mọi người đang dần thờ ơ, hoặc tệ hơn là mặc kệ môi trường. Mà điều đó thật sự đáng..."*)
   - `events.json:event-75160368.26` (*"Haha! Em phải công nhận câu đó đỉnh mà đúng không! Nhưng nghiêm túc đó, @... Anh chỉ muốn..."*)
   - `events.json:event-75160438.AskZayne.10` (*"Để nâng cao ảnh hưởng của gia tộc, mình đã trở thành đại sứ cho đất nước. Trớ trêu thay..."*)
3. **`TenebrousNova.EliDylan.CP` (13 keys — xử lý gọn luôn cùng Lô 2A hạ chữ hoa):**
   - `dialogue.json:Core.NovaDylan.Mateo.3` (*"Mateo nổi tiếng là ghét cua. Không chỉ những con cua đá xâm lấn hay tấn công người, mà là..."*)
   - `dialogue.json:CT.NovaDylan.SootIntro` (*"Thật là một sự thay đổi thú vị khi có khách ghé thăm. Em có thể đến chơi bất cứ lúc nào..."*)
   - `dialogue.json:CT.NovaDylan.ThistleIntro` (*"Xin lỗi nếu Thistle để lại ấn tượng không tốt cho Em. Cô ấy đã tức giận khi phát hiện ra..."*)
   - `dialogue.json:CT.Wizard.EliWoods` (*"Ta đoán là gần đây cháu đã nhìn thấy vài điều thú vị trong rừng..."*)
   - `dialogue.json:Gifts.NovaDylan.GiftReaction.Crab` (*"Em có biết rằng có hơn 7.000 loài cua thực sự tồn tại ngoài tự nhiên không? Thật là một..."*)
   - `dialogue.json:Gifts.NovaDylan.GiftReaction.OceanStone` (*"Thật là một phát hiện tuyệt vời! Em có chắc là Em muốn đưa nó cho Anh không...? Cảm ơn Em..."*)
   - `events.json:Events.DylanExpedition.Willy.2` (*"Thật là một thứ kinh khủng!!"*)
   - `events.json:Events.EliStory.Sentinel.7` (*"Thật là một câu chuyện vừa kỳ lạ vừa hấp dẫn! Chúng tôi già hơn cả mảnh đất mà khu rừng này..."*)
   - `festivals.json:Gifts.NovaDylan.GiftReaction.OceanStone.WinterStar` (*"Chúc mừng Ngôi Sao Mùa Đông, @! Ồ, Em có quà cho Anh sao? Tuyệt thật. Thật là một viên đá..."*)
   - `festivals.json:Gifts.NovaDylan.GiftReaction.Octopus.WinterStar` (*"Đợi đã, Em mang một con bạch tuộc còn sống ra đây giữa mùa đông à?..."*)
   - `festivals.json:Locations.NovaEli.SpiritsEveInn.2` (*"Cẩn thận nhé, @. Đây là đêm duy nhất trong năm mà người chết có thể tự do đi lại trong thế..."*)
   - `misc.json:Betas.NovaDylan.KillLavaCrab.1` (*"Thật là một... mẫu vật bị phân mảnh."*)
   - `misc.json:Core.NovaDylan.5-10.Winter.16` (*"Thật là một ngày… Anh phải nhúng tay vào làn nước biển lạnh buốt để nhặt lại mấy ghi chú..."*)

#### C. 5 Key lẻ: `glossary` ngoài SBVCP/ARV (1), `num_mismatch` (1) và `len_anomaly` (3)
1. **`glossary` ngoài SBVCP/ARV — 1 key (trong tổng 17 key toàn repo):**
   - `Solariaze.ChildhoodSweetheartCaroline/dialogue.json:Caroline.StardropTea` → EN chứa `'Stardrop'`, VI hiện là: `"Ô, trà sao sa! Cậu vẫn nhớ tớ mê món này à? Cảm ơn X nhé. Tớ vui lắm đấy."`
     - **Hành động:** Đối chiếu tên chuẩn trong Vanilla 1.6 XNB cho `Stardrop Tea` (`Trà Stardrop` theo glossary khóa cứng `Stardrop` → `Quả Stardrop` / `Trà Stardrop`) để đồng bộ tên vật phẩm; đồng thời kiểm tra chữ `X` trong bản EN xem có phải tên/placeholder `@` bị lỗi hay không.
   - *(Tham chiếu chéo 16 key `glossary` còn lại thuộc Chặng 1 — Plan 07: `Himetarts.ARV.CP/misc.json` 2 keys [`ARV.AboutTraveling.9` bị dịch sai thành `"thành phố Zumzu"`, `ARV.AboutTraveling.17` thiếu `"Đảo Gừng"`]; và `skellady.SBVCP` 14 keys [`dialogue.json:Ophelia.Dialogue.Mon2`, `Ophelia.Dialogue.cc_Complete`, `Reihana.Dialogue.Fri`; `events.json:event-20031412.16`, `event-20031412.26`, `event-20031415.04`, `event-20031424.06` (`"thành phố Zumzu"`); `festivals.json:Ari.Dialogue.movieTheater`, `Festivals.RSVGathering.Moon`, `Iman.Dialogue.MovieInvitation`, `Jumana.SpringMovie0.Love.BeforeMovie`, `Ophelia.Dialogue.movieTheater`, `Reihana.Dialogue.TwilightFestival1`; `items-locations.json:MapString.sbv.library8`].)*
2. **`num_mismatch` — 1 key (duy nhất toàn repo):**
   - `Rafseazz.RSVCP/items-locations.json:MapString.rsv.aguarbasement3` → EN có `['101']` nhưng VI bỏ số (`"Đây là một chồng sách phép thuật.#Cuốn nằm trên cùng ghi:#'Phép Thuật Giặt ...'"`).
     - **Hành động:** Mở đối chiếu chuỗi EN đầy đủ; nếu là tựa sách nhập môn kiểu `'Laundry Magic 101'`, cân nhắc giữ rõ `'Phép Thuật Giặt Giũ 101'` (hoặc `'Nhập Môn Phép Thuật Giặt Giũ (101)'`) cho vừa tự nhiên vừa sạch cảnh báo `num_mismatch`.
3. **`len_anomaly` — 3 keys (toàn bộ nằm ở `pneuma163.WorldNavigator.json`):**
   - `pneuma163.WorldNavigator.json:menu_go_home_tooltip` (`ratio=0.37` | EN: `'Begin active guidance to your home location'` | VI: `'Chỉ đường về nhà'`)
   - `pneuma163.WorldNavigator.json:reached_destination` (`ratio=0.28` | EN: `'You have arrived at your destination'` | VI: `'Đã tới nơi'`)
   - `pneuma163.WorldNavigator.json:unable_to_get_to_next_here` (`ratio=0.40` | EN: `'You are unable to get to the next part of your...'` | VI: `'Lúc này chưa thể đi tiếp từ đây.'`)
   - **Đánh giá & hành động:** Cả 3 đều là nhãn/thông báo UI ngắn gọn, tự nhiên và **rất phù hợp màn hình Android** (không phải dịch thiếu ý). Giữ nguyên bản dịch gọn này (hoặc chỉ mở rộng rất nhẹ nếu muốn hết cảnh báo, nhưng ưu tiên giữ ngắn đúng quy tắc UI Android ở File 03 — có thể miễn trừ `len_anomaly` cho UI ngắn hoặc chấp nhận 3 false-positive).

---

## 8. Quy trình Đóng gói, Kiểm thử Đầu cuối & Phát hành Sau khi Hoàn tất Chặng 1 + Chặng 2 (Lô 2J)

Khi toàn bộ các lô ở **Plan 07 (`Lô 1A → 1H`)** và **Plan 08 (`Lô 2A → 2I`)** đã hoàn tất, thực hiện đúng 4 bước chốt hạ dưới đây để đưa bản Việt hóa lên thiết bị thật / phát hành chính thức:

### Bước 1: Kiểm định tĩnh toàn kho `i18n/`
```bash
cd /home/qninh/projects/sdv-very-expanded-android
python3 tools/i18n.py verify
python3 tools/i18n.py progress
python3 tools/i18n.py lint-vi
```
- Xác nhận:
  - `verify`: **0 lỗi** (JSON strict RFC 8259, NFC, không trùng khóa case-insensitive, token parity).
  - `progress`: `100.00%` keys hiện diện đầy đủ.
  - `lint-vi`: **0 lỗi cứng** (`errors=0`), **0 `pronoun_clash`**, **0 `south_safe`**, **0 `ai_slop`**, **0 `glossary`**, **0 `num_mismatch`**, và qua sạch cả 5 luật lint mới (`MID-CAP-PRONOUN`, `FEMALE-HARD-ANH`, `TEEN-TOI`, `CUNG-SPAM`, `PEER-CAU-CO`).

### Bước 2: Đóng gói lại `build/bundle/i18n.zip` & kiểm tra `bundle-manifest.json`
```bash
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
DOTNET_ROLL_FORWARD=Major python3 tools/pack-bundle.py
# Hoặc chạy trọn gói build SMAPI + Mods + Bundle:
make bundle
```
- Kiểm tra `build/bundle/i18n.zip` được tạo mới và trường `i18n` (`sha256`, `fileCount`, `sizeBytes`) trong `build/bundle/bundle-manifest.json` đã cập nhật đúng theo mốc mới nhất.

### Bước 3: Hot-reload & Kiểm thử In-Game trên Giả lập / Android thật (~3–5 giây)
```bash
# Đẩy trực tiếp i18n/en và i18n/vi vào no_backup/i18n của com.qninhdt.svve (không cần build lại APK):
make push-i18n
# Hoặc chỉ định thiết bị thật qua ADB:
make push-i18n ADB_SERIAL=<device_serial>
```
- **Danh mục cảnh bắt buộc mở kiểm thực tế trong game (với cả save Farmer Nam và Farmer Nữ ở locale `vi`):**
  1. **Sunberry Village (`skellady.SBVCP`):** gặp Ophelia, Reihana, Silas, Miyoung, Maia, Amina, Moon, Raccoon; mở 1 đơn hàng đặc biệt, xem rạp phim (`*.DuringMovie`), kiểm tên vật phẩm `SBV.AlpacaWool.Name` và bảng `MapString`.
  2. **ARV (`Himetarts.ARV.CP`) & Jonghyuk (`Arknir.Jonghyuk`):** mở thoại Sterling/Henry/Mia, kiểm nhật ký/sự kiện `misc.json`, mở thoại hôn nhân Jonghyuk (`Bad_4`/`Good_3`) xác nhận sạch `pronoun_clash`.
  3. **Existing NPCs đã vá lỗi P0/P1/P2:**
     - `Eli & Dylan`: mở thoại 0–4 tim xác nhận không còn chữ hoa `Anh/Em` giữa câu và tách rõ giọng Eli vs Dylan.
     - `SVE`: kiểm `Olivia`, `Claire`, `Sophia`, `Abigail`, `Martin` trên **save Farmer Nữ và Farmer Nam** để xác nhận chia `${anh^chị}` / `chị – em` không bị gọi ngược giới tính.
     - `RSV`: kiểm hôn nhân `Maddie`, `Paula`, `Alissa` trên save Farmer Nữ; kiểm `Olga.Dialogue.Sat6`, `Offering.foxbloomOffering`, `MovieData.Blair...`.
     - `East Scarp Core`: kiểm thoại thường & hôn nhân của 1 NPC Nam (`Jasper`/`Corwin`) + 1 NPC Nữ (`Tori`/`Aideen`) + 1 Teen (`Oliver`/`Kennedy`) + 1 Elder (`Vivienne`/`Beatrice`).
  4. **UI tiện ích (`LookupAnything`, `Automate`, `NPCMapLocations`):** mở menu GMCM kiểm 11 khóa Automate, 9 khóa NPCMapLocations và tra cứu 1 vật nuôi có Golden Animal Cracker + lịch trình NPC trên LookupAnything để xác nhận 100% tiếng Việt, không tràn nút trên màn hình điện thoại.
  5. Kiểm tra log SMAPI (`SMAPI-latest.txt`) không phát sinh lỗi parse JSON hay thiếu khóa `no translation`.

### Bước 4: Đóng gói & Phát hành Bản cập nhật SVVE (`v1.0.x`)
- Nếu chỉ cập nhật nội dung/Việt hóa (hoặc kèm APK mới):
  ```bash
  # Chuẩn bị bản phát hành có chữ ký số & gói delta content:
  make release TAG=v1.0.9
  # Kiểm tra các artifact sinh ra tại build/release-v1.0.9/:
  #   svve-content-<N>.zip, svve-content-<N>-from-<K>.zip,
  #   svve-content-index.json, svve-update.json, svve-update.sig
  ```
- Viết release notes tại `build/release-v1.0.9-notes.md`, commit + tag git (`git tag -a v1.0.9`), và chạy publish qua `python3 tools/release-svve.py v1.0.9 ... --publish --notes build/release-v1.0.9-notes.md` khi sếp duyệt phát hành.
