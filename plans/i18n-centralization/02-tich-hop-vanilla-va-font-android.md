# Tích hợp Stardew Valley 1.6 Gốc (Vanilla), Font Tiếng Việt & Cơ chế 2 Ngôn ngữ Anh–Việt

Tài liệu này mô tả chi tiết kỹ thuật tích hợp bản Việt hóa cho game gốc **Stardew Valley 1.6.15** vào bản build Android của repo, xử lý hiển thị font tiếng Việt không vỡ dấu, và đảm bảo trải nghiệm gọn gàng chỉ xoay quanh **2 ngôn ngữ Anh (`en`) – Việt (`vi`)**.

---

## 1. Phân tích gói nguồn Vanilla: `ILoveFish.VietnameseTranslation` (v1.0.3)

Gói `Stardew Valley - Vietnamese` (Nexus #24371, nhóm tác giả **ILoveFish – Kou – Luxanna**) đã được kiểm định trực tiếp và đạt **9.5/10** về độ tự nhiên miền Bắc. Cấu trúc kỹ thuật của gói này khớp hoàn hảo với kiến trúc SMAPI Android của chúng ta:

| Thành phần trong gói | Số lượng | Cách hoạt động với Stardew Valley 1.6 |
|---|---:|---|
| `Data/AdditionalLanguages` | 1 entry | Đăng ký ngôn ngữ mới có `"LanguageCode": "vi"`, `"UseGenderedCharacterTranslations": true`, `"UseLatinFont": false`. **Không đè lên tiếng Tây Ban Nha hay ngôn ngữ gốc nào khác.** |
| `strings/**/*.xnb` | 180 file | Toàn bộ văn bản Vanilla 1.6: `Characters/Dialogue/*`, `Data/Events/*`, `Data/Festivals/*`, `Data/mail`, `Data/Quests`, `Data/SecretNotes`, `Strings/*` (Objects, Locations, UI, 1_6_Strings, Schedules...). |
| `metadata/Fonts/*` | 4 bộ font | `minhhien` (nghiêng), `minhhienxx` (thẳng), `minhhienhh` (comic), `minhhienpx` (pixel — **mặc định**, đẹp và hợp phong cách Stardew nhất). Mỗi bộ gồm `.fnt` + `.xnb` + `_0.png`/`_1.png`. |
| `metadata/LooseSprites/*` & `Minigames/*` & `Maps/*` | ~30 ảnh | Việt hóa các texture chứa chữ cứng của game gốc: nút màn hình tiêu đề (`TitleButtons.png`), bảng tin (`Billboard.png`), giấy gói Junimo (`JunimoNote.png`), đơn Joja (`JojaCDForm.png`), bản đồ biển hiệu thị trấn (`Maps/*_town`), nút chọn cờ Việt Nam (`tiengviet.png`). |
| `i18n/vi.json` | 1 file | Nhãn cấu hình GMCM của chính mod Việt hóa. |

### Cơ chế phối hợp giữa Vanilla (`vi`) và SMAPI Central Loader của ta
Khi người chơi chọn **Tiếng Việt** trong game:
1. Stardew Valley 1.6 kích hoạt custom language từ `Data/AdditionalLanguages` có `LanguageCode = "vi"`.
2. `LocalizedContentManager.CurrentLanguageString` trả về `"vi"`.
3. `SCore.cs` (đã viết xong ở Phase 1) đọc `BaseContentManager.GetLocale()` → nhận `"vi"` → tự động tải toàn bộ file trong `files/i18n/vi/mods/<UniqueID>` và `files/i18n/vi/_smapi.json`!
4. Nếu một key nào đó trong mod chưa có trong `vi`, SMAPI tự fallback sang `"default"` (đã ánh xạ từ `files/i18n/en/`) — **không bao giờ hiện key thô kiểu `{{i18n:...}}` hay bị crash**.

---

## 2. Cấu trúc tích hợp vào Monorepo (Không phá nguyên tắc SSOT)

Để vừa sạch sẽ theo nguyên tắc SSOT của repo, vừa không gây phình `i18n.zip` (vì 180 XNB + font + sprite là asset nhị phân của Content Patcher chứ không phải JSON text của mod):

1. **Đặt gói Vanilla Việt hóa làm một Content Pack chuẩn trong `mods-content/`:**
   - Thư mục đề xuất: `mods-content/[CP] Stardew Valley Vietnamese/`
   - Giữ lại các asset cần thiết (`strings/*.xnb`, `metadata/Fonts/*`, `metadata/LooseSprites/*`, `metadata/Minigames/*`, `metadata/Maps/*`, `content.json`, `manifest.json`).
   - **Tách phần `i18n/` GMCM của nó vào SSOT:** Chuyển nhãn cấu hình của `ILoveFish.VietnameseTranslation` vào `i18n/en/mods/ILoveFish.VietnameseTranslation.json` và `i18n/vi/mods/ILoveFish.VietnameseTranslation.json`, xóa thư mục `i18n/` bên trong mod để giữ đúng quy tắc 0 thư mục `i18n/` rời!
2. **Xử lý tinh gọn `content.json` của gói Vanilla cho Android:**
   - Gói gốc có tùy chọn `Graphics: true/false` (mặc định `false` để tránh đè mod đồ họa bản đồ khác như SVE/DaisyNiko). Với pack *Very Expanded*, **giữ mặc định `Graphics: false`** cho các tilesheet `Maps/*` (vì SVE/RSV/East Scarp chỉnh sửa tilesheet bản đồ), chỉ bật Việt hóa các sprite UI an toàn (`TitleButtons`, `Billboard`, `JunimoNote`, `JojaCDForm`, `Cursors`, `Intro`, `tiengviet`).
   - Mặc định `Font: "FontPx"` (pixel font sắc nét, đồng nhất với chữ game gốc), `TimeFormat: "24"`, `TimeType: "vn"`.
   - **Lợi ích khi dùng `"When": { "Language": "vi" }`:** Toàn bộ patch chữ & ảnh của gói Vanilla này **chỉ kích hoạt khi ngôn ngữ game là `vi`**. Khi người dùng chuyển sang **English (`en`)**, game quay về 100% nguyên bản tiếng Anh (không dính chữ Việt trên biển hiệu hay màn hình tiêu đề!).

---

## 3. Font Tiếng Việt trên Android: Giữ 100% 3 Font Built-in Gốc qua `FontSmasher`

Qua kiểm định thực tế, cả 4 font trong gói `ILoveFish` (`SmoothPixel3`, `Cabin`, `Pattaya`, `Samaritan`) lẫn mod cộng đồng `Vietnam - fonts (#28108)` đều **thay bằng font ngoài** chứ không giữ font mặc định của Stardew Valley.

### Phương án đã chốt & triển khai (`mods-content/[CP] StardewVanillaVietnameseFont/`):
- **Giữ nguyên 100% 3 font built-in gốc** của Stardew Valley 1.6 (`BoldFont` / `font_bold` + `font_colored`, `SpriteFont1`, `SmallFont`) — toàn bộ chữ không dấu, số, dấu câu và 32 ký tự có dấu Tây Âu sẵn có không thay đổi 1 pixel.
- **Ghép thêm đúng 102 ký tự tiếng Việt còn thiếu** (đạt **134/134** hoa + thường) trực tiếp trên lưới pixel chuẩn của ConcernedApe (`1×` dùng chung cho `SpriteFont1 @300` & `SmallFont @200`, và `8×16` nâu/bóng vàng cam cho `BoldFont` + `font_colored`) thông qua `mods-prebuilt/FontSmasher/FontSmasher.dll`.
- Trong `[CP] Stardew Valley Vietnamese`, **bỏ hoàn toàn thư mục `metadata/Fonts/` và 20 patch font ngoài**, đặt **`"UseLatinFont": true`** trong `Data/AdditionalLanguages` — giữ nguyên vẹn hiệu ứng chữ màu/rung/Junimo gốc của Stardew Valley.
- Không xung đột với `FontSmasherSamplePack` (chỉ thêm 6 chữ macron Tây Âu `Ā Ē Ī Ō Ū Ŷ`).

---

## 4. Xử lý Xung đột nội dung giữa Vanilla Việt hóa và các Mod Overhaul trong pack

Vì modpack *Very Expanded* thay đổi trực tiếp một số nhân vật Vanilla, nếu không xử lý load-order & nội dung sẽ xảy ra conflict cực kỳ khó chịu:

1. **Conflict 1 — Wizard (Nam trong Vanilla) vs Rasmodia (Nữ trong `Nom0ri.RomRas`):**
   - `ILoveFish` dịch toàn bộ thoại Vanilla của `Wizard.xnb` là **Pháp sư nam** (*"ông ấy"*, *"Pháp sư Rasmodius"*).
   - Pack của ta cài `Nom0ri.RomRas` (**Romanceable Rasmodia — Female Wizard**) đổi Wizard thành nữ.
   - **Giải pháp:** Content Patcher nạp `Nom0ri.RomRas` ghi đè các dòng thoại/tên của `Wizard` sau Vanilla. Đồng thời trong Phase 2D, khi biên tập `i18n/vi/mods/Nom0ri.RomRas/`, ta sẽ đối chiếu mọi dòng thoại của Rasmodia (và các câu nhắc đến Wizard trong SVE/Vanilla) để **100% thống nhất giới tính nữ ("Pháp sư Rasmodia / bà ấy / cô ấy / nàng / ta")**, không bị câu trước gọi *"ông ấy"*, câu sau gọi *"cô ấy"*.
2. **Conflict 2 — Caroline (`Childhood Sweetheart Caroline`) & Clint (`Clint Reforged`):**
   - Cả 2 mod này ghi đè/bổ sung thoại, sự kiện và tuyến hẹn hò cho Caroline và Clint.
   - **Giải pháp:** Phải khóa chặt hồ sơ xưng hô trong [04-mang-luoi-quan-he-nhan-vat.md](04-mang-luoi-quan-he-nhan-vat.md) sao cho phần thoại Vanilla còn sót lại (như lễ hội, mưa, tặng quà) khớp liền mạch với phần thoại mới của mod.
3. **Conflict 3 — Typo nhỏ trong Vanilla `ILoveFish`:**
   - Ví dụ đã bắt gặp trong `Abigail.xnb`: `"Món quá này rất tuyệt vời!"` (sai chính tả *"quà"* → *"quá"*).
   - **Giải pháp:** Không cần giải nén sửa tay toàn bộ 180 XNB tốn công và dễ hỏng; chỉ cần tạo một patch `EditData` nhỏ gọn trong cùng gói `[CP] Stardew Valley Vietnamese` (áp dụng khi `Language: vi`) để vá chính xác các dòng typo phát hiện được trong quá trình QA!

---

## 5. Thiết kế cơ chế "Chỉ 2 Ngôn ngữ: Anh (`en`) & Việt (`vi`)"

Người dùng chỉ cần **2 ngôn ngữ Anh và Việt**, không cần ~12 ngôn ngữ khác gây rối. Cách triển khai sạch ở cả 3 tầng:

| Tầng | Hiện trạng | Thiết kế đích (Chỉ Anh & Việt) |
|---|---|---|
| **1. Kho `i18n/` & `i18n.zip`** | Hiện mới có `en` | `i18n/manifest.json` chỉ khai báo `"locales": ["en", "vi"]`. `i18n.zip` chỉ đóng gói đúng 2 thư mục `en/` và `vi/`. |
| **2. Android Launcher (`L10nTool.cs`)** | Đọc động từ `Assets/i18n/<locale>/_launcher.json` | Chỉ đóng gói `en/_launcher.json` và `vi/_launcher.json`. Trong Cài đặt Launcher chỉ hiện 2 lựa chọn: **English** và **Tiếng Việt**. |
| **3. Đồng bộ 1 chạm Launcher → Game** | Người dùng phải đổi ngôn ngữ 2 lần (ở Launcher + vào game bấm nút địa cầu) | *(Khuyến nghị triển khai)* Khi người dùng chọn `Tiếng Việt` hoặc `English` trong Launcher, Launcher tự cập nhật luôn cấu hình ngôn ngữ khởi động của Stardew Valley (`startup_preferences` `<languageCode>` → `"ILoveFish.VietnameseTranslation"` hoặc `"en"`), giúp mở game lên là ăn ngay đúng ngôn ngữ đã chọn! *(Vẫn giữ nút chọn ngôn ngữ trong game hoạt động bình thường).* |
| **4. Màn hình chọn ngôn ngữ trong Game** | Game gốc hiện danh sách 12 ngôn ngữ + Tiếng Việt ở cuối | **An toàn nhất:** Không patch phá hủy `LanguageSelectionMenu` của game gốc bằng Harmony hack rủi ro (vì dễ ảnh hưởng save/co-op hoặc bản vá APK gốc); thay vào đó nhờ **Đồng bộ 1 chạm từ Launcher** ở mục 3, người dùng gần như không bao giờ phải lội vào danh sách 12 ngôn ngữ của game nữa. Nếu muốn, chỉ ưu tiên đưa nút Tiếng Việt lên vị trí dễ thấy trên màn hình chọn ngôn ngữ. |

---

## 6. Checklist nghiệm thu Phase 2A

- [ ] `[CP] Stardew Valley Vietnamese` đã đưa vào `mods-content/`, `i18n/` nội bộ đã chuyển lên `i18n/{en,vi}/mods/ILoveFish.VietnameseTranslation.json`.
- [ ] `tools/i18n.py verify` báo 0 thư mục `i18n/` sót lại trong `mods-content/` (ngoại trừ `PredictReactionToGift`).
- [ ] Đã kiểm tra không xung đột với `FontSmasherSamplePack` và `No Font Shadow`.
- [ ] Test thực tế trên Android: chọn Tiếng Việt → menu, hộp thoại, tên ngày/mùa, chữ có dấu kép, GMCM, và bản đồ hiển thị sắc nét; chuyển về English → quay về 100% tiếng Anh sạch sẽ.
