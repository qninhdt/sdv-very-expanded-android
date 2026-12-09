# Kế hoạch Việt hóa Tổng thể (Phase 2 — Chỉ 2 Ngôn ngữ Anh & Việt)

> **Phạm vi:** Toàn bộ hệ sinh thái `sdv-very-expanded-android` gồm **Stardew Valley 1.6 gốc (Vanilla)**, **Android Launcher**, **SMAPI Core**, và **87 mods (65,642 keys)** + 1 ngoại lệ đọc đĩa (`PredictReactionToGift`).
> **Nền tảng đã hoàn tất ở Phase 1:** Xem kiến trúc SSOT tiếng Anh tại [00-plan.md](00-plan.md). Toàn bộ văn bản hiện thị trong game đã đi qua `i18n/{en,vi}/` duy nhất, không còn thư mục `i18n/` rác nằm rải rác trong từng mod.

---

## 1. Mục tiêu & Nguyên tắc bất di bất dịch

1. **Chỉ hỗ trợ đúng 2 ngôn ngữ: Tiếng Anh (`en`) và Tiếng Việt (`vi`)**
   - `en` là nguồn chuẩn (`default` trong SMAPI) và là fallback an toàn nếu một khóa nào đó chưa kịp dịch.
   - Launcher dùng lựa chọn ngôn ngữ riêng. Ngôn ngữ chọn trong game điều khiển bản dịch game gốc và bản dịch các mod qua SMAPI.
   - Không mang theo ~20 ngôn ngữ thừa khác vào APK hay `i18n.zip`, giúp nhẹ dung lượng và dễ bảo trì.
2. **Giọng văn miền Bắc chuẩn — Tự nhiên như người thật nói — 0% AI slop**
   - Mọi hội thoại phải tuân thủ tuyệt đối [03-quy-tac-dich-va-chong-ai-slop.md](03-quy-tac-dich-va-chong-ai-slop.md).
   - Xưng hô, vai vế, ngữ điệu và quan hệ giữa mọi nhân vật (bao gồm Player nam/nữ) phải bám chặt [04-mang-luoi-quan-he-nhan-vat.md](04-mang-luoi-quan-he-nhan-vat.md).
   - Thuật ngữ, tên địa danh, vật phẩm, quái vật dùng chung một **Master Glossary** trích từ Vanilla 1.6 (ILoveFish – Kou – Luxanna).
3. **Kế thừa thông minh — Không dịch lại từ con số 0 những gì cộng đồng đã dịch hay**
   - Tận dụng 8 gói Việt hóa đã kiểm định (phủ 100% Vanilla 1.6 + **82.9%** tổng số key modpack), nhưng **tuyệt đối không chép nguyên xi kiểu chắp vá**:
     - Tự động sửa 5 lỗi cú pháp JSON chết người của các gói Nexus.
     - Lọc chuyển hóa phương ngữ miền Nam → miền Bắc (đặc biệt ~850 từ ở Ridgeside Village và ~250 từ ở SVE).
     - Viết lại toàn bộ các cụm AI slop, dịch sai nghĩa, dịch ngược, và lỗi xưng hô `"Anh/Chị"` (đặc biệt ở East Scarp NPCs và Romanceable Rasmodia).
   - Giữ vững kiến trúc **Zero-Patchwork SSOT**: Không cài rời các mod Việt hóa Nexus vào từng mod mà bóc tách giá trị JSON sạch nạp vào `i18n/vi/`.

---

## 2. Cấu trúc bộ tài liệu Kế hoạch (`plans/i18n-centralization/`)

| File | Nội dung chính | Mục đích sử dụng |
|---|---|---|
| [00-plan.md](00-plan.md) | Kiến trúc tập trung `i18n/` (Phase 1 — đã hoàn thành) | Tham chiếu kiến trúc SMAPI/Launcher/Bundle |
| [01-tong-quan-va-lo-trinh-vi.md](01-tong-quan-va-lo-trinh-vi.md) | Tổng quan, nguyên tắc, lộ trình 6 chặng & nghiệm thu | Bản đồ điều phối toàn dự án Phase 2 |
| [02-tich-hop-vanilla-va-font-android.md](02-tich-hop-vanilla-va-font-android.md) | Tích hợp Stardew Valley 1.6 gốc, Font tiếng Việt Android, khóa 2 ngôn ngữ Anh–Việt | Triển khai hạ tầng game gốc & hiển thị mobile |
| [03-quy-tac-dich-va-chong-ai-slop.md](03-quy-tac-dich-va-chong-ai-slop.md) | **Bộ Quy tắc dịch Anh → Việt** (miền Bắc, bảng Nam→Bắc, 10 dấu vân tay AI bị cấm, Glossary, Tokens) | Kim chỉ nam bắt buộc cho mọi lượt dịch & biên tập |
| [04-mang-luoi-quan-he-nhan-vat.md](04-mang-luoi-quan-he-nhan-vat.md) | **Mạng lưới quan hệ nhân vật** (Player + ~190 NPCs toàn pack + Schema `character-graph.json`) | Nguồn chuẩn xưng hô, giọng văn & tự động validate |
| [05-phan-loai-87-mods-va-chien-luoc-dich.md](05-phan-loai-87-mods-va-chien-luoc-dich.md) | Phân loại đủ **87 mods + Core** thành 3 nhóm (Dùng lại / Dùng lại+Sửa / Tự dịch) | Theo dõi khối lượng & thứ tự xử lý từng mod |
| [06-cong-cu-validate-va-qa-tu-dong.md](06-cong-cu-validate-va-qa-tu-dong.md) | Mở rộng `tools/i18n.py` (`import-pack`, `normalize-north`, `lint-vi`, `progress`) & QA Android | Tự động hóa kiểm định chất lượng & test trên máy |

---

## 3. Toàn cảnh khối lượng (Số liệu thực tế từ repo)

Tổng kho ngôn ngữ của modpack: **65,642 keys** (87 mods + `_launcher.json` 77 keys + `_smapi.json` 29 keys) + **180 file XNB** của Stardew Valley 1.6 gốc.

| Nhóm chiến lược | Số lượng | Số keys | Tỉ trọng | Nguồn gốc & Hành động |
|---|---:|---:|---:|---|
| **Vanilla 1.6 gốc** | 180 XNB + Font | *(game gốc)* | Nền tảng | Dùng gói `ILoveFish.VietnameseTranslation` (9.5/10), sửa typo nhỏ, xử lý tương thích Rasmodia nữ & Font Android |
| **Nhóm A — Dùng lại + Làm sạch nhẹ** | 11 mods | 25,447 | **38.8%** | `RSV 2.5.17`, `SnS 2.3.10`, `Frontier Farm`, + 5 `vi.json` từ git history → fix JSON, chuyển Nam→Bắc, đồng bộ Glossary |
| **Nhóm B — Dùng lại + Biên tập / Viết lại mạnh** | 8 mods | 28,990 | **44.2%** | `SVE 1.15.11`, `East Scarp Core/NPCs`, `Eli & Dylan`, `Rasmodia` → giữ đoạn dịch tay hay, viết lại toàn bộ AI slop / dịch sai / lỗi xưng hô |
| **Nhóm C1 — Hội thoại/NPC chưa có nguồn** | 15 mods | 7,470 | **11.4%** | Sen (`LitD`), Caroline, Rodney, Nora, GiEX, Downhill, SpousesReactToDeath, Clint, Leilani... → tự dịch chuẩn (hoặc tùy chọn nhập thêm nguồn cộng đồng rồi audit) |
| **Nhóm C2 — UI / Config / Tiện ích / Core** | 53 mods + 2 Core | 3,735 | **5.7%** | Launcher, SMAPI, UIInfoSuite2, Minecarts, WorldNavigator, Seasonal Outfits, GMCM configs → tự dịch từ đầu theo Master Glossary |
| **TỔNG CỘNG** | **87 mods + 2 Core + Vanilla** | **65,642 + Vanilla** | **100%** | — |

---

## 4. Lộ trình thực thi 6 giai đoạn (Phase 2A → 2F)

```mermaid
flowchart LR
    P2A["2A: Hạ tầng VI\nVanilla + Font + 2 ngôn ngữ"] --> P2B["2B: Chuẩn hóa Dữ liệu\nGlossary + Character Graph + Tools"]
    P2B --> P2C["2C: Nhóm C2 + Nhóm A\nLauncher/SMAPI/UI + RSV/SnS"]
    P2C --> P2D["2D: Nhóm B\nSVE + East Scarp + EliDylan + Rasmodia"]
    P2D --> P2E["2E: Nhóm C1\n15 mod NPC/Story còn lại"]
    P2E --> P2F["2F: Validate toàn cục\n& Test runtime Android"]
```

### Phase 2A — Hạ tầng Tiếng Việt & Khóa 2 ngôn ngữ Anh–Việt
- Đóng gói `ILoveFish.VietnameseTranslation` (rút gọn & chuẩn hóa cho Android) vào modpack; xử lý tương thích với `FontSmasher` / `No Font Shadow`.
- Bật `"vi"` trong `i18n/manifest.json`, tạo cấu trúc `i18n/vi/`.
- Launcher (`L10nTool.cs`) chỉ hỗ trợ `English` và `Tiếng Việt`. Tích hợp mục Tiếng Việt vào menu ngôn ngữ trong game Android.
- **Mốc kiểm tra:** Build APK cài chạy thử, vào màn hình chính game hiện tiếng Việt sắc nét không vỡ dấu, không lỗi font.

### Phase 2B — Dựng bộ chuẩn Glossary, Mạng lưới nhân vật & Công cụ tự động
- Khởi tạo `i18n/glossary.json` (rút chuẩn thuật ngữ từ Vanilla 1.6 XNBs) và `i18n/character-graph.json` (hồ sơ toàn bộ ~190 NPCs + quy tắc xưng hô).
- Nâng cấp `tools/i18n.py` với các lệnh: `import-pack`, `normalize-north`, `lint-vi`, `progress`.

### Phase 2C — Nhóm C2 (UI/Core) + Nhóm A (RSV, SnS, Frontier, 5 mod git history)
- Dịch hoàn thiện `_launcher.json` (77 keys), `_smapi.json` (29 keys), `PredictReactionToGift` (14 keys) và 53 mod UI/Config (3,629 keys).
- Chạy `import-pack` + `normalize-north` + đồng bộ Glossary cho Nhóm A (25,447 keys) và dịch bổ sung ~1–2% key mới phát sinh của bản `3.0.9` / `2.5.17` / `2.3.10`.
- **Kết quả sau 2C:** Toàn bộ giao diện, Launcher, Game gốc + ~45% modpack đã chạy tiếng Việt cực mượt!

### Phase 2D — Nhóm B (Biên tập & Viết lại sâu: SVE, East Scarp, Eli & Dylan, Rasmodia)
- **SVE (11,388 keys):** Giữ nền dịch tay hay, sửa các lỗi dịch ngược nghĩa/biển báo ngược/từ miền Nam, dịch bổ sung key còn sót.
- **Eli & Dylan (2,937 keys):** Làm mềm câu mô tả, sửa xưng hô với dân làng, khử ~68 từ Nam & cụm AI.
- **East Scarp (11,824 keys):** Quét khử triệt để toàn bộ `"Anh/Chị"`, viết lại các đoạn AI slop nặng (`2.44%`+), sửa xưng hô trẻ con (Eloise, Ethan) & dịch ~668 key mới từ `3.0.4 → 3.0.9`.
- **Romanceable Rasmodia (2,814 keys):** Tách sạch khỏi file SVE cũ đi kèm, sửa toàn bộ lỗi thuật ngữ (`ectoplasm`...), sửa xưng hô bé Morgan & giọng văn pháp sư nữ Rasmodia cho mượt và khớp với SVE/Vanilla.

### Phase 2E — Nhóm C1 (15 mod NPC / Hội thoại còn lại — 7,470 keys)
- Thống nhất tên **Nhà văn hóa** cho `Community Center` trong toàn bộ bản dịch và glossary, đối chiếu với XNB tiếng Việt trước khi dịch tiếp.
- Dịch từng nhân vật theo đúng hồ sơ trong `04-mang-luoi-quan-he-nhan-vat.md` (hoặc nếu người dùng quyết định tải thêm nguồn cộng đồng cho 6–8 mod như Sen/Caroline/Rodney/Nora/Clint/GiEX thì đưa qua cùng pipeline audit + biên tập).
- Đảm bảo tương thích xưng hô đặc biệt cho `Childhood Sweetheart Caroline` (bạn thuở nhỏ → người yêu), `Clint Reforged` (hẹn hò được), và `Spouses React to Death` (xưng hô vợ/chồng khớp 100% với Vanilla/SVE/RSV).

### Phase 2F — Hậu kiểm tự động & Kiểm thử thực tế trên Android
- Chạy `python3 tools/i18n.py verify` và `python3 tools/i18n.py lint-vi` đạt **0 lỗi nghiêm trọng** (0 lỗi token, 0 lỗi JSON, 0 từ miền Nam bị cấm, 0 `"Anh/Chị"`, 0 lỗi trẻ con xưng `"tôi"`).
- Dùng `make push-i18n` đẩy bản dịch lên thiết bị Android, kiểm tra `SMAPI-latest.txt` sạch lỗi ContentPatcher/i18n, chụp màn hình nghiệm thu trên cả nhân vật Farmer **Nam** và **Nữ**.

---

## 5. Tiêu chí nghiệm thu (Definition of Done)

- [ ] Chỉ tồn tại 2 locale `en` và `vi` trong `i18n/manifest.json`, Launcher và `i18n.zip`.
- [ ] `tools/i18n.py verify` đạt **100% key coverage** cho `vi`, **0 lỗi token/placeholder**, **0 lỗi JSON**.
- [ ] `tools/i18n.py lint-vi` xác nhận: 0 cụm `"Anh/Chị"`, 0 từ miền Nam trong danh sách chặn, 0 trẻ con xưng `"tôi"`, tỷ lệ AI-slop markers `< 0.2%` (chỉ còn ngoại lệ có chủ đích).
- [ ] Font tiếng Việt hiển thị sắc nét đầy đủ dấu (kể cả chữ hoa có dấu kép như `Ắ, Ặ, Ễ, Ộ, Ự, Ỷ`) trên hộp thoại, menu, bản đồ, bảng nhiệm vụ và UI của GMCM / LookupAnything / UIInfoSuite2 trên Android.
- [ ] `SMAPI-latest.txt` không có lỗi đỏ liên quan tới `i18n`, `ContentPatcher` hay `AdditionalLanguages` khi chơi trên cả save Farmer Nam và Farmer Nữ.
