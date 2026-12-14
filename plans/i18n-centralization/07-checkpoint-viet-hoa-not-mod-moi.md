# Checkpoint Chặng 1: Việt hóa & Biên tập nốt các Mod mới thêm (Sunberry, ARV, Jonghyuk)

> **Loại tài liệu:** Checkpoint kỹ thuật & nội dung (bản ghi đầy đủ mọi vấn đề, số liệu và phương án xử lý để có thể tiếp tục triển khai ngay không mất ngữ cảnh).
> **Mốc Git tham chiếu:** Commit `234f3d03` (`v1.0.8`, 2026-12-14).
> **Phạm vi:** Toàn bộ **31 NPC mới thêm** thuộc đợt tích hợp Sunberry Village & East Scarp add-ons (`skellady.SBVCP`, `skellady.SBVCC`, `SunberryTeam.SBVSMAPI`, `Himetarts.ARV.CP`, `Arknir.Jonghyuk`, `Wildflour.SASS`, `Squeaks.MGC.CP`).
> **Ghi chú phạm vi đã gỡ:** Pack `Bear Family Custom NPCs` (`MadDog.HashtagBearFam`, trước đây có 10.597 keys cùng Sondra, Gudrun, Sig, Teren, Gunnar, Sassy) **đã bị gỡ bỏ khỏi repo từ `v1.0.8`**, không còn tệp locale trong `i18n/en/mods/` và `i18n/vi/mods/`.
> **Tài liệu liên quan:** [03-quy-tac-dich-va-chong-ai-slop.md](03-quy-tac-dich-va-chong-ai-slop.md), [04-mang-luoi-quan-he-nhan-vat.md](04-mang-luoi-quan-he-nhan-vat.md), [08-checkpoint-ra-soat-sua-xung-ho-existing-npcs.md](08-checkpoint-ra-soat-sua-xung-ho-existing-npcs.md), [../sunberry-east-scarp/03-viet-hoa.md](../sunberry-east-scarp/03-viet-hoa.md).

---

## 1. Bức tranh tổng thể & Mốc đo đạc tại `v1.0.8`

### 1.1. Quy mô kho i18n hiện tại
- **Toàn kho `i18n/vi/`:** `76.173 / 76.173` keys (100% có khóa tồn tại trong `i18n/vi/`, chia trên 96 mod / 175 tệp JSON, dung lượng 12,03 MB).
- **Tổng lỗi `lint-vi` toàn repo:** `errors = 81` (`TERM: 81`), `warnings = { untranslated: 1383, calque: 481, token_drop: 265, token_split: 60, south_review: 53, ai_slop: 52, south_safe: 49, glossary: 17, pronoun_clash: 10, len_anomaly: 3, num_mismatch: 1 }`.
- **Điểm then chốt:** **Cả 81/81 lỗi cứng (`errors`) của toàn repo đều nằm trọn trong 3 mod mới chưa biên tập xong:**
  - `skellady.SBVCP`: **23 lỗi `TERM`** + 2 `pronoun_clash` + 175 `untranslated` + 52 `token_drop` + 38 `calque` + 29 `south_safe` + 20 `ai_slop` + 14 `glossary` + 2 `south_review`.
  - `Himetarts.ARV.CP`: **51 lỗi `TERM`** + 13 `calque` + 8 `south_safe` + 6 `untranslated` + 2 `token_drop` + 2 `glossary` + 1 `ai_slop` + 1 `south_review`.
  - `Arknir.Jonghyuk`: **7 lỗi `TERM`** + 8 `pronoun_clash` + 30 `untranslated` + 12 `south_safe` + 2 `calque` + 1 `south_review`.

### 1.2. Trạng thái 7 gói locale mới hiện có trong repo

| UniqueID | Tên mod | Tổng key | Key giống EN | Lỗi `lint-vi` | Cảnh báo `lint-vi` chính | Trạng thái |
| --- | --- | ---: | ---: | ---: | --- | --- |
| `skellady.SBVCP` | Sunberry Village (CP) | 5.306 | 196 | **23** | `untranslated:175, token_drop:52, calque:38, south_safe:29, ai_slop:20, glossary:14, pronoun_clash:2` | **Còn nặng nhất — cần biên tập nốt & chuẩn hóa xưng hô** |
| `Himetarts.ARV.CP` | Always Raining in the Valley | 1.880 | 18 | **51** | `calque:13, south_safe:8, untranslated:6, token_drop:2, glossary:2, ai_slop:1` | **Cần biên tập nốt `misc.json`, lễ hội, sự kiện, quà & dọn 51 lỗi `TERM`** |
| `Arknir.Jonghyuk` | Jonghyuk and Spanner | 1.691 | 71 | **7** | `untranslated:30, south_safe:12, pronoun_clash:8, calque:2` | **Cần biên tập nốt sự kiện phụ, `misc.json`, `items-locations.json` & dọn 8 `pronoun_clash`** |
| `Wildflour.SASS` | Rose and the Alchemist | 767 | 14 | 0 | `untranslated:2` (tên riêng `Rose`, `Wildflour` + 12 dòng trống `SASS_GardenFete`) | Đã xong biên tập vòng 1; xem xét giữ `tớ – cậu` (đang mượt) |
| `Squeaks.MGC.CP` | Metalcore Goes Cottagecore | 729 | 12 | 0 | `untranslated:9` (giá trị kỹ thuật/tên riêng) | Đã xong biên tập vòng 1; rà nhẹ phân tầng `Cambria` (0–4 tim `tôi – cậu`, 6+ tim/hẹn hò `chị – em` hoặc `mình – cậu`) |
| `SunberryTeam.SBVSMAPI` | Sunberry Village (SMAPI) | 76 | 2 | 0 | `untranslated:1` | Đã hoàn tất biên tập UI/Tarot/mua trang trại |
| `skellady.SBVCC` | Sunberry Companions | 18 | 0 | 0 | 0 | Đã hoàn tất biên tập từng câu |
| **Tổng cộng** | **7 gói còn lại** | **10.467** | **313** | **81** | — | — |

---

## 2. Nguyên tắc Xưng hô cho Chặng 1 (Sau rà soát)

1. **Bỏ tình trạng "đồng phục hóa" `tôi – cậu` / `tôi – bạn` vô hồn:** Trong `skellady.SBVCP`, hiện `tôi` chiếm **49,1%** tổng đại từ ngôi thứ nhất (`3.858` lượt) — cao gấp ~8 lần SVE (`6,3%`) và ~14 lần RSV (`3,4%`), khiến 13/20 NPC nghe đều đều giống nhau bất kể tuổi tác và gia hệ.
2. **Vẫn ĐƯỢC dùng `tớ – cậu`, `tôi – cậu`, `mình – cậu`, `bạn` khi ĐÚNG persona & hoàn cảnh:**
   - **Dùng `tớ – cậu`** cho nhóm bạn trẻ đồng trang lứa, hoạt bát, thân thiện (`Blake`, `Lyenne`, `Ezra`, `Aicha`, `Spanner`, `Wildflour`, `Rose`, hoặc `Diala/Derya` kiểu chủ quán thân mật).
   - **Dùng `tôi – cậu`** có chọn lọc ở giai đoạn 0–4 tim cho nhân vật đang giữ khoảng cách, tự ti, cọc cằn hoặc phóng khoáng chưa thân (`Sterling` 0–4 tim đang mặc cảm, `Jonghyuk` trước khi yêu, `Elias` 0–4 tim, `Ari` lúc cọc ban đầu, `Cambria` 0–4 tim khép kín).
   - **Phân tầng theo gia hệ & tuổi tác thực trong `Data/Characters` (`FriendsAndFamily`):** Người lớn tuổi (`Jumana`, `Miyoung`, `Silas`, `Ophelia`) phải xưng vai trên (`bà/cô/chú – cháu`); đàn chị chững chạc (`Maia`, `Nadia`, `Iman`, `Mia`, `Diala/Derya`) dùng `chị – em`; đàn anh chín chắn (`Henry`, `Elias`/`Sterling`/`Jonghyuk` khi thân/yêu) dùng `anh – em`; ác quỷ kiêu kỳ (`Reihana`) dùng `ta – cậu` (hoặc `ta – ngươi/em`); trẻ em (`Amina`) dùng `cháu – ${chú^cô}$` và gọi tên `@`.
3. **Quy tắc kỹ thuật với chia giới tính động:**
   - Trong `dialogue.json`, `events.json`, `festivals.json`: ưu tiên cú pháp inline `${anh^chị}$` / `${chú^cô}$` (đã kiểm chứng dùng rộng rãi ở RSV/SVE/SnS và được `tools/i18n.py lint-vi` hỗ trợ kiểm tra `GENDER-TOKEN`).
   - Trong `quests-mail.json` (`Data/mail`): **TUYỆT ĐỐI KHÔNG dùng dấu `^` trần** (vì `^` là ký tự xuống dòng trong thư SDV). Với NPC vai trên (`anh/chị/cô/chú/bà`) gọi `em/cháu` nên an toàn tuyệt đối; với NPC vai dưới hoặc ngang hàng, dùng tên `@` hoặc lược đại từ ngôi 2.
   - Trong tường thuật `%...`, `*...*`, `MapString`, mô tả vật phẩm, UI: lược đại từ `bạn/anh` dư thừa, không để `pronoun_clash` trộn `Em yêu` với `*nhìn bạn*`.

---

## 3. Bảng Hồ sơ Xưng hô Toàn bộ 31 NPC mới thêm (Hiện tại → Đề xuất sửa)

### 3.1. Sunberry Village (`skellady.SBVCP` — 20 NPCs)

Nguồn đối chiếu gia hệ: `mods-content/Sunberry Village/[CP] Sunberry Village/Data/NPCData/Dispositions.json` (`FriendsAndFamily`).

| Cụm gia đình | NPC (`Runtime ID`) | Tuổi / Giới / Hẹn hò | Quan hệ `FriendsAndFamily` | Xưng hô hiện tại & Lỗi đang có | Đề xuất xưng hô mới | Ghi chú persona & biên tập |
| --- | --- | --- | --- | --- | --- | --- |
| **Nhà 3 thế hệ** | **Jumana** (`JumanaSBV`) | Adult / Female / ❌ | Mẹ Maia, bà ngoại Amina | `bà – cháu` (112 `bà`, 68 `cháu`, hay gọi *"cháu yêu"*); có `ai_slop` (`Jumana.Dialogue.Mon`: *"Hôm nay thật là một ngày đẹp trời..."*) | **`bà – cháu`** *(giữ nguyên vai vế)* | Ấm áp, đôn hậu kiểu bà ngoại chủ tiệm hoa; dọn câu AI slop |
| | **Maia** (`MaiaSBV`) | Adult / Female / ❌ | Con gái Jumana, mẹ Amina | `tôi – cậu` (134 `tôi`, 34 `cậu`); `Maia.Dialogue.keahi_prank` dính calque *"Nói một cách lịch sự"* | **`chị – em`** | Mẹ đơn thân ~30s, thợ rèn làm cùng Silas, thẳng tính nhưng quan tâm; tách hẳn khỏi `tôi – cậu` đều đều |
| | **Amina** (`AminaSBV`) | Child / Female / ❌ | Con gái Maia, cháu ngoại Jumana | `cháu` – gọi `@` (118 `cháu`; gọi NPC khác là cô/bà/anh); đã rà khá sạch | **`cháu – ${chú^cô}$`** *(kết hợp gọi `@`)* | Giữ nét trẻ em lễ phép, ngắn gọn; đồng bộ vai vế với Jas/Vincent/Eloise |
| **Vợ chồng thợ rèn** | **Miyoung** (`MiyoungSBV`) | Adult / Female / ❌ | Vợ Silas, có các con trai lớn | Thoại thường `cô – cháu` (134 `cô`, 50 `cháu`); **nhưng lệch ở `festivals.json`** (`TwilightFestival2` nhảy `tôi – bạn`) + 2 lỗi `TERM` (`Resort_Shore`, `Tue8` "tri kỷ") | **`cô – cháu`** *(đồng bộ 100% file)* | Dịu dàng, chu đáo, hay hỏi ăn uống; dọn toàn bộ `festivals.json`/`events.json` nhảy ngôi |
| | **Silas** (`SilasSBV`) | Adult / Male / ❌ | Chồng Miyoung, thợ rèn lâu năm | **`tôi – cậu`** (123 `tôi`, 44 `cậu`) — **LỆCH VAI VẾ VỚI VỢ** (Miyoung xưng `cô – cháu`) | **`chú – cháu`** | Chỉnh đồng bộ thành `chú – cháu` cho đúng cặp vợ chồng lớn tuổi trong làng |
| **Nhà Ari – Elias – Blake** | **Elias** (`EliasSBV`) | Adult / Male / ✅ *(có nhánh Marriage)* | Chồng cũ Ari, bố Blake | Thường: `tôi – cậu` (159 `tôi`, 63 `cậu`); Hôn nhân (106 keys): `anh – em` (239 `anh`, 159 `em`); `FishCompendium.AlreadySeen` nháp máy `tôi – anh`; 4 lỗi `TERM` ("tình yêu của anh/em") | **0–4 tim: `tôi – cậu` (hoặc `anh – em` luôn)** → **Thân/Hẹn hò/Cưới: `anh – em`** | Thủ thư điềm đạm, hay ngại ngùng; sửa `FishCompendium` và toàn bộ 4 lỗi `TERM` |
| | **Ari** (`AriSBV`) | Adult / Male / ❌ | Chồng cũ Elias, bố Blake | `tôi – cậu` (141 `tôi`, 51 `cậu`); `DSVFQC.Dialogue.AriQueen.AriSpouse` dùng `anh – em`; 3 lỗi `TERM` (`Tue8` em-dash, `Wed6` "bạn hiền", `Gift.Negative.Ari`) | **0–4 tim: `tôi – cậu`** *(cọc, kín tiếng)* → **6+ tim: `anh – em`** *(hoặc `chú – cháu` nếu muốn nhấn vai bố Blake)* | Nên giữ `tôi – cậu` lúc cọc ban đầu rồi chuyển `anh – em` khi mở lòng (khớp `AriSpouse` & ngang vai Elias) |
| | **Blake** (`BlakeSBV`) | Adult / Male / ❌ | Con trai Ari & Elias, bạn thân Lyenne | `tôi – cậu` (127 `tôi`, 37 `cậu`) | **`tớ – cậu`** *(hoặc `em – ${anh^chị}$`)* | Sinh viên hay kêu deadline & mê game — `tớ – cậu` rất hợp chất bạn trẻ năng động |
| | **Lyenne** (`LyenneSBV`) | Adult / Female / ❌ | Bạn thân đồng trang lứa với Blake | `tôi – cậu` (154 `tôi`, 44 `cậu`); 2 lỗi `TERM` em-dash (`Sun2`, `fall_1`) | **`tớ – cậu`** *(hoặc `em – ${anh^chị}$`)* | Hoạt bát, thích bày trò cùng Blake, xưng `tớ – cậu` nghe tự nhiên hơn hẳn `tôi – cậu` |
| **Nhà Ezra – Nadia & Iman** | **Nadia** (`NadiaSBV`) | Adult / Female / ❌ | Chị gái Ezra | `tôi – cậu` (125 `tôi`, 10 `cậu`); **21/74 key là `Placeholder.` từ upstream** | **`chị – em`** | Chị gái từng sống thành phố, tự tin, phóng khoáng; giữ nguyên 21 key `Placeholder.` của upstream |
| | **Ezra** (`EzraSBV`) | Adult / Male / ❌ | Em trai Nadia, bạn Iman | `tôi – cậu` (157 `tôi`, 57 `cậu`); `DSVFQC.EzraSpouse` dùng `anh – em`; 1 lỗi `TERM` (`EliasHouseBegin`) + calque (`Sat6`, `fall_1`) | **`tớ – cậu`** *(nhánh `EzraSpouse` giữ `anh – em`)* | Thiết kế thời trang xởi lởi, sôi nổi — `tớ – cậu` rất đúng tính cách |
| | **Iman** (`ImanSBV`) | Adult / Female / ❌ | Bạn Ezra | `tôi – cậu` (153 `tôi`, 41 `cậu`); 3 lỗi `TERM` (`ImanSpouse` "tình yêu của em", `Gift.Negative.Iman` em-dash, `Resort_Entering` "mang lại cảm giác") | **`chị – em`** *(hoặc giữ `tôi – cậu` ở 0–4 tim vì tính hơi khô/công việc)* | Làm web tự do, giọng điềm tĩnh hơi khô; chuyển `chị – em` (hoặc giữ `tôi – cậu` lúc chưa thân) |
| **Quán cà phê mèo D&D** | **Diala** (`DialaSBV`) | Adult / Female / ❌ | Bạn thân / bạn đời Derya | `tôi – cậu` (128 `tôi`, 45 `cậu`); `festivals.json`/`misc.json` còn nháp máy + 4 lỗi `TERM` (`Resort_Volcano`, `spring_1`, `Gift.MakiRoll`, `Gift.Sashimi`) | **`chị – em`** *(hoặc **`tớ – cậu`** thân thiện đồng bộ cặp đôi)* | Dịu dàng, hay xem tarot; tránh lẫn `bọn tôi` / `chúng tôi – các bạn` |
| | **Derya** (`DeryaSBV`) | Adult / Female / ❌ | Bạn thân / bạn đời Diala | `tôi – cậu` (166 `tôi`, 42 `cậu`); `Festivals.RSVGathering.Derya` nháp máy nặng (`chúng tôi – các bạn`), `Animations.Derya.Phone` nửa Anh nửa Việt gọi Player là `anh`; 2 lỗi `TERM` (`Sun2`) | **`chị – em`** *(hoặc **`tớ – cậu`** đồng bộ với Diala)* | Cởi mở, hay dạy kèm toán cho Amina (với Amina xưng `cô – cháu`) |
| **Nhà trọ Serenity** | **Ophelia** (`OpheliaSBV`) | Adult / Female / ❌ | Chủ nhà trọ Serenity, quen Marlon & Gil | **VỠ NẶNG NHẤT SBVCP:** Intro `tôi – cậu`, nhưng thoại thường nhảy loạn `tôi – ta` (`Mon`), `tôi – anh` (`Fri8`), `cưng – anh – bạn – tôi` (`Mon6`), `tớ – bạn` (`Tue6`); `Wed6` dịch *"guild"* thành *"khu nhà tù"* + `♪ssisss...`; **~5+ key còn nguyên tiếng Anh** (`EliasHouseBegin`, `Fri6`, `Fri8`, `Thu2`, `Thu6`, `Wed`); 2 `pronoun_clash` | **`cô – cháu`** *(hoặc **`chị – em`**)* | Cựu thành viên Hội Thám Hiểm phong thái điềm đạm, chững chạc; **bắt buộc dịch biên tập lại toàn bộ 79 key `Ophelia.Dialogue.*` + lễ hội/sự kiện** |
| **Cặp Ác quỷ** | **Aicha** (`AichaSBV`) | Adult / Female / ❌ | Ác quỷ đi cùng Reihana | **`tớ – cậu`** (148 `tớ`, 35 `cậu`); đã biên tập kỹ đợt 13/12 | **`tớ – cậu`** *(giữ nguyên — đã rất mượt)* | Nhí nhảnh, tinh nghịch, tương phản rõ với Reihana |
| | **Reihana** (`ReihanaSBV`, biệt danh `Rei`) | Adult / Female / ❌ | Ác quỷ đi cùng Aicha | Chủ đạo `tôi – cậu` (136 `tôi`, 29 `cậu`), **nhiều câu nháp máy hỏng nặng**: `Mon` nhảy `tớ – các bạn`, `Fri8` dịch sai nghĩa hoàn toàn (*"squish her"* → *"chà đạp cô ấy"*); 1 lỗi `TERM` (`Tue6`) | **`ta – cậu`** *(0–4 tim có thể `ta – ngươi/cậu`)* | Ác quỷ kiêu kỳ, lạnh, mỉa ngắn — `ta – cậu` tạo khí chất bề trên sắc bén, tách biệt hẳn với Aicha (`tớ – cậu`) |
| **Sinh vật / Trẻ em** | **Moon** (`MoonSBV`) | Child / Female / ❌ | Sinh vật nhỏ học chiêm tinh từ Diala | Tự xưng **`Moon`** – gọi Player là **`bạn`** (95 lần); 1 lỗi `TERM` (`SterlingApology`) | **`Moon – cậu`** *(hoặc `Moon – ${anh^chị}$` / gọi tên `@`)* | Giữ thói quen tự gọi ngôi 3 *Moon* cực dễ thương, bỏ hẳn chữ `bạn` sượng kiểu dịch máy |
| | **Raccoon** (`RaccoonSBV`) | Child / Male / ❌ | Gấu trúc Mỹ (`169` keys tường thuật) | **NHÁP MÁY HỎNG TOÀN BỘ:** dịch *"The raccoon"* thành *"Các mảnh ghép"*, *"Những cuộc vây hãm"*, *"Những người"*; gọi gấu trúc là `hắn / anh ta / ông`, gọi Player là `anh / bạn` (`243 anh`, `105 ta`, `47 bạn`) | **Ngôi 3 thuần: `con gấu trúc / nó`** *(lược đại từ Player)* | Viết lại sạch toàn bộ 169 key tường thuật `RaccoonDialogue.*`, giữ nguyên ID vật phẩm `[829]` và lệnh `#$t` |
| | **Pan** (`PanSBV`) | Child / Female / ❌ | Sinh vật nhỏ | **43/46 key là `Placeholder.` từ upstream**; 3 key Mưa Xanh (`GreenRain`, `GreenRainFinished`, `GreenRain_2`) còn nửa Anh nửa Việt (*"%Pan seems to be unbothered..."*, *"Vì vậy, những gì! Cây!"*) | **Ngôi 3 (`Pan / nó`)** *(chỉ dịch 3 key có nội dung)* | Giữ nguyên 43 key `Placeholder.` của upstream; sửa sạch 3 key Mưa Xanh |

### 3.2. Always Raining in the Valley (`Himetarts.ARV.CP` — 5 NPCs)

| NPC (`Runtime ID`) | Tuổi / Giới / Hẹn hò | Vai trò & Quan hệ | Xưng hô hiện tại & Lỗi đang có | Đề xuất xưng hô mới | Ghi chú biên tập |
| --- | --- | --- | --- | --- | --- |
| **Sterling** (`Sterling`) | Adult / Male / ✅ | Em họ Henry, từng sa sút rượu/nghiện, đang hồi phục | Thường: `tôi – cậu` (806 `tôi`, 481 `cậu`); Hẹn hò/Cưới: `anh – em` (395 `anh`, 258 `em`); **`misc.json` còn nháp máy nặng** (`ARV.RoomSterlingDiary`, `ContinueInvitationToAA.0`: *"em yêu. Tôi phải nói!"*, `ARVGoAhead.0`: *"hắn"*); **48+/51 lỗi `TERM`** (em-dash `—`, "bạn hiền", "tình yêu của anh") | **0–4 tim: `tôi – cậu`** *(mặc cảm/tự ti — rất hợp context)* → **6+ tim bạn thân: `tớ – cậu`** *(hoặc giữ `tôi – cậu`)* → **Hẹn hò/Cưới: `anh – em`** | Giữ chiều sâu tâm lý của Sterling; dọn sạch toàn bộ `misc.json`, `festivals.json`, `events.json` và 51 lỗi `TERM` |
| **Henry** (`Henry`) | Adult / Male / ❌ | Anh họ Sterling, chủ nông trại ở Grampleton | `tôi – cậu` (81 `tôi`, 60 `cậu` ở dialogue; 41 `tôi` ở festivals); thoại chính đã rà | **`anh – em`** *(hoặc giữ `tôi – cậu` đồng nghiệp nông dân nếu muốn trung tính; ưu tiên `anh – em` để ra chất anh họ chín chắn)* | Dọn calque ở `WinterStar.SterlingMarried.Henry_y2.1` và `misc.json` (`ARV.HenryBookshelf.*`) |
| **Mia** (`Mia`) | Adult / Female / ❌ | Bạn đời Henry, hay nướng bánh | `tôi – cậu` (93 `tôi`, 53 `cậu`); thoại chính & thư đã rà; `misc.json` (`ARV.AboutMia.0`) còn nháp máy *"Vậy tôi sẽ nhận nó bạn và Mia có được tốt?"* | **`chị – em`** *(hoặc **`tớ – cậu`** ấm áp thân thiện)* | Sửa sạch `misc.json` (`AboutMia.*`) và `festivals.json` của Mia |
| **Muffin** (`ARVMuffin`) | Child / Female / ❌ | Mèo ở nhà Mia–Henry | Không có thoại NPC trực tiếp; xuất hiện trong 2 lá thư chơi chữ (`Gấu` / `tôi – cậu`) & mô tả bánh | Giữ chơi chữ dễ thương trong thư, bỏ `bạn` sượng | Kiểm giữ nguyên lệnh phát vật phẩm `%item ... %%` |
| **Cookie** (`ARVCookie`) | Child / Male / ❌ | Động vật companion | 0 key thoại trực tiếp | Không cần sửa | — |

### 3.3. Jonghyuk and Spanner (`Arknir.Jonghyuk` — 2 NPCs chính + Raymond phụ)

| NPC (`Runtime ID`) | Tuổi / Giới / Hẹn hò | Vai trò & Quan hệ | Xưng hô hiện tại & Lỗi đang có | Đề xuất xưng hô mới | Ghi chú biên tập |
| --- | --- | --- | --- | --- | --- |
| **Jonghyuk** (`Jonghyuk`) | Adult / Male / ✅ | Phóng khoáng, lãng tử, "Sếp" của Spanner | Thường/lễ hội: `tôi – cậu`; Hẹn hò/Cưới: `anh – em`; **8 cảnh báo `pronoun_clash`** ở `Jonghyuk.Marriage.*` (trộn *"Em yêu"* với *"*Jonghyuk nhìn bạn. Bạn đáp...*"*); 7 lỗi `TERM` toàn mod (6 em-dash + 1 *"tình yêu của..."* tại `MapString.jh.journal6`) | **Thường: `tôi – cậu`** → **Hẹn hò/Cưới: `anh – em`** *(giữ trục hiện tại vì đã hợp persona và đã rà kỹ 200 key hôn nhân + lễ cưới + lễ hội)* | Dọn 8 `pronoun_clash`, 7 lỗi `TERM`, 12 `south_safe`, sự kiện phụ & `misc.json` (`jhMount.*`, `jhInterlude*`, `LanhyukBoxing.*`, `event-RaymondIntroduction.*`) |
| **Spanner** (`Spanner`) | Teen/Young / Male / ❌ | Đàn em đồng hành, gọi Jonghyuk là `Sếp`, thân với Amina | **`tớ – cậu`** (66 `tớ`, 16 `cậu`; xưng `cháu` với bề trên trong `jhInterlude4/5`); có ~14+ key `PLACEHOLDER` từ upstream | **`tớ – cậu`** *(hoặc `em – ${anh^chị}$`; `tớ – cậu` đang rất hợp chất đàn em năng động)* | Giữ nguyên `PLACEHOLDER` upstream; rà đồng bộ thoại Spanner trong `event-RPGSpanner1.*` (75 keys) và `jhInterlude*` |
| **Raymond** (`jhRay`, nhân vật sự kiện) | Adult / Male / ❌ | Hacker xuất hiện trong `event-RaymondIntroduction` (118 keys) | Có 1 lỗi `TERM` (`MP.Greeting.Raymond` em-dash); sự kiện 118 keys cần rà tự nhiên | `tôi – cậu` / `tớ – cậu` tùy ngữ cảnh hội thoại | Rà toàn cảnh `event-RaymondIntroduction.1..118` |

### 3.4. Các mod mới đã hoàn tất biên tập (Ghi nhận trạng thái)

| Mod | NPC | Xưng hô hiện tại | Trạng thái & Hành động (nếu cần) |
| --- | --- | --- | --- |
| `Wildflour.SASS` (767 keys) | **Wildflour**, **Rose** | Cả hai `tớ – cậu` với Player; Rose xưng `cháu` với Jumana/Miyoung/Linus, giữ tiếng kêu *chít* khi còn ngại | **0 lỗi `lint-vi`**. Đang rất mượt và hợp hoàn cảnh — **khuyến nghị giữ nguyên** (chỉ đổi Wildflour sang `chị – em` nếu muốn tách vai rõ hơn với Rose). |
| `Squeaks.MGC.CP` (729 keys) | **Cambria**, **Orchid** | Cambria: thường `tôi – cậu` (63,6%), hẹn hò `mình – cậu`; Orchid: tường thuật ngôi 3 | **0 lỗi `lint-vi`**. `tôi – cậu` ở 0–4 tim hợp persona khép kín/từng trải của Cambria; tùy chọn nâng giai đoạn 6+ tim & hẹn hò sang `chị – em` hoặc giữ nguyên `mình – cậu`. |
| `SunberryTeam.SBVSMAPI` (76 keys) | UI / Tarot / Ari shop | UI trung tính | **0 lỗi `lint-vi`**. Đã xong. |
| `skellady.SBVCC` (18 keys) | Thú nhỏ Sunberry | Tường thuật ngắn | **0 lỗi `lint-vi`**. Đã xong. |

---

## 4. Kiểm kê Chi tiết theo Tệp & Toàn bộ 81 Lỗi `lint-vi` của 3 Mod còn lại

### 4.1. `skellady.SBVCP` (5.306 keys — 23 lỗi `TERM`, 2 `pronoun_clash`, 175 `untranslated`, 52 `token_drop`, 38 `calque`, 29 `south_safe`, 20 `ai_slop`, 14 `glossary`)

#### Phân bổ 7 tệp JSON & điểm nghẽn từng tệp
| Tệp | Tổng key | Giống EN (`placeholder` / khác) | Phân bổ prefix chính & Tình trạng thực tế |
| --- | ---: | ---: | --- |
| `dialogue.json` | 2.567 | 93 (`77` / `16`) | `Gift:266, Elias:205, Moon:205, RaccoonDialogue:169, Derya:115, Diala:110, Ari:83, Maia:83, Aicha:82, Reihana:82, Blake:81, Ezra:81, Jumana:81, Amina:79, Lyenne:79, Ophelia:79, Iman:78, Miyoung:78, Silas:78, Nadia:74, Pan:46, DSVFQC:38, Birthday:33, MeetDND:19, Autographed:12, MapString:10, Romance:6`... **Đang hỏng nặng:** Ophelia (lọt EN nguyên câu ở `EliasHouseBegin`, `Fri6`, `Fri8`, `Thu2`, `Thu6`, `Wed` + nháp máy vỡ xưng hô), RaccoonDialogue (169 key dịch máy sai hoàn toàn), Reihana (`Mon`, `Fri8` sai nghĩa), Pan (3 key GreenRain nửa Anh nửa Việt), Gift (266 key còn xưng `tôi – cậu` đồng loạt & 3 lỗi `TERM`). |
| `events.json` | 1.113 | 18 (`0` / `18`) | Các sự kiện `event-200314xx` (hơn 40 cảnh: `event-20031487:34, 20031435:33, 20031481:33, 20031411:32, 20031488:29, 20031412:28, 20031443:27, 20031427:26...`). 18 key giống EN chủ yếu là dấu `...`, `...!$7`, `...$s%fork`. **Cần biên tập lại toàn bộ thoại theo đúng người nói trong patch CP** và khớp xưng hô mới ở Mục 3.1. |
| `festivals.json` | 749 | 39 (`1` / `38`) | `Festivals:163`, thoại xem phim & lễ hội của từng NPC (`Elias:33, Moon:33, Aicha:32`, các NPC khác ~31 keys/người). **38 key giống EN là tường thuật xem phim `*.DuringMovie`** còn nguyên tiếng Anh (`Ari.FallMovie1.Dislike.DuringMovie`: `"%Ari flinches in his seat."`, `Blake.SummerMovie0.Dislike.DuringMovie`, `Derya.FallMovie1.Dislike.DuringMovie`...). Nhiều câu lễ hội là nháp máy (`Festivals.RSVGathering.Derya`: *"Chúng tôi xin phép để bắt đầu..."*; `Miyoung.Dialogue.TwilightFestival2`: nhảy sang `tôi – bạn`). |
| `items-locations.json` | 412 | 19 (`1` / `18`) | `MapString:160, FishCompendium:76, Sunberry:56, SBV:37, WorldMap:25, NPC_Relationships:22, MarketSpecial:21`. **Cần sửa mạnh:** `MapString` còn nháp máy (`MapString.dd.house14`: *"'Red Moon hoa hồng'. Anh không biết..."*; `MapString.GoddessLoreAuthorsNote` còn nguyên tiếng Anh!), `Elias.FishCompendium.AlreadySeen` gọi Player là `anh` + giọng dịch máy; giữ nguyên giờ câu cá `6:00 - 14:00` và `???`. |
| `misc.json` | 260 | 27 (`0` / `27`) | `SBV:184, Name:20, skellady:12, Animations:6, MP:6, Wizard:6, Autographed:5, MeetDND:4, Moon:3`. **Nháp máy sai nghĩa nghiêm trọng ở tên & mô tả vật phẩm:** `SBV.AlpacaWool.Name` bị dịch thành **`"Đơn thuốc lá"`**, `SBV.DolomitePowder.Description` bị dịch thành *"Một loại thuốc súng có hiệu quả được dùng trong thuốc độc."* **27 key giống EN** gồm `Animations.Diala.Meditate/Nap/Read`, `Animations.Iman.Sport`, `Moon.Roommate.patio_3` còn nguyên tiếng Anh, còn `Animations.Derya.Phone` nửa Anh nửa Việt. |
| `quests-mail.json` | 196 | 0 (`0` / `0`) | `SBV:98, Mail:90, skellady:8`. Đã biên tập phần lớn ở lượt trước (19 đơn hàng đặc biệt, thư lễ hội); chỉ cần rà đồng bộ xưng hô mới (Silas, Maia, Diala, Derya, Ophelia, Reihana...) và bảo toàn `%item ... %%`, khung thư, `^` xuống dòng. |
| `config-ui.json` | 9 | 0 (`0` / `0`) | Đã rà sạch. |

#### Danh sách đầy đủ toàn bộ 23 lỗi `[ERR] [TERM]` & 2 `[WARN:pronoun_clash]` của `skellady.SBVCP`
1. **Em-dash / en-dash (`—`/`–`) — 12 keys:**
   - `dialogue.json:Ari.Dialogue.Tue8`
   - `dialogue.json:Derya.Dialogue.Sun2` *(dính thêm lỗi `'tri kỷ'`)*
   - `dialogue.json:Ezra.Dialogue.EliasHouseBegin`
   - `dialogue.json:Gift.MakiRoll.Diala`
   - `dialogue.json:Gift.Negative.Ari`
   - `dialogue.json:Gift.Negative.Iman`
   - `dialogue.json:Gift.Sashimi.Diala`
   - `dialogue.json:Lyenne.Dialogue.Sun2`
   - `dialogue.json:Lyenne.Dialogue.fall_1`
   - `dialogue.json:Moon.Dialogue.SterlingApology`
   - `dialogue.json:Reihana.Dialogue.Tue6`
2. **Dịch word-by-word `'tình yêu của anh/em/đời'` — 5 keys:**
   - `dialogue.json:DSVFQC.Dialogue.ImanQueen.ImanSpouse`
   - `dialogue.json:Elias.Dialogue.GreenRain`
   - `dialogue.json:Elias.Marriage.Dialogue.winter_24`
   - `dialogue.json:Elias.Marriage.Good_5`
   - `dialogue.json:Romance.SpouseStardrop.Elias`
3. **Cụm AI slop `'mang lại cảm giác'` — 4 keys:**
   - `dialogue.json:Diala.Dialogue.Resort_Volcano`
   - `dialogue.json:Diala.Dialogue.spring_1`
   - `dialogue.json:Iman.Dialogue.Resort_Entering`
   - `dialogue.json:Miyoung.Dialogue.Resort_Shore`
4. **Hán-Việt sáo `'tri kỷ'` & `'bạn hiền'` — 3 lỗi (2 key mới + 1 trùng Derya):**
   - `dialogue.json:Ari.Dialogue.Wed6` (`'bạn hiền'`)
   - `dialogue.json:Derya.Dialogue.Sun2` (`'tri kỷ'`)
   - `dialogue.json:Miyoung.Dialogue.Tue8` (`'tri kỷ'`)
5. **Cảnh báo `pronoun_clash` — 2 keys:**
   - `dialogue.json:Ophelia.Dialogue.Mon6` (*"A, chào cưng. Rất vui được gặp lại anh. Bạn có có có bất kỳ sinh vật sinh sản?"*)
   - `dialogue.json:Ophelia.Dialogue.Tue6` (*"Tớ phải đối phó với một gã 'phụ' trước đó..."*)

---

### 4.2. `Himetarts.ARV.CP` (1.880 keys — 51 lỗi `TERM`, 13 `calque`, 8 `south_safe`, 6 `untranslated`, 2 `token_drop`, 2 `glossary`, 1 `ai_slop`)

#### Phân bổ 7 tệp JSON & điểm nghẽn từng tệp
| Tệp | Tổng key | Giống EN | Phân bổ prefix chính & Tình trạng thực tế |
| --- | ---: | ---: | --- |
| `dialogue.json` | 1.069 | 0 | `Sterling:519, ARV:168, Henry:59, Mia:48, SterlingSobrietyAnniversary:22, SterlingRelapse:18, MoonlightJellies:15, BusBreakdown:11, CooperFarms:11, ext:11, SterlingBikeRide:10, SterlingNightSwim:10`... Thoại 4 mùa & 135 key hôn nhân Sterling + 50 key Henry + 48 key Mia đã rà trước đó, nhưng **còn 36 lỗi `TERM`** (chủ yếu em-dash `—` ở các cảnh `AAHall`, `ARV.About*`, `SterlingRelapse`, `SterlingSobrietyDinner`, `Sterling.Gift.*` và 2 lỗi `'bạn hiền'`) + cần rà lại phản hồi quà & đồng bộ xưng hô Henry (`anh – em`), Mia (`chị – em` / `tớ – cậu`). |
| `misc.json` | 607 | 15 (`1` / `14`) | `ARV:309, ARVGoAhead:37, SterlingShaneParty:27, SterlingSobrietyDinner:18, SterlingRelapse:17, SterlingSobrietyAnniversary:17, SterlingsNewJob:16, SterlingBikeRide:15, CooperFarms:13, BusBreakdown:12, HimeTarts:12, SterlingTrainTracks:12`... **Phần yếu nhất của ARV:** nhiều câu vẫn là nháp máy cứng (`ARV.ARVBookshelf.1`, `ARV.RoomSterlingDiary`: *"Với sự liên lạc với Sterling, anh đã quyết định không ghi chép nhật ký cá nhân của anh ta"*, `ARV.AboutMia.0`: *"Vậy tôi sẽ nhận nó bạn và Mia có được tốt?"*, `ARVGoAhead.0`: *"Nhắm mắt hắn lại"*, `ContinueInvitationToAA.0`: *"em yêu. Tôi phải nói!"*, `ARV.AboutFarm.14`: `ai_slop`, `ARV.SterlingDiary.6`: còn nguyên EN `"You skip over..."`) + **5 lỗi `TERM`**. |
| `festivals.json` | 137 | 0 | `ARV:20, SVFair:16, GatheringFestival:15, WinterStar:14, EmberofResolutions:13, IceFestival:12, FlowerDance:11, Luau:11, Sterling:10, MarriedSterling:8, EggFestival:5`. Còn **7 lỗi `TERM`** (`ARV.DATE.Sunflowers.4/5/6/8`, `FlowerDance_Accept_Roommate`, `FlowerDance_Accept_Spouse` x2) + cần rà toàn bộ lời lễ hội theo xưng hô mới. |
| `events.json` | 9 | 0 | `SummitEvent_Dialogue3_Sterling:6, ext:2, Event:1`. Còn **3 lỗi `TERM`** em-dash (`SummitEvent_Dialogue3_Sterling.3`, `ext.event.animalshop...`, `ext.event.mountain...`). |
| `items-locations.json` | 28 | 3 | 3 key giống EN là tên riêng `Henry`, `Mia`, `Sterling` (hợp lệ). |
| `quests-mail.json` | 22 | 0 | `ext:20, Sterling:2`. Đã biên tập thư Mia/Henry/Muffin; rà đồng bộ xưng hô Henry/Mia nếu đổi từ `tôi – cậu`. |
| `config-ui.json` | 8 | 0 | Đã rà sạch. |

#### Danh sách đầy đủ 51 lỗi `[ERR] [TERM]` của `Himetarts.ARV.CP`
- **Em-dash / en-dash (`—`/`–`) — 46 keys:**
  - `dialogue.json` (34): `AAHall.3`, `AAHall.5`, `AAHall.6`, `ARV.AboutKai.13`, `ARV.AboutMia.4`, `ARV.AboutMia.8`, `ARV.AboutPierre.5`, `ARV.AboutPierre.8`, `ARV.AboutRipley.3`, `ARV.sterling.garage.007`, `ARVGoAhead.3`, `AnxiousCook.0`, `ContinueInvitationToAA.2`, `MarriedSterling.HenryHelp.married.004`, `Sterling.Dialogue.Saloon_Thu6`, `Sterling.Gift.AcceptBirthdayGift_(O)203`, `Sterling.Gift.AcceptBirthdayGift_(O)421`, `Sterling.Gift.AcceptBirthdayGift_(O)421.Dating`, `Sterling.NeedHelp.2`, `Sterling.SterlingDrugs`, `Sterling.SterlingTrash`, `SterlingPierreMakeup.9`, `SterlingPukeTrashcan.8`, `SterlingRelapse.9`, `SterlingRelapse.10`, `SterlingRelapse.13`, `SterlingRelapse.20`, `SterlingRelapse.29`, `SterlingSilverChip.6`, `SterlingSobrietyDinner.5`, `SterlingSobrietyDinner.11`, `SterlingSobrietyDinner.16`, `SterlingTrainTracks.14`, `ext.dialogue.sterling.mobilephonegoodbye.0a4051`.
  - `events.json` (3): `SummitEvent_Dialogue3_Sterling.3`, `ext.event.animalshop.crookshanks-dynamicss-ha.5cf4ae`, `ext.event.mountain.40180004-e-40180003-z-wi.02922a`.
  - `festivals.json` (4): `ARV.DATE.Sunflowers.4`, `ARV.DATE.Sunflowers.5`, `ARV.DATE.Sunflowers.6`, `ARV.DATE.Sunflowers.8`.
  - `misc.json` (5): `SterlingRelapse.18`, `SterlingShaneParty.11`, `SterlingSobrietyAnniversary.1`, `SterlingSobrietyDinner.23`, `SterlingSobrietyDinner.24`.
- **Sáo `'bạn hiền'` — 3 keys:**
  - `dialogue.json:Sterling.ExtraDialogue_Town_DumpsterDiveComment_Adult.1`
  - `dialogue.json:SterlingRelapse.19`
  - `festivals.json:Sterling.Dialogue.FlowerDance_Accept_Roommate`
- **Word-by-word `'tình yêu của anh/em'` — 2 keys:**
  - `festivals.json:Sterling.Dialogue.FlowerDance_Accept_Spouse`
  - `festivals.json:Sterling.Marriage.FlowerDance_Accept_Spouse`

---

### 4.3. `Arknir.Jonghyuk` (1.691 keys — 7 lỗi `TERM`, 8 `pronoun_clash`, 30 `untranslated`, 12 `south_safe`, 2 `calque`)

#### Phân bổ 7 tệp JSON & điểm nghẽn từng tệp
| Tệp | Tổng key | Giống EN | Phân bổ prefix chính & Tình trạng thực tế |
| --- | ---: | ---: | --- |
| `dialogue.json` | 783 | 45 (`14` / `31`) | `Jonghyuk:299` (gồm 200 key `Jonghyuk.Marriage.*` đã rà), `Spanner:84` (49 key đã rà, còn `PLACEHOLDER` upstream), `jhInterlude1/4/5`, `LanhyukBoxing:17`, `WeddingJonghyuk:16`, `jhHarveyInterlude:12`, `jhSpannerMoonYes:7`, `jhMount:5`. **Cần xử lý:** 8 cảnh báo `pronoun_clash`, 3 lỗi `TERM` em-dash (`MP.Greeting.Raymond`, `jhDinerDash.3`, `jhMoon3.0`), và biên tập nốt các đoạn `jhInterlude*`, `LanhyukBoxing`, `jhHarveyInterlude`. |
| `events.json` | 518 | 10 (`0` / `10`) | Đã rà 5 cảnh (nhảy, cà phê, tarot, thác nước, hồ hang + lễ hội thả đèn). **Còn chưa rà kỹ:** `event-RaymondIntroduction:118`, `event-RPGSpanner1:75`, `event-jhHarvey:35`, `event-SterlingFound:33`, `event-Wrench:32` (còn 2 lỗi `TERM`: `event-SterlingFound.16`, `event-Wrench.32`). |
| `misc.json` | 283 | 12 (`0` / `12`) | `jhInterlude5:26, jhMount:21, LanhyukBoxing:20, jhMount_explain1:19, WeddingJonghyuk:13, jhHarveyInterlude:10, jhInterlude4:9, jhMoon1:9, jhMount_Calm:9, jhMount_Kiss:9, jhOrderUp:9, jhDinerDash:8`... Còn 1 lỗi `TERM` (`jhInterlude4.3`), nhiều đoạn tường thuật `jhMount.*` vẫn còn chữ `bạn` sượng (*"để bạn tựa thoải mái hơn vào vòm ngực rộng của anh ấy"*). |
| `items-locations.json` | 32 | 0 | `MapString:30, Sunberry:2`. Còn 1 lỗi `TERM` (`MapString.jh.journal6` — `'tình yêu của...'`) và 2 `calque` (`MapString.jh.punch`, `MapString.jh.punch2`). |
| `festivals.json` | 69 | 3 (`3` / `0`) | Đã rà sạch ở lượt trước (3 key trống khớp EN). |
| `quests-mail.json` | 4 | 1 | `jhNachoQuestion: "Nacho?"` (tên món ăn, hợp lệ). |
| `config-ui.json` | 2 | 0 | Đã rà sạch. |

#### Danh sách đầy đủ 7 lỗi `[ERR] [TERM]` & 8 `[WARN:pronoun_clash]` của `Arknir.Jonghyuk`
- **7 lỗi `TERM`:**
  1. `dialogue.json:MP.Greeting.Raymond` (em-dash)
  2. `dialogue.json:jhDinerDash.3` (em-dash)
  3. `dialogue.json:jhMoon3.0` (em-dash)
  4. `events.json:event-SterlingFound.16` (em-dash)
  5. `events.json:event-Wrench.32` (em-dash)
  6. `misc.json:jhInterlude4.3` (em-dash)
  7. `items-locations.json:MapString.jh.journal6` (`'tình yêu của anh/em/đời'`)
- **8 cảnh báo `pronoun_clash`:**
  - `dialogue.json:Jonghyuk.Marriage.Bad_4` & `.GN`
  - `dialogue.json:Jonghyuk.Marriage.Good_3` & `.GN`
  - `dialogue.json:Jonghyuk.Marriage.Neutral_3` & `.GN`
  - `dialogue.json:Jonghyuk.Marriage.Rainy_Night_5` & `.GN`
  - *Nguyên nhân:* Lời thoại gọi `"@? Em yêu?"` nhưng ngay trong câu mô tả hành động đi kèm lại viết `'*Jonghyuk nhìn bạn, vẻ lo lắng. Bạn đáp...'*`. **Sửa:** Lược chữ `bạn` thành hành động gọn tự nhiên (hoặc đổi theo ngôi hợp cảnh) không xung đột `Em yêu`.

---

## 5. Kế hoạch Triển khai Chặng 1 theo từng Lô (Execution Batches)

Triển khai tuần tự từ nhóm sửa lỗi cứng nhanh → nhóm hỏng nặng nhất → nhóm đồng bộ rộng, sau mỗi lô chạy ngay `python3 tools/i18n.py verify` và `lint-vi --mod <UniqueID>` để không tạo lỗi hồi quy.

| Lô | Phạm vi cụ thể | Khối lượng ước tính | Mục tiêu đầu ra |
| --- | --- | ---: | --- |
| **Lô 1A** *(✅ Xong)* | **`Arknir.Jonghyuk` (chốt sạch 100%)**: dọn 7 lỗi `TERM`, 8 `pronoun_clash`, 12 `south_safe`, 1 `south_review`, 2 `calque`, soát 5 cảnh sự kiện phụ (`event-RaymondIntroduction`, `event-RPGSpanner1`, `event-jhHarvey`, `event-SterlingFound`, `event-Wrench`) và `misc.json` (`jhMount.*`, `jhInterlude*`, `LanhyukBoxing.*`). | 84 keys đã sửa | Đạt **0 lỗi `lint-vi --strict`**, **0 `pronoun_clash`**, **0 `south_safe`/`south_review`/`calque`**, `verify` 0 lỗi (chỉ còn 30 ngoại lệ `untranslated` hợp lệ). |
| **Lô 1B** *(✅ Xong)* | **`Himetarts.ARV.CP` — phần lỗi & `misc.json`**: dọn trọn 51 lỗi `TERM` (46 em-dash, 3 `'bạn hiền'`, 2 `'tình yêu của...'`), dịch biên tập lại toàn bộ các cụm nháp máy trong `misc.json` (347 keys sửa: `ARV.RoomSterlingDiary`, `ARV.AboutMia.*`, `ARV.AboutFarm.*`, `ARVGoAhead.*`, `ContinueInvitationToAA.*`, `ARV.SterlingDiary.*`...). | 393 keys đã sửa | Đạt **0 lỗi `TERM`**, **0 `ai_slop`**, **0 `glossary`**, sạch dấu vết dịch máy trong `misc.json`. |
| **Lô 1C** *(✅ Xong)* | **`Himetarts.ARV.CP` — đồng bộ lễ hội, quà, thư & vai vế Henry/Mia**: rà `festivals.json` (65 keys sửa), `dialogue.json` (130 keys sửa: 48 Mia, 59 Henry, phản hồi quà, `give_pendant`, `RejectItem_(O)282.Marriage`), `quests-mail.json` (11 thư Henry/Mia), `misc.json` (7 keys); đồng bộ **Henry** (`anh – em`), **Mia** (`chị – em`), dọn sạch toàn bộ `calque`/`south_safe`/`south_review`/`token_drop`. | 213 keys đã sửa | `Himetarts.ARV.CP` đạt **0 lỗi `lint-vi --strict`**, **0 cảnh báo ngôn ngữ** (chỉ còn 4 tên riêng `Henry/Mia/Sterling/Sterling...`), `verify` 0 lỗi. |
| **Lô 1D** *(✅ Xong trọn bộ: 459 keys)* | **`skellady.SBVCP` — cụm hỏng nặng nhất (`Ophelia`, `Raccoon`, `Reihana`, `Pan`, `misc.json` vật phẩm)**: **Phần 1 (✅ xong):** dịch lại đủ 79 key `Ophelia.Dialogue.*` (`cô – cháu`), 82 key `Reihana.Dialogue.*` (`ta – cậu`), 3 key Mưa Xanh `Pan`, 125 key vật phẩm/Animations/Moon.Roommate/GoldenSunberry/Wizard trong `misc.json`. **Phần 2 (✅ xong):** viết lại đủ 169 key `RaccoonDialogue.*` + 7 key phản ứng `Raccoon*` liên quan (`DumpsterDiveComment`, `Introduction`, `Sam`, `Gus`, `Pierre`, `Spanner`, `Dao`) về ngôi 3 thuần **`con gấu mèo / nó`** (đồng bộ với toàn bộ 21 câu NPC Sunberry khác & `Arknir.Jonghyuk`), khôi phục toàn bộ lệnh `$t`/`#$t`/`#$action` bị nháp máy dịch hỏng. | 459 keys đã sửa | Đạt **0 lỗi & 0 cảnh báo** trên toàn bộ phạm vi Lô 1D (`verify` 0 lỗi, `pronoun_clash` 0 toàn repo, khôi phục 100% mã quà & trigger). |
| **Lô 1E** *(✅ Xong trọn bộ `dialogue.json`)* | **`skellady.SBVCP` — chuẩn hóa xưng hô & dọn toàn bộ lỗi trên `dialogue.json` (2.567 keys)**: **Phần 1 (✅ xong):** xóa sạch 22/22 lỗi `TERM`; chuẩn hóa `Silas` (`chú – cháu`), `Maia/Nadia/Iman/Diala/Derya` (`chị – em`), dọn `Jumana`/`Miyoung`. **Phần 2 (✅ xong):** chuẩn hóa `Blake/Lyenne/Ezra` (`tớ – cậu`), `Moon` (`Moon – cậu/@`), `Amina` (`cháu – ${chú^cô}$`), `Ari/Elias` (0–4 tim `tôi – cậu` → 6–10 tim & hôn nhân `anh – em`), đồng bộ toàn bộ `Gift.*` (266), `DSVFQC.*` (38), `Birthday.*` (33), `*.Crown.*`, `Autographed.*`, `MeetDND.*`, `SBV.PlayerKilled.*`, `SBVWedding.04`, `PipPepShop`, `SilasBlacksmith`, `MaiaWeapons`, `Aicha`. | 1.500+ keys ròng đã chuẩn hóa | Toàn bộ **`dialogue.json` (2.567 keys) đạt 0 lỗi & 0 cảnh báo ngôn ngữ** (chỉ còn `Placeholder.` upstream); `verify` 0 lỗi. |
| **Lô 1F** *(✅ Xong trọn bộ `festivals.json` & `items-locations.json`)* | **`skellady.SBVCP` — `festivals.json` (749 keys) & `items-locations.json` (412 keys)**: sửa sạch 4 lỗi `CHILD-PRONOUN` (`Moon.*Movie*`), 38 key `*.DuringMovie`, 33 `token_drop` dính `@`, toàn bộ `Festivals.*` / rạp phim / Luau / Lễ hội Chạng Vạng / thư lễ hội (`Mail.*`) và đồng bộ xưng hô cả 20 NPC; biên tập toàn bộ `items-locations.json` (dịch trọn 8 phần `MapString.GoddessLore*` & `library4`, viết lại `library1..9`, `librarybeta1..34`, 22 `NPC_Relationships.*`, 4 lỗi `"Comment"`, `Sunberry.Locations.*`, `WorldMap.Village.*`, `MarketSpecial.SeedPacket_*`, `SBV.*Seeds.*`, `Elias.FishCompendium.AlreadySeen*`). | 936 keys đã sửa (656 `festivals` + 280 `items-locations`) | Cả **`festivals.json` (749k)** và **`items-locations.json` (412k)** đạt **0 lỗi & 0 cảnh báo ngôn ngữ** (chỉ còn 1 `Placeholder.` upstream `Nadia.Dialogue.MovieInvitation`); xóa sạch `CHILD-PRONOUN` toàn repo; `verify` 0 lỗi. |
| **Lô 1G** *(✅ Xong trọn bộ `events.json` 1.113k & `quests-mail.json` 196k)* | **`skellady.SBVCP` — dịch tay 1.052 keys `events.json` (tổng 1.113/1.113k) & đồng bộ vai vế `quests-mail.json` (196k)**: **CẤM TUYỆT ĐỐI tải/chạy model dịch máy local.** Đã xóa sạch 1.052 key nháp OPUS-MT rồi đối chiếu trực tiếp actor từ `mods-content/Sunberry Village/` để dịch tay 100% từ EN (`Ezra/Iman/Jumana/Moon` + `event-20031410` → `event-WarpTotem`), đồng bộ vai vế cả 61 key đầu (`event-20031401..1409`) và toàn bộ 196 key `quests-mail.json` (sửa `Mail.DialaHotChocoLetter.Body` hết calque, giữ nguyên `^` xuống dòng và `%item ... %%`). | 1.113 keys `events` + 29 keys `quests-mail` | **`skellady.SBVCP` (5.306/5.306 keys) đạt 0 lỗi & 0 cảnh báo ngôn ngữ** trên cả 6 tệp JSON; `progress` đạt `76.173 / 76.173` (98/98). |
| **Lô 1H** *(✅ Xong — sẵn sàng sang Chặng 2)* | **Cập nhật hồ sơ máy đọc, dọn nốt cảnh báo nhỏ & chốt kiểm định Chặng 1**: đã nạp đủ **31 NPC mới** vào `i18n/character-graph.json` (tổng 110 nhân vật, sửa `Lenny` thành chị gái Lewis), nâng cấp `tools/i18n.py` + `i18n/glossary.json` (từ điển Sunberry + vá false-positive `mid_cap_pronoun`/`hông`), đồng bộ `Wildflour.SASS.json:Rose_Dialogue.Thu8` (`Dâu Nắng`) & `Arknir.Jonghyuk:spring_13`, ghi luật cấm model local và cập nhật mốc hoàn thành vào `plans/sunberry-east-scarp/03-viet-hoa.md`. *(Đóng gói `i18n.zip` cuối cùng gộp sang Lô 2J sau Chặng 2 để không đóng gói thừa.)* | Metadata + QA toàn bộ 7 mod mới | **7/7 mod mới đạt 0 lỗi `lint-vi --strict`**, `verify` **0 lỗi**, **0% nháp dịch máy còn sót**; sẵn sàng bước sang Chặng 2 (Plan 08). |

---

## 6. Checklist Kỹ thuật & Tiêu chí Nghiệm thu Chặng 1

### 6.1. Bẫy kỹ thuật bắt buộc kiểm tra khi sửa từng khóa
1. **Giữ nguyên 100% token & lệnh game:** `{{...}}`, `{0}`, `{1}`, `@`, `%farm`, `%spouse`, `%kid1`, `%item ... %%`, `#$b#`, `#$e#`, `$h`, `$s`, `$a`, `$u`, `$l`, `$0..$35`, `$y '...'`, `$q`, `$r`, `$t`, `$c`, `[ID]`, `\emote`, `\pause`.
2. **Phân biệt `^` theo ngữ cảnh:** Trong `Data/mail` (`quests-mail.json`), `^` là ký tự **xuống dòng** — tuyệt đối không viết cú pháp chia giới tính `nam^nữ` trần trong thư. Dùng `${anh^chị}$` cho thoại/sự kiện/lễ hội (không có khoảng trắng thừa trong `${...}$`).
3. **Không dịch nhầm các chuỗi kỹ thuật / placeholder upstream:**
   - Giữ nguyên `Placeholder.` / `PLACEHOLDER` ở các key upstream chưa viết (`Pan`: 43 keys, `Nadia`: 21 keys, `Spanner`: ~14 keys, `SASS_GardenFete`: 12 keys trống).
   - Giữ nguyên tên riêng NPC (`Rose`, `Wildflour`, `Moon`, `Pan`, `Orchid`, `Muffin`, `Henry`, `Mia`, `Sterling`, `Jonghyuk`, `Spanner`, `Raymond`), giờ câu cá (`6:00 - 14:00`), `???`, dấu cảm thán thuần `...`, `...!$7`, `*Kwik!*`.
4. **Chuẩn JSON & Unicode:** Strict JSON UTF-8 không BOM, chữ tiếng Việt dựng sẵn **NFC**, dấu thanh kiểu mới (*hòa, hóa, thủy, quý, tùy, khỏe*), không dùng em-dash `—` hay en-dash `–` trong lời thoại, chuẩn phương ngữ miền Bắc theo [03-quy-tac-dich-va-chong-ai-slop.md](03-quy-tac-dich-va-chong-ai-slop.md).

### 6.2. Lệnh kiểm định bắt buộc sau mỗi lô & khi đóng Chặng 1
```bash
python3 tools/i18n.py verify
python3 tools/i18n.py lint-vi --mod skellady.SBVCP --strict
python3 tools/i18n.py lint-vi --mod Himetarts.ARV.CP --strict
python3 tools/i18n.py lint-vi --mod Arknir.Jonghyuk --strict
python3 tools/i18n.py lint-vi --mod Wildflour.SASS --strict
python3 tools/i18n.py lint-vi --mod Squeaks.MGC.CP --strict
python3 tools/i18n.py lint-vi --mod skellady.SBVCC --strict
python3 tools/i18n.py lint-vi --mod SunberryTeam.SBVSMAPI --strict
python3 tools/i18n.py lint-vi
```

### 6.3. Tiêu chí nghiệm thu (Exit Criteria) — ✅ HOÀN TẤT CHẶNG 1 (2026-12-14)
- [x] `python3 tools/i18n.py verify` đạt **0 lỗi** (JSON strict, NFC, trùng khóa, token parity trên 76.173 keys / 96 mods + 2 tệp lõi).
- [x] **7/7 mod mới Chặng 1** (`skellady.SBVCP`, `skellady.SBVCC`, `SunberryTeam.SBVSMAPI`, `Himetarts.ARV.CP`, `Arknir.Jonghyuk`, `Wildflour.SASS`, `Squeaks.MGC.CP`) đạt **0 lỗi `lint-vi --strict`** (toàn bộ 81 lỗi `TERM` cũ đã về **0**; toàn repo hiện chỉ còn 11 lỗi `dot_dollar` mới phát hiện ở `RSVCP`/`RomRas` đã đưa vào Chặng 2 Mục 1.5 Plan 08).
- [x] `pronoun_clash` giảm từ **10 về 0** toàn repo (`Jonghyuk`: 8 → 0, `SBVCP`: 2 → 0).
- [x] `untranslated` trong 7 mod Chặng 1 chỉ còn đúng danh sách ngoại lệ hợp lệ (placeholder upstream, tên riêng, giờ/ký hiệu, âm thanh).
- [x] Đã xóa sạch **100% nháp dịch máy OPUS-MT/VinAI** (`SBV.AlpacaWool.Name`, `Ophelia`, `RaccoonDialogue`, `ARV.RoomSterlingDiary`, `ARV.AboutMia.0`, `*.DuringMovie`, `Animations.*`, toàn bộ 1.052 keys `events.json`...) và dịch tay sạch từ nguồn EN; đã ghi quy định **CẤM TUYỆT ĐỐI dùng model dịch máy local**.
- [x] Tất cả **31 NPC mới** đã được ghi nhận vào `i18n/character-graph.json`.
