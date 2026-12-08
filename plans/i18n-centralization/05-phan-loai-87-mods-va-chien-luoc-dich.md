# Phân loại Toàn bộ 87 Mods & Chiến lược Dịch Chi tiết

Tài liệu này phân loại **chính xác 100% toàn bộ 87 mods + 2 file Core (65,642 keys) + Vanilla 1.6** vào 3 nhóm chiến lược dựa trên kết quả kiểm định chất lượng thực tế từ 8 gói nguồn bạn đã tải và 5 file `vi.json` sẵn có trong git history (`3b203cff`).

---

## Tổng hợp Tỉ trọng 3 Nhóm Chiến lược

| Nhóm | Chiến lược | Số mod | Số keys | Tỉ trọng |
|---|---|---:|---:|---:|
| **Vanilla** | Dùng lại 98% + vá typo & chỉnh load-order | Game gốc (180 XNB) | *(Vanilla)* | Nền tảng |
| **Nhóm A** | **Dùng lại + Làm sạch nhẹ** (Fix JSON, Nam→Bắc, Glossary, dịch ~1–2% key mới) | 11 mods | **25,447** | **38.8%** |
| **Nhóm B** | **Dùng lại có chọn lọc + Biên tập / Viết lại mạnh** (Khử AI slop, sửa sai nghĩa, sửa xưng hô) | 8 mods | **28,990** | **44.2%** |
| **Nhóm C1** | **Tự dịch từ đầu — Nhóm Hội thoại / NPC** *(hoặc tùy chọn nhập thêm nguồn cộng đồng rồi audit)* | 15 mods | **7,470** | **11.4%** |
| **Nhóm C2** | **Tự dịch từ đầu — Nhóm UI / Config / Tiện ích / Core** | 53 mods + 2 Core | **3,735** | **5.7%** |
| **TỔNG** | **Toàn bộ hệ thống** | **87 mods + 2 Core** | **65,642** | **100%** |

---

## 1. Nhóm A — Dùng lại + Làm sạch nhẹ (11 mods — 25,447 keys — 38.8%)

Các mod này đã có bản Việt hóa chất lượng **8.0–9.5/10**, khớp **98.5%–99.8% key** với repo, văn phong tự nhiên, dấu hiệu AI slop rất thấp (`< 0.8%`). **Không dịch lại từ đầu** — chỉ chạy pipeline tự động + rà soát điểm yếu cụ thể đã phát hiện.

| Mod (`UniqueID`) | Keys | Nguồn tái sử dụng | Công việc cần làm cụ thể |
|---|---:|---|---|
| `Rafseazz.RSVCP` | 17,554 | `RSV 2.5.17 Vietnamese` *(khớp 99.8%)* | 1) Fix lỗi JSON dòng 2864; 2) Chuyển **~851 từ miền Nam → Bắc** (*nha, hả?, quá trời, xíu, tụi nhỏ, chén*); 3) Đồng bộ Master Glossary; 4) Dịch bổ sung ~35 key mới + ~298 key còn sót tiếng Anh. |
| `Rafseazz.RidgesideVillage` | 212 | `RSV 2.5.17` (`RidgesideVillage/i18n/vi.json`) | Import sạch + đồng bộ Glossary UI/config. |
| `Rafseazz.RSVCC` | 25 | `RSV 2.5.17` (`[CC] Ridgeside Village/i18n/vi.json`) | Import sạch + rà nhãn màu/cấu hình. |
| `DN.SnS` *(Sword & Sorcery CP)* | 6,392 | `SnS 2.3.10 Vietnamese` *(khớp 98.5%, thuần Bắc 3,305 vs 24 Nam!)* | 1) Fix lỗi JSON `Handbook.json` dòng 32; 2) Sửa tên quái/vật phẩm dịch thô (*Squid Kid* ≠ *Đứa Trẻ Mực*); 3) Kiểm tra xưng hô chia giới tính động cho Mateo/Hector; 4) Dịch bổ sung ~97 key mới + ~82 key còn sót. |
| `KCC.SnS` *(Sword & Sorcery SMAPI)* | 335 | `SnS 2.3.10` (`[SMAPI] Sword & Sorcery/i18n/vi.json`) | Import sạch + rà UI kỹ năng/ma pháp cho khớp `DN.SnS`. |
| `flashshifter.FrontierFarm` | 80 | `Frontier Farm 1.15.11 Vietnamese` *(thuần Bắc, 0 từ Nam)* | Import sạch (khớp 69/80 key) + dịch bổ sung 11 key config/mô tả mới. |
| `Pathoschild.LookupAnything` | 532 | Git history `3b203cff` *(upstream cộng đồng)* | Import sạch + đồng bộ Glossary Vanilla + dịch bổ sung các key mới bản 1.6. |
| `7eventy7.StandardizedSeedSprites` | 169 | Git history `3b203cff` | Import sạch + chuẩn hóa chính tả (`tùy` nhất quán). |
| `Bouhm.NPCMapLocations` | 79 | Git history `3b203cff` | Import sạch + dịch tên `Mr./Mrs. Raccoon` khớp Vanilla 1.6. |
| `Pathoschild.Automate` | 52 | Git history `3b203cff` | Import sạch + **sửa lỗi dịch sai kỹ thuật** (`"60 giây một lần"` → `"60 tích tắc = 1 lần/giây"`). |
| `spacechase0.GenericModConfigMenu` | 17 | Git history `3b203cff` | Import sạch + kiểm tra đồng nhất chính tả (`Hủy`, `Tùy chọn`). |

---

## 2. Nhóm B — Dùng lại có chọn lọc + Biên tập / Viết lại mạnh (8 mods — 28,990 keys — 44.2%)

Các mod này đều đã có nguồn khớp **94%–99.6% key**, giúp tiết kiệm rất nhiều thời gian đối chiếu cốt truyện, **nhưng chứa các lỗi nghiêm trọng** (AI slop lộ liễu, dịch sai nghĩa, mâu thuẫn xưng hô, `"Anh/Chị"` gạch chéo). Phải kết hợp **giữ phần tốt + viết lại có mục tiêu toàn bộ phần tệ**.

| Mod (`UniqueID`) | Keys | Hiện trạng nguồn | Chiến lược xử lý chi tiết |
|---|---:|---|---|
| `FlashShifter.StardewValleyExpandedCP` | 11,388 | `SVE 1.15.11` *(khớp 99.4%, 7.5/10)* | **Giữ lại (~80%):** Toàn bộ cốt lõi 1.14 dịch tay (nhóm Thanh Nguyen — văn rất mượt).<br>**Sửa/Viết lại (~20%):** Fix JSON dòng 935; lọc ~252 từ Nam; đảo lại biển báo ngược (`{{FarmName}} Trang trại` → `Trang trại {{FarmName}}`); quét soát lỗi dịch sai/ngược nghĩa ở phần cập nhật 1.15 + ~253 key sót EN + ~71 key thiếu; đồng bộ xưng hô Rasmodia nữ trong các đoạn nhắc tới Pháp sư. |
| `FlashShifter.SVECode` | 24 | `SVE 1.15.11` (`Code/i18n/vi.json`) | Import sạch + kiểm tra ngắn gọn các nhãn UI. |
| `Lemurkat.EastScarpNPCs` | 11,096 | `East Scarp 3.0.4` *(khớp 94.0%, 5.5/10 — **AI slop 2.44%**)* | **Không dùng nguyên xi!** Chạy `lint-vi` gắn cờ toàn bộ:<br>1) 100% câu chứa `"Anh/Chị"` → chuyển sang `^` / `${anh^chị}$` hoặc đại từ tự nhiên;<br>2) 100% câu trẻ con (Eloise, Ethan) xưng sai vai vế (`bác nông dân`, `tôi`);<br>3) Toàn bộ ~250+ cụm AI slop (`thật là một`, `một cách...`, `điều đó thật`, `tôi đánh giá cao`) & câu dịch word-by-word (`"nói với tôi tôi tuyệt vời..."`);<br>4) Dịch mới **~668 key bổ sung** từ `3.0.4 → 3.0.9` và ~152 key còn tiếng Anh. |
| `Lemurkat.EastScarp` | 728 | `East Scarp Core 3.0.4` *(khớp 98.8%)* | Fix JSON dòng 260; đồng bộ Glossary địa danh/vật phẩm; khử ~15 cụm AI & từ Nam; dịch bổ sung ~9 key mới. |
| `atravita.EastScarp` | 1 | `East Scarp C#` | Import 1 key. |
| `TenebrousNova.EliDylan.CP` | 2,937 | `Eli & Dylan 1.4.4` *(khớp 99.6%, 7.0/10)* | 1) Fix JSON dòng 1710;<br>2) Lọc ~68 từ Nam (`ổng` 21, `hả?` 30);<br>3) Viết lại các câu mô tả hành động `%...` bị cứng (`"vẫy tay chào bạn, nhưng không dừng lại để trò chuyện"`) & ~51 cụm AI slop;<br>4) Sửa xưng hô giữa Eli/Dylan với dân làng đồng trang lứa (như Emily: bỏ `"Cô – tôi"`). |
| `atravita.NovaNPCTest` | 2 | `Eli & Dylan` (`NovaNPCTest/i18n/vi.json`) | Import 2 keys. |
| `Nom0ri.RomRas` *(Romanceable Rasmodia)* | 2,814 | `RrasmodiaVie 1.1.0` *(khớp 96.6%, 5.0/10)* | **BỎ HOÀN TOÀN** file SVE cũ đính kèm trong zip để không đè SVE 1.15.11! Chỉ bóc `Nom0ri.RomRas` rồi **biên tập lại sâu**:<br>1) Sửa toàn bộ thoại bé **Morgan** (từ xưng `"Tôi"` khô cứng → `cháu/em`);<br>2) Sửa thuật ngữ sai (`"chất nguyên sinh"` → khớp Vanilla `ectoplasm`);<br>3) Chỉnh văn phong **Rasmodia (nữ)** cho bí ẩn, thanh thoát, bỏ hẳn giọng dịch máy (`"đề tài để cười cợt"`, `"Bạn đã đạt được..."`);<br>4) Dịch bổ sung ~95 key mới lên `3.5.0`. |

---

## 3. Nhóm C1 — Hội thoại / Cốt truyện NPC Chưa có Nguồn (15 mods — 7,470 keys — 11.4%)

Đây là các mod **có hội thoại nhân vật, sự kiện trái tim hoặc cốt truyện** chưa nằm trong 8 gói bạn đã tải.

> **Lựa chọn linh hoạt cho người dùng:**
> - **Phương án 1 (Mặc định trong plan):** Tự dịch từ đầu theo đúng Bộ Quy tắc (`03`) + Mạng lưới Nhân vật (`04`) theo từng nhân vật một (batch nhỏ để đảm bảo chất lượng văn nói miền Bắc 100%, không bị AI slop).
> - **Phương án 2 (Tùy chọn tiết kiệm thời gian):** Với 7 mod lớn nhất bảng dưới đây (đã xác nhận có bản dịch trên Nexus), nếu muốn bạn có thể tải thêm về `tmp/vi-sources/` → chạy qua đúng quy trình kiểm định như Nhóm A/B rồi mới quyết định dùng hay tự dịch.

| # | Mod (`UniqueID`) | Keys | Bản chất nội dung | Ghi chú đặc biệt khi dịch |
|---:|---|---:|---|---|
| 1 | `7thAxis.LitD.CP` *(Lurking in the Dark — Sen)* | 1,420 | Hội thoại & cốt truyện Sen (Người Bóng Tối) | Giọng dịu dàng, sâu sắc như Krobus; khớp East Scarp *(có bản Nexus #23115)*. |
| 2 | `Solariaze.ChildhoodSweetheartCaroline` | 1,288 | Overhaul Caroline (bạn thuở nhỏ → hẹn hò) | **Xưng hô tối quan trọng:** `tớ – cậu` → `em – anh^chị`, giọng hoài niệm *(có bản Nexus #30425)*. |
| 3 | `TheFrenchDodo.RodneyOBrien` | 1,078 | Hội thoại Rodney (chú của Elliott) & Meredith | Văn chương, dí dỏm, xưng `chú – cháu` với Elliott. |
| 4 | `Bagi.Nora.CP` *(Nora the Herpetologist)* | 883 | Hội thoại Nora (nhà nghiên cứu bò sát) | Đam mê chuyên môn, thẳng thắn, gần gũi. |
| 5 | `mistyspring.GiEXredux` *(GI Extra Locations)* | 799 | Đảo Gừng mở rộng + NPC Javi | Khớp hoàn toàn tên địa danh Đảo Gừng & Leo/Birdie của Vanilla. |
| 6 | `DH.Kiyuga.Characters` *(Downhill Project NPCs)* | 521 | 3 NPC Anderson, Arthur, Julia | Dân làng mộc mạc *(có bản Nexus #31201)*. |
| 7 | `LemurKat.CommunityCenter.CP` | 458 | Mở rộng Nhà Văn hóa Cộng đồng | Khớp 100% tên các gói Junimo & phòng chức năng của Vanilla. |
| 8 | `CasualInvidia.SpousesReactToDeath` | 390 | Phản ứng của Vợ/Chồng khi Player ngất ở hang | **Cực nhạy cảm về xưng hô:** Phải khớp 100% cách xưng hô sau kết hôn của từng vợ/chồng Vanilla *(có bản Nexus #32283)*. |
| 9 | `SoftPandaBoi.ClintReforged` | 282 | Cải thiện cốt truyện & hẹn hò Clint | Khớp Vanilla Clint; chuyển mượt từ rụt rè sang chân thành. |
| 10 | `ZoeDoll.NPCLeilani` | 186 | Hội thoại Leilani (gia đình Pika & Keahi ở RSV) | Khớp giọng & quan hệ gia đình nhà Pika của RSV. |
| 11 | `JennaJuffuffles.MarinerToMermaid` | 57 | Cốt truyện đổi Thủy thủ già thành Tiên cá | Văn phong huyền ảo, thơ mộng. |
| 12 | `joiinks.IFixedHim` | 50 | Chỉnh thoại Shane sau hồi phục | Giữ đúng chất giọng Shane cộc nhẹ nhưng ấm áp. |
| 13 | `DH.Kiyuga.Main` | 37 | Địa danh & cấu hình Downhill Project | Khớp `DH.Kiyuga.Characters`. |
| 14 | `recon88.NoPamEnabling` | 12 | Chỉnh 12 câu thoại liên quan Pam | Khớp hoàn toàn giọng Pam/Penny của Vanilla. |
| 15 | `IMS.CP.MarnieDeservesBetter` | 9 | 9 câu thoại bổ sung cho Marnie & Lewis | Khớp hoàn toàn giọng Marnie/Lewis của Vanilla. |

---

## 4. Nhóm C2 — Tự dịch từ đầu: Core, UI, HUD, Config & Mod Nhỏ (53 mods + 2 Core — 3,735 keys — 5.7%)

Nhóm này **nên tự dịch từ đầu 100% theo Master Glossary** (không cần tải nguồn rời vì câu cực ngắn, thuần UI/nhãn cấu hình/tên vật phẩm, tự dịch sẽ sạch, đồng nhất và không lỗi kỹ thuật). Chia thành 3 tiểu nhóm thực thi nhanh gọn:

### Tiểu nhóm C2.1 — Hạ tầng Cốt lõi & Giao diện chính (1,341 keys)
| Mod / File | Keys | Nội dung |
|---|---:|---|
| `_launcher.json` | 77 | Toàn bộ UI Android Launcher (cài đặt, giải nén bundle, quản lý mod, save, log) |
| `_smapi.json` | 29 | Thông báo lõi SMAPI trong game |
| `pneuma163.WorldNavigator` | 387 | Giao diện bản đồ dịch chuyển & tên điểm đến (đồng bộ địa danh Vanilla/SVE/RSV/ES) |
| `DazUki.UIInfoSuite2Alt` | 301 | HUD hiển thị vận may, sinh nhật, tưới cây, kinh nghiệm, thời tiết, lịch |
| `jibb.minecarts` | 591 | Tên trạm & menu hệ thống Xe goòng mở rộng (đồng bộ 100% tên địa danh) |
| `Cabbose.Sage.TimeMaster.ItsStardewTime` | 133 | Giao diện đồng hồ, tốc độ thời gian |
| `Pathoschild.ChestsAnywhere` | 85 | Quản lý rương từ xa (nhãn menu, danh mục, phím tắt) |
| `mushymato.LivestockBazaar` | 41 | Giao diện mua bán gia súc mới |
| `FlyingTNT.SocialPageOrderRedux` | 37 | Sắp xếp trang quan hệ xã hội |
| `SpaceBaby.PartOfTheCommunity` | 21 | Cấu hình GMCM mod *Part of the Community* (vừa chuyển sang `mods-src/`) |
| `aedenthorn.QuestHelper` | 20 | Hỗ trợ theo dõi nhiệm vụ |
| `spacechase0.SpaceCore` | 17 | Tùy chọn framework SpaceCore |
| `YunHikari.PredictReactionToGift` | 14 | **Ngoại lệ disk-reading:** Đặt trực tiếp tại `mods-prebuilt/PredictReactionToGift/i18n/vi.json` |
| `DLX.QuickSave` | 3 | Nút lưu nhanh trên Android |
| `greentodd.CalendarAnniversary` | 2 | Lịch kỷ niệm ngày cưới / bạn cùng phòng |

### Tiểu nhóm C2.2 — Mod Đồ họa, Trang phục, Chân dung & Bản đồ phụ (1,781 keys)
Toàn bộ chủ yếu là **GMCM Config** (tên tùy chọn bật/tắt, kiểu trang phục, hiệu ứng) và tên một số công trình/vật phẩm:
- `Rafseazz.RSVSeasonalOutfits` (256), `ReMapping.Vlgor` (208), `Poltergeister.SeasonalCuteCharacters` (193), `DolphINaF.VendorPortraits` (168), `JennaJuffuffles.Obelisk` (163), `DolphINaF.ExtraPortraits` (118), `PeacefulEnd.DynamicReflections` (98), `jennajuffuffles.SpaSolariumRevisited` (73), `Tikamin557.CP.AdditionalFarmCave` (43), `Poltergeister.SeasonalCuteSpritesSVE` (25), `JennaJuffuffles.CustomSlimeShed` (23), `DolphINaF.ESPortraits` (20), `Poltergeister.SeasonalCuteSpritesES` (17), `DH.Kiyuga.TerrainReset` (8), `mouahrara.BuildableGingerIslandFarm` (7), `DaisyNiko.Tilesheets` (7), `jennajuffuffles.CuterSlimesRefreshed` (4), `Lumisteria.LumiTilesheetsIndoor` (1).

### Tiểu nhóm C2.3 — Mod Animation Vật phẩm & Tiện ích siêu nhỏ (613 keys)
Chủ yếu là cấu hình bật/tắt hoạt ảnh cho đá quý, thức ăn, cá, đồ nội thất, quần áo (dùng chung mẫu câu ngắn gọn *"Bật hoạt ảnh cho [tên vật phẩm]"* khớp 100% Glossary Vanilla!):
- `Undare.AnimatedGemstones` (93), `Gervig91.AnimatedFood` (92), `Gervig91.AnimatedFish` (91), `Gervig91.AnimatedFurnitureAndStuff` (57), `Gervig91.AnimatedFishSVE` (30), `mistyspring.ItemExtensions` (25), `mushymato.TrinketTinker` (23), `Gervig91.AnimatedSlimeEggandLoot` (23), `Gervig91.AnimatedClothes` (22), `Gervig91.AnimatedRSVFish` (19), `dylanjames.sittingrestoresenergy` (13), `mistyspring.mistycore` (11), `Gervig91.AnimatedESFish` (11), `DLX.Bundles` (11), `Esca.FarmTypeManager` (10), `dylanjames.skiporsocialize.cp` (5), `irocendar.Renamer` (2), `dylanjames.alwaysactive` (2), `JennaJuffuffles.SignLock` (2), `focustense.StardewUI` (1), `JohnPeters.WhatDoesTrashBearWant` (1), `DecidedlyHuman.MappingExtensionsAndExtraProperties` (1).

---

## 5. Các Ngoại lệ đã Chốt từ Phase 1 (Không bị bỏ sót)

1. **`YunHikari.PredictReactionToGift` (14 keys):** Mod đọc đĩa trực tiếp → giữ `i18n/vi.json` song song `i18n/default.json` trong `mods-prebuilt/PredictReactionToGift/i18n/` và vẫn quản lý bản chuẩn trong `i18n/vi/mods/YunHikari.PredictReactionToGift.json` (script `pack-bundle.py` hoặc `tools/i18n.py` tự đồng bộ sang đĩa để không bao giờ lệch SSOT).
2. **3 Prebuilt DLLs giữ nguyên tiếng Anh ở GMCM config:** `EventLimiter.dll`, `FasterPathSpeed.dll`, `MiniBars.dll` — chỉ có vài nhãn config kỹ thuật trong GMCM, 0 chữ hiển thị trong gameplay/HUD/hội thoại (đã thống nhất giữ nguyên để không phải decompile rủi ro).
