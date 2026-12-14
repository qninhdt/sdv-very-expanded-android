# Tích hợp và kiểm thử Android

## Phiên bản và mối phụ thuộc

| Nhóm | Thành phần được gói | Dependency chính |
| --- | --- | --- |
| Sunberry Village (Base) 1.1.2 | `skellady.SBVCP`, `skellady.SBVCC`, `skellady.SBVFTM`, `SunberryTeam.SBVSMAPI` | Content Patcher, Custom Companions, Farm Type Manager, Lumisteria Tilesheets, HxW Tilesheets, Item Extensions |
| Always Raining in the Valley SBV 1.5.1 | `Himetarts.ARV.CP`, `Himetarts.ARVCC` | Sunberry Base, Content Patcher, HxW Tilesheets, DLX Bundles, Custom Companions. CC Maximum dùng host từ 1.6.3 |
| Rose and the Alchemist 2.0.4 | `Wildflour.SASS` 2.0.4, `Wildflour.SASS.FTM` 2.0.3 | Sunberry Base, Content Patcher, Farm Type Manager. Các tùy chọn vật phẩm phụ giữ điều kiện cài mod upstream |
| Jonghyuk and Spanner 1.2.3 | `Arknir.Jonghyuk` | Content Patcher và Sunberry Base |
| Bear Family 1.1.1 | `MadDog.HashtagBearFam` | Content Patcher, SpaceCore, Mapping Extensions and Extra Properties, Generic Mod Config Menu, BETAS. East Scarp là dependency tùy chọn trong manifest của Bear và có mặt trong bundle |
| Metalcore Goes Cottagecore 1.1.2 | `Squeaks.MGC.CP` 1.1.2, `Squeaks.MGCCC` 1.0.0 | East Scarp, MEEP, BETAS, SpaceCore, HxW Tilesheets, PC’s Tilesheets, Custom Companions. CC Jupiter dùng host từ 2.5.0 |
| PC’s Tilesheets 1.1.0 | `PC.Tilesheets` | Content Patcher |

Nguồn tải, phiên bản, đường dẫn staging và mã nhận diện được ghi trong `mods-manifest.lock.json`. Các ZIP do người chơi cung cấp đã qua kiểm tra CRC, đường dẫn giải nén và symlink. Nhóm Jonghyuk, Bear, Metalcore và PC’s Tilesheets được nạp qua các host đã có trong bundle. Thành phần SMAPI do Sunberry cung cấp nằm ở `mods-prebuilt/Sunberry Village`.

Locale tác giả được chuyển vào `i18n/en/mods` để SMAPI Android dùng chung cơ chế nạp với các mod đã có. Một số dữ liệu CP chứa số khóa JSON không có dấu nháy và dấu phẩy cuối. Bộ đọc hiện chỉ chuẩn hóa các cú pháp này ở ngoài string, giữ nguyên các câu như `President Weevil 2: Remade`. Các tên khóa gõ nhầm có đối ứng rõ được sửa tại chỗ tham chiếu. Một số khóa upstream thiếu dữ liệu và các block comment có placeholder khiến trình verify vẫn báo cảnh báo. Khi tra cảnh báo, đọc patch đã parse rồi xác nhận điều kiện `When` trước khi sửa.

Trong Spring, vùng `SBV Secret Cave Forage` của FTM Rose từng chứa một phần tử `null` khiến log báo định dạng vật phẩm không nhận diện được. Danh sách xuân hiện để trống theo đúng ý cấu hình. Danh sách hè, thu và đông giữ ba spawn gốc.

## Bản sửa ô xanh theo tile

Android có hai đích vẽ đang tham gia khâu ghép hình. Khung bản đồ và vật phẩm theo hệ tọa độ world dùng đích render của scene. HUD dùng `uiScreen` và tỷ lệ UI. Tối ưu trước đó giữ `uiScreen` giữa các đợt vẽ HUD. Phần vẽ `DrawGreenPlacementBounds` hoặc overlay do mod chèn có thể chạy sau khi HUD thoát chế độ UI, phối hợp tọa độ world với đích render UI. Biểu hiện rõ khi zoom và scale UI khác nhau.

Sửa tại `RenderTargetOptimizer.Prefix_PopUIMode` để khôi phục render target đã lưu của scene khi kết thúc đợt UI ngoài cùng. Tối ưu cấp phát bindings, xóa UI lần đầu cần dùng và bước vẽ chuột Android vẫn được dùng. Số lần đổi render target có thể tăng khi một frame đi qua nhiều đợt UI. Tác động FPS, thời gian frame và pin trên máy ARM64 còn cần đo.

| Bài thử | Trạng thái |
| --- | --- |
| Giữ hạt giống, zoom world khác scale UI, xem ô preview và chạm | Đã kiểm trên x64. Preview bám ô `{X:119 Y:32}`, hạt được gieo đúng ô |
| Chọn bình tưới và chạm cùng vùng | Đã kiểm trên x64. Nước áp vào ô `{X:119 Y:32}` |
| Giữ đuốc để vẽ preview của vật phẩm đặt xuống đất | Đã kiểm trên x64. Hướng dẫn bám lưới ở zoom và scale UI khác nhau |
| Rê ngón tay, đổi zoom, đổi thanh công cụ, mở và đóng menu | Kiểm thêm trên cảm ứng ARM64, gồm mọi UI scale đang dùng |
| Preview nhiều ô, placement furniture, screenshot map, split-screen nếu có đường vào | Kiểm thêm từng tình huống trong môi trường hỗ trợ |

## Kiểm bằng game và ghi bằng chứng

| Nhánh | Bằng chứng x64 | Bài thử dài trước khi duyệt phát hành rộng |
| --- | --- | --- |
| Sunberry Base | Vào làng và rừng trên save thử | Chuyển ngày, lịch NPC, chợ, minecart, mua trang trại, round trip và lưu lại |
| ARV SBV | CP và CC nạp cùng Sunberry | Tình bạn, lễ hội, Max, lịch theo mùa và các tuyến Sterling |
| Rose | Xem intro Rose, vào khu vực rừng | Đơn hàng, thư, event giữa Wildflour và Rose, đổi mùa |
| Jonghyuk | Vào `Custom_SBV_JonghyukHouse`. Map rộng 35 ô | Hai NPC, điều kiện vào nhà, nhánh chọn, lịch theo mùa và hôn nhân |
| Bear Family | Vào `MadDog.BearFam.Custom_BearLodge` và xác nhận asset sự kiện nhà nghỉ được nạp | Các nhánh nhà nghỉ và lễ hội, phần thưởng thư, tùy chọn Rival Hearts, Sassy MEEP |
| Metalcore | Vào `Squeaks.MGC.CP_CCHouse`. Jupiter spawn ở nhà và `EastScarp_LoresCove` | Orchid, tương tác Cambria, đường vào vịnh, config portrait style, điều kiện ngày và mùa |
| APK | Xem phần kết quả đóng gói bên dưới | Nâng cấp trên một thiết bị ARM64, giữ save đã dùng bundle cũ và thử tạo save mới |

Dùng bản sao save `test_456327223` cho warp và lệnh QA. Với mỗi bước, ghi bundle ID, ABI, ngày mùa trong game, locale, map, điều kiện CP, kết quả mong đợi, ảnh và đoạn log. Việc warp xác nhận asset map và khả năng vào map trong save thử. Bài thử gameplay cần đi theo đường gốc và hoàn thành điều kiện sự kiện để kiểm lối vào, tiến độ và hiệu ứng.

Ảnh đối chiếu nằm trong `build/android-qa/` với tên `placement-fixed.png`, `seed-planted.png`, `watering.png`, `sunberry-village.png`, `sunberry-forest.png`, `rose-intro.png`, `jonghyuk-house.png`, `bear-lodge.png`, `cambria-house.png`. Dữ liệu thực thi QA để warp và chụp thuộc môi trường giả lập. Bundle gói nội dung, locale và SMAPI theo manifest của dự án.

## Lặp lại quy trình đóng gói

```bash
python3 tools/i18n.py verify
DOTNET_ROLL_FORWARD=Major python3 tools/pack-bundle.py
./tools/build-apk.sh Release x64
./tools/build-apk.sh Release arm64
```

Chạy hai build APK lần lượt vì chúng dùng chung staging assets và thư mục đầu ra Launcher. So `bundle-manifest.json` trong hai APK, đếm manifest của pack mới, mở `i18n.zip` để đối chiếu `en` và `vi` theo UniqueID, rồi kiểm SHA-256 của các ZIP nhúng. Kiểm APK x64 bằng giả lập và Android ARM64 bằng thiết bị thật.

Khi thử cập nhật x64, cài lên launcher trên emulator, mở đến khi provision xong rồi vào game. Chọn Tiếng Việt trong menu ngôn ngữ của game, tải save thử, xem intro hoặc dòng đặc trưng có dấu đầy đủ và đối chiếu log locale. Khi thử APK ARM64, ghi độ phân giải, zoom world, UI scale và thời gian khung hình của scene có nhiều lớp UI. Dùng một copy save trước khi thử các event và quest có điều kiện một lần.

## Kiểm tiếng Việt trên giả lập

Đã chọn Tiếng Việt trong menu của game và tải save thử với log `locale set to vi`. Content Patcher đã xuất các asset hội thoại Diala, Mia, Rose, Wildflour, Jonghyuk, Spanner, Sondra và Cambria chứa intro tiếng Việt. Hộp thoại Diala đã hiển thị dấu tiếng Việt trong bản đồ quán. Export `Data/mail` giữ nguyên `%item id (O)HimeTarts.ARV_Summer_Pink_Lemonade %%` và `%item id (O)HimeTarts.ARV_Kitty_Muffin 3 %%` trong hai thư đã sửa. Đây là kiểm asset live và hiển thị trên x64. Cột thử dài ở trên ghi các case cần thực hiện tiếp cho từng quest.

## Kết quả đóng gói

Bundle `ve-1.0-22ec089d-899c2c10-683d41` có 136 mod và 362 tệp trong ZIP locale EN/VI. HarmonyVerifier quét 56 DLL và 581 target với 0 lỗi và 0 cảnh báo. `i18n verify` báo 0 lỗi cấu trúc locale. Một số tham chiếu upstream còn cảnh báo như nêu ở trên.

| APK | SHA-256 |
| --- | --- |
| [Release x64](../../dist/SDV-VeryExpanded-latest-x64.apk) | `0fb147a13c711ba4372d1812e168051761ea2d806a4da7a5b81e1c7bbae764ac` |
| [Release ARM64](../../dist/SDV-VeryExpanded-latest.apk) | `dade4ae56c8629827c5013bbaa384a11929bfe3e3dc1022fcc2f0db4ae919301` |

Đã xác minh chữ ký hai APK và hash của ba ZIP nhúng. Đã đối chiếu ABI, dependency bắt buộc của các pack mới và 21.064 khóa ở từng locale trong các archive. Bản x64 đã nâng cấp trên emulator, provision đúng bundle ID và mở lại save thử với `locale set to vi`. Trong runtime của APK này, thư chào mừng Bear đã hiện nội dung Việt trong asset `Data/mail` và giữ nguyên hai lệnh phần thưởng. Bản ARM64 đã qua kiểm tra gói và chữ ký, còn chờ kiểm trên máy thật.
