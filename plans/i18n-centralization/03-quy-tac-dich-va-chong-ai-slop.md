# Bộ Quy tắc Dịch Anh → Việt (Chuẩn Miền Bắc — Tự nhiên — Chống AI Slop)

Tài liệu này là **luật bắt buộc** cho cả 3 công việc: (1) Biên tập các bản dịch có sẵn (Nhóm A & B), (2) Dịch mới từ đầu (Nhóm C), và (3) Viết bộ kiểm định tự động `tools/i18n.py lint-vi`.

> **Tôn chỉ cốt lõi:** Người chơi Stardew Valley phải có cảm giác đang trò chuyện với **người làng thật ở vùng nông thôn yên bình**, không phải đang đọc báo cáo hành chính, phụ đề dịch máy hay văn mẫu AI.

> **LUẬT CẤM TUYỆT ĐỐI — KHÔNG DÙNG MODEL DỊCH MÁY LOCAL:** Từ ngày 14/12/2026, **CẤM TUYỆT ĐỐI tải hoặc chạy bất kỳ model dịch máy local nào (OPUS-MT, VinAI Translate, MarianMT, NLLB, Argos, Google Translate hàng loạt...)** để dịch hay tạo bản nháp vào `i18n/vi/`. Nháp dịch máy gây ảo giác từ ngữ, sai ngữ cảnh, phá token game và hoàn toàn vô nghĩa. Khóa nào chưa dịch tay thì **để trống/xóa khỏi `i18n/vi/`** để SMAPI tự fallback sang tiếng Anh gốc, và **bắt buộc dịch tay 100%** theo ngữ cảnh và hồ sơ nhân vật.

---

## 1. Bảy Nguyên tắc Vàng của Văn nói Tự nhiên (Giọng Miền Bắc)

1. **Dịch Ý & Cảm xúc — KHÔNG dịch cấu trúc câu tiếng Anh (No Calque):**
   - Đọc xong câu tiếng Anh, hãy tự hỏi: *"Nếu một người Việt có tính cách này đứng trước mặt mình trong hoàn cảnh này, họ sẽ buột miệng nói câu gì?"* — rồi viết câu đó ra.
   - Đảo lại trật tự câu cho thuận tai tiếng Việt thay vì giữ nguyên vị trí mệnh đề phụ/trạng từ của tiếng Anh.
2. **Mạnh dạn Lược Chủ ngữ & Đại từ thừa:**
   - Tiếng Anh bắt buộc câu nào cũng có `I` / `you`. Tiếng Việt tự nhiên thì ngược lại: câu nào rõ ngôi rồi thì **bỏ bớt `tôi` / `cậu` / `anh` / `em`**.
   - ❌ *"Tôi nghĩ rằng cậu nên nghỉ ngơi một chút. Tôi thấy cậu trông rất mệt mỏi."*
   - ✅ *"Nghỉ tay chút đi, trông cậu mệt phờ ra rồi đấy."*
3. **Dùng Tiểu từ tình thái miền Bắc đúng lúc, đúng chỗ:**
   - Lời nói sống động nhờ các tiểu từ cuối câu & từ đệm: **à, ư, nhé, nhỉ, đấy, thế, cơ, chứ, đâu, thôi, nhá, ờ, ừ, chà, ôi giời, kể ra thì, cơ mà, thảo nào, hèn gì**.
   - Không rải tiểu từ vô tội vạ vào mô tả vật phẩm, UI hay văn bản trang trọng (thư chính thức, sách thư viện, thông báo hệ thống).
4. **Phá câu dài thành nhịp ngắn:**
   - Hộp thoại Stardew Valley trên màn hình điện thoại nhỏ hẹp. Tách câu dài lê thê kiểu *"mặc dù... nhưng... điều mà khiến tôi..."* thành 2 câu ngắn gọn, dứt khoát.
5. **Khóa chặt Giọng văn theo từng Nhân vật (Character Voice):**
   - Trước khi dịch hoặc sửa 1 câu của NPC X, **bắt buộc tra hồ sơ của X** trong [04-mang-luoi-quan-he-nhan-vat.md](04-mang-luoi-quan-he-nhan-vat.md) để giữ đúng: tuổi tác, vai vế, mức thân thiết, cách xưng hô và khẩu khí đặc trưng.
6. **Không để lọt tiếng Anh vô lý (trừ tên riêng đã khóa trong Glossary):**
   - Không viết câu nửa Anh nửa Việt kiểu *"liên quan đến slimes"* (phải là *"họ hàng với lũ slime / chất nhờn"* theo Glossary) hay *"{{FarmName}} Trang trại"* (phải là *"Trang trại {{FarmName}}"*).
7. **Nhất quán Chính tả & Dấu câu tiếng Việt hiện đại:**
   - Đặt dấu thanh kiểu mới chuẩn: *hòa, hóa, thủy, quý, tùy, khỏe* (thống nhất 1 kiểu toàn repo, không lúc *tùy* lúc *tuỳ*).
   - Dấu chấm lửng là `...` (không khoảng trắng trước dấu chấm phẩy/chấm hỏi/chấm than: `"Sao thế?"` thay vì `"Sao thế ?"`).

---

## 2. Chuẩn Phương ngữ Miền Bắc — Bảng Chuyển đổi Bắt buộc (Nam → Bắc)

Dữ liệu audit cho thấy `Ridgeside Village` có ~851 từ Nam, `SVE` có ~252 từ Nam, `Eli & Dylan` có ~68 từ Nam. Toàn bộ bảng dưới đây phải được chuẩn hóa sang **tiếng Việt phổ thông thiên Bắc**:

| Nhóm | Từ miền Nam / Cần loại bỏ | Chuyển chuẩn Miền Bắc (tùy ngữ cảnh) | Ghi chú ngữ cảnh |
|---|---|---|---|
| **Tiểu từ cuối câu** | `nha`, `nghen`, `hen`, `hén` | `nhé`, `nhá`, `đấy`, `nhỉ` | *"Nhớ giữ sức khỏe nha"* → *"Nhớ giữ gìn sức khỏe nhé"* |
| | `vậy hả?`, `dzậy hả?`, `hả?` | `thế à?`, `vậy à?`, `sao?`, `hở?` | Tránh lạm dụng `hả?` quá nhiều (giữ rất ít khi nhân vật thốt lên bất ngờ) |
| | `đó` (cuối câu đệm nhiều) | `đấy` / giữ `đó` khi chỉ định | *"Tuyệt lắm đó"* → *"Tuyệt lắm đấy"* |
| | `ghê`, `ghê á`, `quá trời` | `lắm`, `quá`, `khiếp`, `thật đấy`, `đến thế` | *"Ngoan ghê"* → *"Ngoan thật đấy / Ngoan quá"* |
| **Phủ định & Phó từ** | `hổng`, `hông`, `hỏng` *(nghĩa "không")* | `không`, `chả`, `chẳng` | Giữ `hỏng` khi là động từ *"bị hỏng"*! |
| | `thiệt`, `thiệt tình`, `thiệt hả` | `thật`, `thật tình`, `thật à` | Không đổi cụm Hán Việt *"thiệt hại", "thiệt thòi"* |
| | `lẹ`, `lẹ lên` | `nhanh`, `mau`, `nhanh lên` | |
| | `ráng`, `ráng lên` | `cố`, `cố gắng`, `cố lên` | |
| | `xíu`, `chút xíu`, `tí xíu` | `chút`, `một chút`, `một tí` | |
| | `bự`, `chà bá` | `to`, `to đùng`, `khổng lồ` | |
| **Đại từ** | `tui` | `tôi`, `tớ`, `em`, `cháu` *(theo hồ sơ NPC)* | |
| | `ổng`, `bả`, `ảnh`, `cổ` | `ông ấy`, `bà ấy`, `anh ấy`, `cô ấy` | **Lưu ý:** Không nhầm `ảnh` (bức ảnh, ảnh hưởng) hay `cổ` (cổ xưa, cái cổ)! |
| | `tụi nhỏ`, `tụi nó`, `tụi mình` | `mấy đứa nhỏ / bọn trẻ`, `bọn họ / chúng nó`, `bọn mình / chúng ta` | |
| | `ba`, `má`, `tía` | `bố`, `mẹ` | Ngoại lệ: nếu bản gốc cố tình dùng biệt danh đặc trưng vùng miền kiểu *"Pa/Ma"* → xem xét từng NPC |
| **Động từ & Tính từ** | `vô` *(đi vô, vô đây, vô nhà)* | `vào` *(đi vào, vào đây, vào nhà)* | **Lưu ý:** Không nhầm `vô cùng`, `vô ích`, `vô tình`, `vô số`! |
| | `giùm`, `dùm` | `hộ`, `giúp` | *"Lấy giùm tôi"* → *"Lấy hộ tôi / Lấy giúp tôi"* |
| | `mắc cỡ`, `mắc cười` | `ngại / xấu hổ`, `buồn cười` | |
| | `mắc` *(nghĩa "đắt")* | `đắt` | Giữ `mắc` trong *"mắc kẹt", "mắc bệnh", "mắc lỗi"* |
| | `kiếm` *(nghĩa "tìm")* | `tìm` | Giữ `kiếm` trong *"kiếm tiền", "thanh kiếm"* |
| **Đồ vật & Nông sản** | `chén` *(ăn cơm)* | `bát` | Giữ `chén` cho *"chén trà", "chén rượu"*! |
| | `muỗng` | `thìa` | |
| | `trái bắp` | `bắp ngô / ngô` | |
| | `trái thơm / khóm` | `quả dứa / dứa` | Khớp Vanilla |
| | `đậu phộng` | `lạc / đậu phộng` | Ưu tiên `lạc` trong hội thoại đời thường |
| | `bông` *(nghĩa "hoa")* | `hoa` | Giữ `bông` cho *"bông gòn / bông tuyết"* |

---

## 3. Mười "Dấu vân tay AI Slop" bị CẤM tuyệt đối

Đây là những cấu trúc khiến người chơi đọc 1 giây là nhận ra ngay văn dịch máy / AI. Mọi bản dịch (cũ lẫn mới) phải khử sạch 10 nhóm này:

| # | Dấu vân tay AI Slop (❌ CẤM) | Bản gốc EN thường gặp | Cách viết tự nhiên như người thật (✅ CHUẨN) |
|---|---|---|---|
| **1** | **"một cách + [tính từ]"** (`một cách lặng lẽ`, `một cách cẩn thận`, `một cách kỳ lạ`) | `quietly`, `carefully`, `strangely` | Dùng thẳng phó từ/động từ: *"lặng lẽ..."*, *"thật cẩn thận"*, *"kỳ lạ thay / lạ lắm"* |
| **2** | **"Thật là một [danh từ] [tính từ]!"** (`Thật là một ngày đẹp trời!`, `Thật là một ý tưởng tuyệt vời!`) | `What a lovely day!`, `That's a great idea!` | *"Hôm nay trời đẹp thật đấy!"*, *"Ý hay đấy!"*, *"Chuẩn luôn!"* |
| **3** | **"Điều đó thật..." / "Điều này khiến tôi..."** | `That's really...`, `This makes me feel...` | *"Nghe thế thấy..."*, *"Thế thì tuyệt quá"*, *"Chuyện đó làm tớ thấy..."* |
| **4** | **"Cảm ơn (bạn) vì đã..." / "Tôi rất đánh giá cao..."** | `Thank you for...`, `I really appreciate...` | *"Cảm ơn cậu nhé..."*, *"May có cậu..."*, *"Quý hóa quá / Tớ cảm kích lắm"* |
| **5** | **"người bạn của tôi" / "bạn thân mến của tôi"** | `my friend`, `my dear friend` | *"bạn hiền"*, *"cậu ơi"*, *"anh bạn"*, hoặc gọi thẳng tên `@` |
| **6** | **Lặp đại từ / Dịch sát mệnh đề câu hỏi** (`"Là để nói với tôi tôi tuyệt vời như thế nào?"`) | `Is it to tell me how awesome I am?` | *"Định khen tôi giỏi giang đến cỡ nào đây?"* |
| **7** | **Lạm dụng `"tôi hy vọng rằng"`, `"hãy nhớ rằng"`, `"không thể phủ nhận"`, `"trong thế giới của"`** | `I hope that...`, `Remember that...`, `Undeniably...` | Bỏ chữ `"rằng"`: *"Mong là..."*, *"Nhớ đấy nhé..."*, *"Công nhận là..."* |
| **8** | **Dùng `"Anh/Chị"` viết có dấu gạch chéo trong lời thoại** | `you` (khi không rõ giới tính Farmer) | **CẤM 100%!** Bắt buộc dùng cú pháp chia giới tính động `^` hoặc `${anh^chị}$`, hoặc đại từ trung tính tự nhiên (`cậu`, `cháu`, `bạn`) |
| **9** | **Cả làng từ trẻ 6 tuổi đến cụ 80 tuổi đều xưng `"tôi – bạn"`** | `I / you` | Bắt buộc phân tầng vai vế theo `04-mang-luoi-quan-he-nhan-vat.md` (trẻ con: `cháu/em`; người già: `ông/bà/bác/ta – cháu`; ngang vai: `tớ/mình – cậu`) |
| **10** | **Dịch tên riêng/quái vật theo nghĩa đen từng chữ** (`Squid Kid` → `Đứa Trẻ Mực`, `Ectoplasm` → `chất nguyên sinh`, `{{FarmName}} Farm` → `{{FarmName}} Trang trại`) | Compound nouns | Tra **Master Glossary** từ Vanilla 1.6 và đảo đúng trật tự danh từ tiếng Việt (`Trang trại {{FarmName}}`) |

---

## 4. Quy chuẩn Xưng hô & Xử lý Giới tính Người chơi (Farmer Nam / Nữ)

Stardew Valley hỗ trợ chia thoại theo giới tính người chơi. Phải dùng đúng cơ chế của từng loại chuỗi để **dù người chơi chọn Farmer Nam hay Nữ, câu thoại vẫn trơn tru 100%**:

### 4.1. Cú pháp chia giới tính được phép dùng
1. **Dấu mũ `^` (Cú pháp gốc của Stardew Valley Dialogue / Mail / Event):**
   - Quy ước: `Phiên bản cho Farmer Nam^Phiên bản cho Farmer Nữ`
   - Ví dụ chuẩn từ Vanilla: `"Anh nhớ sinh nhật của em ư... Cảm ơn @!^Chị nhớ sinh nhật của em ư... Cảm ơn @!"`
   - **Lưu ý quan trọng:** Chỉ dùng `^` trong các asset Stardew hỗ trợ gender-switch (`Dialogue`, `MarriageDialogue`, `EngagementDialogue`, `GiftTastes`, và những `Event` dialogue cụ thể). **KHÔNG dùng `^` trong `Mail`** (trong `Data/mail`, `^` là ký tự **xuống dòng**!) và **KHÔNG dùng `^` trong tên vật phẩm/mô tả/UI**.
2. **Cú pháp `${nam^nữ}$` (Trong các chuỗi Event/Dialogue hỗ trợ inline gender-switch của Stardew 1.6 / RSV):**
   - Ví dụ chuẩn từ RSV: `"Ngày mai ${anh^chị}$ sẽ trưng bày nông sản đúng không @?"`
   - Rất gọn, tránh phải nhân đôi cả câu dài! **Chỉ dùng khi bản `en` hoặc engine của ngữ cảnh đó hỗ trợ** (sẽ kiểm chứng ở Phase 2B).
3. **Chiến lược Đại từ Trung tính (Khi không dùng được gender-switch — như Mail, Quest, UI, tên trạm, hoặc thoại không rõ ngữ cảnh):**
   - Ngang hàng / bạn bè: **tớ – cậu** hoặc **mình – cậu** hoặc **tôi – cậu**.
   - Bề trên nói với Player: **ông/bà/bác/chú/cô/ta – cháu**.
   - Trẻ con nói với Player: ưu tiên dùng `^` (`cháu – chú/cô` hoặc `em – anh/chị`), nếu không tách được giới tính thì gọi thẳng tên **`@`** (*"Cháu thích cái này lắm, @ ơi!"*) thay vì viết `"Anh/Chị"`.

### 4.2. Ma trận Xưng hô theo 4 Giai đoạn Quan hệ (Với Player)

| Tầng nhân vật | 0–3 tim (Mới quen) | 4–7 tim (Bạn bè) | 8–10 tim (Hẹn hò) | Kết hôn (Vợ/Chồng) |
|---|---|---|---|---|
| **Trẻ em** (Jas, Vincent, Leo, Eloise, Ethan, Keahi, Yuuma, Morgan, Apples...) | `cháu – chú^cháu – cô` *(hoặc `em – anh^em – chị` nếu thiếu niên)* | `cháu – chú^cháu – cô` / gọi thẳng `@` | *(Không hẹn hò)* | *(Không kết hôn)* |
| **Thanh niên / Bằng tuổi (Bachelors/Bachelorettes trẻ)** | `tôi – cậu` hoặc `em – anh^em – chị` *(với NPC nhút nhát/nhỏ tuổi như Sophia, Abigail, Penny)* | `tớ – cậu` hoặc `mình – cậu` / `em – anh^chị` | `anh – em^em – chị` hoặc `tớ – cậu` thân mật / `anh – em` (nam→nữ), `em – anh` (nữ→nam) | Nam NPC: `anh – em^anh – em` (hoặc `anh – mình`)<br>Nữ NPC: `em – anh^em – chị` *(chốt chi tiết từng NPC ở File 04)* |
| **Người trưởng thành (28–45 tuổi, độc thân hoặc đã có gia đình)** | `tôi – cậu` / `tôi – @` | `tôi – cậu` / `anh/chị – em` *(tùy tính cách)* | `anh – em` / `chị – em` *(theo giới tính thực tế)* | Tự nhiên, ấm áp: `anh – em`, `mình – anh/em` |
| **Trung niên lớn tuổi (45–60: Robin, Demetrius, Gus, Pam, Willy, Andy, Pika...)** | `tôi/chú/cô – cậu/cháu` | `chú/cô/bác – cháu` (hoặc `tôi – cậu` thân mật như Willy, Gus) | *(Hầu hết không hẹn hò)* | — |
| **Cao tuổi (60+: Lewis, Evelyn, George, Marlon, Linus, Maive, Richard, Lola, Freddie...)** | `ông/bà/lão/ta – cháu` | `ông/bà/bác – cháu` | — | — |
| **Pháp sư / Huyền bí (Rasmodia, Camilla, Lance, Raeriyala, Aguar...)** | `ta – ngươi` hoặc `ta – cháu` (Rasmodia/Aguar) | `ta – cậu` / `ta – @` | `ta – em` / `chị – em` / `em – anh` *(mềm dần khi mở lòng)* | Dịu dàng nhưng vẫn giữ nét riêng cổ điển |
| **Sinh vật đặc biệt (Krobus, Sen, Dwarf, Apples, Kiwi, Torts...)** | `tôi – cậu` (Krobus/Sen hiền), `ta – ngươi` (Dwarf/Torts cổ) | Thân thiết, ngây thơ hoặc trang trọng tùy loài | — | Bạn cùng phòng: `tôi – cậu` ấm áp |

---

## 5. Khung Giọng văn (Style Guide) cho 7 Nhóm Nội dung

1. **Hội thoại đời thường:** Ngắn, tự nhiên, có nhịp thở (`...`, `!`, `—`), ưu tiên từ thuần Việt (*làm đồng, ra đồng, ghé qua, tạt vào, dọn dẹp, nắng gắt, lạnh buốt*).
2. **Sự kiện trái tim (Heart Events):** Giàu cảm xúc, giữ đúng tiết tấu kịch tính hoặc lắng đọng; không dịch các câu cảm thán (`Oh no!`, `Wait—`, `Heh...`) thành cụm dài dòng (*"Ôi không thể nào!"* → *"Ôi trời!" / "Chết rồi!" / "Khoan đã—"*).
3. **Thư từ (`Mail`):** Có đầu thư – cuối thư gọn gàng, lịch sự hơn văn nói một bậc nhưng vẫn đúng tính cách người gửi (thư Thị trưởng Lewis trang trọng; thư mẹ/bố ấm áp; thư Joja lạnh lùng kiểu công ty; thư Rasmodia huyền bí).
4. **Hành động trong dấu `%` (`%Dylan is checking his phone.`):** Văn trần thuật ngắn gọn, hiện tại tiếp diễn, **không dùng ngôi xưng `bạn` sượng**:
   - ❌ *"%Dylan đang kiểm tra điện thoại. Anh ấy mỉm cười nhẹ và vẫy tay chào bạn, nhưng không dừng lại để trò chuyện."*
   - ✅ *"%Dylan đang mải xem điện thoại. Anh chỉ mỉm cười vẫy tay chào rồi đi thẳng."*
5. **Tên Vật phẩm & Mô tả ngắn (`Objects`, `Crops`, `Fish`, `Recipes`):**
   - Tên: Viết hoa chữ cái đầu (hoặc Title Case nhất quán theo chuẩn Vanilla 1.6), ngắn gọn dễ tìm kiếm.
   - Mô tả: Tối đa 1–2 câu súc tích, không rườm rà.
6. **Giao diện UI / Menu / GMCM Config / Launcher / SMAPI:**
   - Ngắn, rõ nghĩa, dứt khoát (dạng mệnh lệnh/nhãn: *"Bật tự động hóa"*, *"Phím tắt"*, *"Lưu thay đổi"*, *"Đang giải nén gói ngôn ngữ..."*).
   - **Tuyệt đối kiểm tra tính chính xác kỹ thuật** (không dịch nhầm đơn vị như lỗi cũ của `Automate`: `"60 for once per second"` = *"60 tích tắc = 1 lần mỗi giây"*, KHÔNG phải *"60 giây một lần"*!).
7. **Cốt truyện Fantasy / Giả tưởng (`Sword & Sorcery`, `SVE Crimson Badlands`, `RSV Spirit Realm`):**
   - Dùng vốn từ Hán–Việt vừa phải, có sắc thái sử thi (*ma pháp, cổ ngữ, kết giới, tinh linh, hộ vệ, mật lệnh, cổ vật*) nhưng **không biến thành kiếm hiệp Trung Quốc** (tránh *tiểu tử, bổn tọa, tại hạ, chưởng môn*).

---

## 6. Master Glossary (Thuật ngữ & Tên riêng Khóa cứng theo Vanilla 1.6)

> File máy đọc `i18n/glossary.json` sẽ được sinh tự động ở Phase 2B từ toàn bộ `Strings/Objects.xnb`, `Strings/Locations.xnb`, `Data/Monsters.xnb` của gói Vanilla 1.6 (`ILoveFish`). Dưới đây là nhóm thuật ngữ xương sống khóa cứng ngay từ đầu để tránh conflict liên-mod:

| Tiếng Anh | Chuẩn Tiếng Việt (Khóa cứng) | Cấm dịch lệch thành |
|---|---|---|
| Stardew Valley | Thung lũng Stardew | Thung lũng Sao Sương |
| Pelican Town | Thị trấn Pelican | Làng Bồ Nông / Thị trấn Bồ Nông *(đồng bộ với SVE/Vanilla)* |
| Ginger Island | Đảo Gừng | Đảo Ginger |
| Calico Desert | Sa mạc Calico | Hoang mạc Calico |
| Zuzu City | Thành phố Zuzu | Đô thị Zuzu |
| Ferngill Republic | Cộng hòa Ferngill | Nước Ferngill |
| Gotoro Empire | Đế chế Gotoro | Vương quốc Gotoro |
| Cindersap Forest | Rừng Cindersap | Rừng Tro Tàn *(kiểm khớp Vanilla XNB trước khi chốt)* |
| Community Center | Nhà văn hóa *(khớp Vanilla XNB)* | Các tên thêm chữ “cộng đồng” |
| Adventurer's Guild | Hội Thám Hiểm *(khớp Vanilla XNB)* | Hiệp hội Mạo hiểm giả |
| JojaMart / Joja Corp | Siêu thị Joja / Tập đoàn Joja | Công ty Joja |
| Junimo | Junimo *(giữ nguyên)* | Tinh linh táo |
| Slime | Slime *(hoặc chuẩn Vanilla XNB — đồng bộ 1 kiểu duy nhất!)* | Lúc `slimes`, lúc `chất nhờn` |
| Squid Kid | *(Khớp chính xác `Data/Monsters.xnb` của Vanilla)* | ❌ `Đứa Trẻ Mực` |
| Ectoplasm | Ngoại chất / Linh chất *(khớp Vanilla `Objects.xnb`)* | ❌ `chất nguyên sinh` |
| Prismatic Shard | Mảnh Lăng Kính *(khớp Vanilla)* | Mảnh Đa Sắc |
| Stardrop | Quả Stardrop *(khớp Vanilla)* | Giọt Sao |
| Iridium | Iridium *(giữ nguyên)* | I-ri-đi-um |
| Ridgeside Village | Làng Ridgeside | Thôn Ridgeside |
| East Scarp | East Scarp *(giữ nguyên tên vùng)* | Vách Đông |
| `{{FarmName}} Farm` | `Trang trại {{FarmName}}` | ❌ `{{FarmName}} Trang trại` |
| Fairy Dust | Bụi Tiên | Bụi phép |
| Spirit's Eve | Đêm Linh Hồn *(khớp Vanilla)* | Lễ Halloween |
| Dance of the Moonlight Jellies | Vũ điệu Sứa Ánh Trăng *(khớp Vanilla)* | Khiêu vũ Sứa Trăng |

*(Ghi chú: Ở Phase 2B, script sẽ trích trực tiếp từ `strings/Data/Monsters.xnb`, `strings/Strings/Objects.xnb`, `strings/Strings/Locations.xnb`, `strings/Data/Festivals/FestivalDates.xnb` của gói `ILoveFish` để khóa 100% đúng từng chữ với game gốc Vanilla!)*

---

## 7. Quy tắc Kỹ thuật Bắt buộc (Tránh Crash & Hỏng Event)

1. **Bảo toàn tuyệt đối mọi Token & Control Code:**
   - Content Patcher tokens: `{{...}}`, `{{i18n:...}}`, `{{FarmName}}`, `{{PlayerName}}`, `{{p0}}`, `{{spacechase0.SpaceCore/...}}`. **Không bao giờ dịch tên token bên trong `{{ }}`!**
   - Stardew Dialogue codes: `#$b#` (ngắt trang), `#$e#` (ngắt đoạn thoại), `#$q ...#` / `#$r ...#` (câu hỏi phân nhánh), `#$c ...#` (ngẫu nhiên), `$h` / `$s` / `$a` / `$u` / `$l` / `$0`..`$32` (biểu cảm chân dung), `@` (tên người chơi), `%fork`, `%noturn`, `%adj`, `%noun`, `%place`, `%book`, `%pet`, `%farm`, `%kid1`, `%kid2`.
   - Format placeholders của C#: `{0}`, `{1}`, `{{value}}`, `\n`.
2. **Escape JSON nghiêm ngặt:**
   - Mọi dấu ngoặc kép bên trong chuỗi tiếng Việt phải dùng `\"` (hoặc ưu tiên dùng ngoặc đơn `'...'` / ngoặc kép cong `“...”` trong lời trích dẫn để giảm rủi ro hỏng JSON — chính lỗi này đã làm hỏng 5/7 file Nexus!).
   - File xuất ra bắt buộc là **Strict JSON UTF-8 (không BOM, không comment, không trailing comma)** để `tools/i18n.py verify` thông qua 100%.
3. **Kiểm tra Độ dài hiển thị trên Android:**
   - Nhãn nút UI/GMCM: giữ tương đương hoặc ngắn hơn tiếng Anh ~10–20% (tránh tràn nút trên màn hình ngang 16:9 / 20:9 của điện thoại).
   - Câu thoại quá dài (> 220 ký tự không có `#$b#`): tự chèn `#$b#` tại điểm ngắt tự nhiên nếu cần để không tràn khung thoại.
