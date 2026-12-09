# Công cụ Tự động hóa, Validate & Quy trình QA Trên Android

Với quy mô **65,642 keys** rải khắp **148 file JSON** + **180 file XNB Vanilla**, không thể kiểm tra chất lượng bằng mắt thường một cách thủ công. Tài liệu này thiết kế bộ mở rộng cho [tools/i18n.py](../../tools/i18n.py) và quy trình hậu kiểm 3 lớp để đảm bảo mọi dòng chữ đưa vào game đều **đúng kỹ thuật, đúng giọng miền Bắc, đúng xưng hô nhân vật và sạch AI slop**.

---

## 1. Mở rộng `tools/i18n.py` với 4 Lệnh Mới cho Phase 2

Các lệnh hiện có từ Phase 1 (`ingest`, `externalize`, `verify`, `stats`) giữ nguyên. Phase 2 bổ sung thêm 4 lệnh chuyên dụng:

### 1.1. `tools/i18n.py import-pack --mod <UniqueID> --src <path> [--dry-run]`
- **Chức năng:** Nạp dữ liệu tiếng Việt từ các gói cộng đồng (Nexus `.zip`/thư mục giải nén hoặc git commit `3b203cff`) vào đúng cấu trúc phân tách file của `i18n/vi/mods/<UniqueID>`.
- **Tự động xử lý lỗi thực tế của nguồn Nexus:**
  - Tự động phát hiện & sửa lỗi quên escape dấu ngoặc kép `"` bên trong chuỗi (5 file bị lỗi ở RSV, SVE, EastScarp Core, SnS Handbook, EliDylan).
  - Map chính xác theo bộ key của `i18n/en/mods/<UniqueID>` (bỏ qua key rác/key phiên bản cũ không còn tồn tại trong `en`, giữ nguyên thứ tự file chia tách như `dialogue.json`, `events.json`, `config-ui.json`...).
  - Bỏ qua các file không liên quan (ví dụ: chặn file SVE cũ nằm trong zip `RrasmodiaVie`).
  - Xuất báo cáo sau import: số key khớp (`matched`), số key mới bị thiếu cần dịch (`missing`), số key bị giữ nguyên tiếng Anh (`unchanged`).

### 1.2. `tools/i18n.py normalize-north [--mod <UniqueID>] [--apply | --dry-run]`
- **Chức năng:** Quét và chuẩn hóa tự động phương ngữ Nam → Bắc theo bảng tại [03-quy-tac-dich-va-chong-ai-slop.md](03-quy-tac-dich-va-chong-ai-slop.md).
- **Thiết kế 2 mức an toàn (tránh sửa nhầm ngữ cảnh):**
  - **Mức 1 — Tự động áp dụng an toàn (Safe Auto-Fix):** Những từ 100% mang nghĩa phương ngữ không có từ đồng âm gây nhầm lẫn:
    - `nha` (cuối câu/trước dấu câu) → `nhé`
    - `nghen`, `hen`, `hén` → `nhé` / `nhỉ`
    - `hổng`, `hông` → `không`
    - `vậy hả?`, `dzậy hả?` → `thế à?`
    - `chút xíu`, `tí xíu` → `một chút`, `một tí`
    - `giùm`, `dùm` → `hộ`
    - `mắc cỡ` → `ngại` / `xấu hổ`; `mắc cười` → `buồn cười`
    - `tui` → gợi ý theo hồ sơ nhân vật (`tôi`/`tớ`/`em`)
    - `tụi nhỏ` → `mấy đứa nhỏ`; `quá trời` → `quá` / `lắm`
    - `trái bắp` → `bắp ngô`; `trái thơm` → `quả dứa`; `muỗng` → `thìa`
  - **Mức 2 — Xuất danh sách chờ duyệt (Review Queue):** Những từ dễ có từ đồng âm (`thiệt` vs `thiệt hại`; `vô` vs `vô cùng`; `chén` cơm vs `chén` trà; `ổng/bả/ảnh/cổ` vs `hình ảnh/cổ xưa`; `mắc` đắt vs `mắc kẹt`; `hả?` thốt lên bất ngờ). Script xuất ra file diff gọn để kiểm duyệt trước khi áp dụng.

### 1.3. `tools/i18n.py lint-vi [--mod <UniqueID>] [--strict]`
Bộ máy kiểm định chất lượng văn phong & xưng hô tự động, đọc 2 file chuẩn **`i18n/glossary.json`** và **`i18n/character-graph.json`**:

| Nhóm kiểm tra | Quy tắc cụ thể | Mức độ |
|---|---|---|
| **1. Kỹ thuật & Token** | Sai lệch `{{...}}`, `#$b#`, `#$e#`, `@`, `%fork`, `{0}`, `{1}` giữa `en` và `vi`; lỗi dùng `^` trong `Data/mail` | **ERROR** (Chặn build) |
| **2. Cấm dấu gạch chéo xưng hô** | Xuất hiện `"Anh/Chị"`, `"anh/chị"`, `"cậu/bạn"`, `"chú/cô"` viết thô trong hội thoại | **ERROR** |
| **3. Validate Mạng lưới Nhân vật** | - Trẻ em (`ageGroup: child`: Eloise, Morgan, Keahi, Yuuma, Louie, Trinnie, Ethan, Jas, Vincent, Leo) tự xưng `"tôi"` hoặc `"ta"`<br>- `Wizard/Rasmodia` xuất hiện `"ông ấy"`, `"lão pháp sư"`, `"chàng"`<br>- Tự mâu thuẫn xưng hô trong cùng 1 câu (*"Anh/chị ... bác nông dân"*) | **ERROR** |
| **4. Validate Master Glossary** | Xuất hiện các bản dịch sai bị cấm (*`Đứa Trẻ Mực`*, *`chất nguyên sinh`*, *`{{FarmName}} Trang trại`*, *`60 giây một lần`*, *`slimes`* tiếng Anh lọt giữa câu) | **ERROR** |
| **5. Phương ngữ miền Nam** | Còn sót các từ trong danh sách đen miền Nam (`nha`, `hông`, `hổng`, `thiệt`, `tui`, `giùm`, `bự`, `lẹ`, `ráng`, `muỗng`...) | **WARNING / ERROR** (với `--strict`) |
| **6. AI-Slop Detector** | Phát hiện 10 dấu vân tay AI (*`một cách + tính từ`*, *`thật là một`*, *`điều đó thật`*, *`người bạn của tôi`*, *`tôi đánh giá cao`*, *`cảm ơn vì đã`*, *`tôi hy vọng rằng`*, *`điều này khiến tôi`*, *`không thể phủ nhận`*, câu hỏi lặp đại từ) | **WARNING** (Gom thành danh sách để biên tập viên viết lại từng đợt) |
| **7. Sót tiếng Anh & Độ dài Mobile** | Value giống hệt `en` khi độ dài > 6 ký tự (trừ tên riêng/mã); câu thoại đơn > 260 ký tự không có ngắt trang `#$b#`; sai chính tả phổ biến (*`Món quá`*, *`Gê nhỉ`*) | **WARNING** |

### 1.4. `tools/i18n.py progress`
Hiển thị bảng tiến độ trực quan theo từng nhóm (Core / Nhóm A / Nhóm B / Nhóm C1 / Nhóm C2):
- `% đã dịch` (khác `en`), `% đã qua normalize-north`, `% sạch lint-vi (0 errors, 0 AI-slop)`.

---

## 2. Quy trình Biên tập & Dịch mới (Chống AI Slop trong Thực tế)

Khi xử lý **Nhóm B (viết lại các đoạn tệ)** và **Nhóm C (tự dịch từ đầu)**, không bao giờ dịch ồ ạt 1,000 câu một lúc. Áp dụng quy trình **Batch theo từng Nhân vật**:

1. **Bước 1 — Khóa ngữ cảnh (Context Lock):**
   - Tách toàn bộ thoại của **1 nhân vật duy nhất** (ví dụ: chỉ `Caroline`, hoặc chỉ `Eloise`, hoặc chỉ `Sen`).
   - Nạp đúng hồ sơ của nhân vật đó từ `i18n/character-graph.json` + bảng thuật ngữ từ `i18n/glossary.json`.
2. **Bước 2 — Dịch / Biên tập theo lô nhỏ (50–100 keys/lượt):**
   - Giữ đúng giọng văn miền Bắc và nhịp nói của nhân vật xuyên suốt từ 0 tim → 10 tim → cưới.
   - Đọc to thử trong đầu những câu quan trọng (Heart Events, Marriage Dialogue) xem có giống người Việt ngoài đời nói chuyện không.
3. **Bước 3 — Quét tự động `lint-vi --mod <UniqueID>` ngay sau mỗi lô:**
   - Mọi dấu vết AI slop, lệch xưng hô, thiếu token hay sót từ Nam sẽ bị chỉ đích danh theo số dòng → sửa dứt điểm ngay lập tức trước khi chuyển sang nhân vật kế tiếp.
4. **Bước 4 — Review mẫu với người dùng ở các mốc lớn:**
   - Sau mỗi cụm lớn (ví dụ xong East Scarp, xong Rasmodia, xong Caroline), trích 15–20 câu đại diện (EN ↔ VI) để người dùng đọc nhanh duyệt "cái hồn" tiếng Việt trước khi đóng gói.

---

## 3. Kiểm thử Thực tế trên Thiết bị Android (Phase 2F)

Nhờ cơ chế `i18n.zip` độc lập đã xây ở Phase 1, vòng lặp sửa chữ & test trên điện thoại rất nhanh:
- **Sửa bản dịch mod:** Chỉ cần chạy `make push-i18n` (đẩy mỗi `i18n.zip` ~2.6 MB lên máy — mất vài giây, không cần build lại APK 474 MB).
- **Sửa Launcher / Vanilla XNB / Font:** Build lại APK (`make apk`) và cài kiểm thử.

### Bộ 10 Kịch bản Smoke-Test Bắt buộc trên Android
1. **Đổi ngôn ngữ hai chiều Anh ↔ Việt:** Mở menu ngôn ngữ trong game, chọn Tiếng Việt rồi chuyển lại English. Khởi động lại game để xác nhận lựa chọn được lưu. Kiểm tra lựa chọn ngôn ngữ của Launcher riêng.
2. **Kiểm tra Font & Dấu thanh tiếng Việt:** Kiểm tra các chữ dấu kép (`Ắ, Ặ, Ễ, Ộ, Ự, Ỷ, Đ`) ở 5 vị trí: Màn hình tiêu đề, Hộp thoại NPC, Tooltip vật phẩm trong túi đồ, Menu GMCM, và Bảng thông tin `LookupAnything` / `UIInfoSuite2`.
3. **Kiểm tra Chia giới tính động (`^` và `${anh^chị}$`):** Tạo 2 file save (1 Farmer **Nam**, 1 Farmer **Nữ**), nói chuyện với Abigail (Vanilla `^`), Daia/Corine (RSV `${anh^chị}$`), Eloise (East Scarp) → xác nhận không bao giờ hiện ký tự `^` thô, không hiện `"Anh/Chị"`, và đúng giới tính.
4. **Kiểm tra Rasmodia (Nữ):** Vào Tháp Pháp sư nói chuyện với Rasmodia & đọc thư/hội thoại Morgan → xác nhận 100% xưng hô nữ cho Rasmodia và `cháu/em` cho Morgan, không còn chữ `"ông ấy"` hay `"chất nguyên sinh"`.
5. **Kiểm tra 4 vùng mở rộng lớn:** Đi qua Pelican Town → Vườn nho Blue Moon (SVE) → Làng Ridgeside (RSV) → East Scarp & Hội quán Sword & Sorcery → kiểm tra biển báo, tên bản đồ (`WorldNavigator`, `NPCMapLocations`), tên trạm xe goòng (`Minecarts`) đồng nhất 100% theo Glossary.
6. **Kiểm tra Nhiệm vụ, Thư & Bảng tin:** Mở hòm thư (đảm bảo ký tự `^` xuống dòng trong Mail vẫn đúng, không bị biến thành gender-switch), mở Nhật ký nhiệm vụ & Bảng tin Pierre.
7. **Kiểm tra Ngoại lệ `PredictReactionToGift`:** Cầm quà đứng gần NPC xem bảng dự đoán phản ứng hiện tiếng Việt chuẩn.
8. **Kiểm tra Launcher & QuickSave:** Mở các trang Cài đặt, Quản lý Mod, Trình sửa JSON, Nhật ký Log, Quản lý Save trong Launcher và nút Lưu nhanh trong game.
9. **Kiểm tra Độ dài trên màn hình ngang mobile:** Không tràn nút ở GMCM/Launcher, không cắt chữ ở thanh tiêu đề hộp thoại.
10. **Soi Log `SMAPI-latest.txt`:** Xác nhận **0 lỗi đỏ** từ `ContentPatcher`, `SCore` (i18n loader), `ILoveFish.VietnameseTranslation`, và **0 chuỗi `{{i18n:...}}` chưa được phân giải**.
