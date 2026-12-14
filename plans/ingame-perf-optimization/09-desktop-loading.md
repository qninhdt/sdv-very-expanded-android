# SVVE 1.0.7 · Thử nghiệm thời gian mở game và đọc save trên desktop

14/12/2026 · 06d891c3 · Linux x64, i5-11400H, .NET 11 Release, TieredPGO tắt. Mỗi phương án chạy 5 process mới, không xóa page cache của hệ điều hành. Số chính là trung vị. Không chạy giả lập, không sửa APK, game hoặc save.

**Chưa có số đo từ chạm icon đến Home nhận input hay từ chọn save đến điều khiển được.** Bản Release đặt MainLauncher ở [SMAPIActivity](../../launcher/Launcher/Game/SMAPIActivity.cs#L30). OnCreate, Activity, Java, GL và callback vẽ cần Android. Desktop chỉ chạy được từng phần dưới đây. Không cộng các bảng để ra tổng, không suy ra tỷ lệ cải thiện trên điện thoại.

## 1. Mở game khi chưa có cache DLL

[AssemblyLoader.Load](../../smapi/src/SMAPI/Framework/ModLoading/AssemblyLoader.cs#L165) duyệt các assembly tham chiếu, phân tích và sửa IL bằng Cecil khi không dùng được cache. Dùng 54 EntryDll của build/staging/Mods, cùng đường dẫn, thứ tự theo tên đường dẫn, một process mỗi lượt. Đo từ trước khi chạy dotnet đến khi thoát, gồm cả giải nén và xác minh ở phương án thử. Luân phiên thứ tự theo cặp lượt. Đơn vị ms.

| Trạng thái | 1 | 2 | 3 | 4 | 5 | Trung vị |
|---|---:|---:|---:|---:|---:|---:|
| Cache trống | 4228 | 3829 | 3779 | 3758 | 3951 | 3829 |
| Có sẵn 54/54 | 152 | 154 | 148 | 151 | 149 | 151 |
| Cache trống, bung gói đã tạo trước | 201 | 204 | 212 | 205 | 209 | 205 |

**Giảm 3,624 s trong bài thử cache trống.** Gói ZIP 3.646.548 byte được tạo từ lần chạy tốt trên cùng máy. Dùng SHA-256 đối chiếu từng file giải nén và DLL đầu vào với danh sách lập trước. Cả 5 lượt đều trúng 54/54. Mở lại với cache hợp lệ đã nhanh hơn bung gói. Không áp dụng cách này cho mọi lần mở.

Giới hạn của thử nghiệm là thay đường dẫn Android bằng thư mục cục bộ trên bản sao SMAPI, dùng monitor giả, assumeCompatible bật và không có callback sửa riêng của AndroidModFixManager. Không gọi Mod.Entry, GetApi, Harmony của các mod hoặc GameLaunched. Bài thử đầu chỉ tính bên trong loader cho kết quả 4016/105 ms khi trượt/trúng cache. Bảng trên là loạt chạy mới, cùng đồng hồ ngoài process cho cả ba nhánh.

**Đề xuất cho cài mới hoặc cache mất.** Tạo sẵn kết quả rewrite ở bước đóng gói, chỉ với mod đã xác nhận có đầu ra tương đương sau mọi callback. [Metadata hiện dùng đường dẫn tuyệt đối](../../smapi/src/SMAPI/Framework/ModLoading/AssemblyLoader.cs#L506), không thể chép nguyên gói thử sang thiết bị khác. Dùng đường dẫn tương đối, kiểm chữ ký và hash đầy đủ của nguồn, dependency, bộ sửa, game và đầu ra. Giữ cảnh báo, thứ tự và fallback gốc. Nếu log hiện tại đã hit gần hết thì bỏ hướng này cho vấn đề mở lại.

### Phần launcher đã đo

Đọc APK arm64 09cf1d3b-5db4005a-0d6447, 17.413 file trong index. Chạy RuntimeStore.BeginLaunch, ContentUpdateStore.Recover và kiểm tra index. Lần đầu thêm giải nén smapi.zip, game-assemblies.zip qua .NET và [PrepareBaseline](../../launcher/Launcher/Bundle/ContentUpdateStore.cs#L42) vào thư mục tạm.

- Lần đầu mất 294, 294, 295, 300, 297 ms. Mở lại mất 124, 121, 120, 118, 120 ms.
- Không bao gồm Android AssetManager, tạo Activity, game rewrite, Harmony, khởi tạo SMAPI hay cập nhật đang chờ. Chưa có cơ sở ưu tiên sửa index hoặc giải nén.

## 2. Save 440 location

Đọc file build/android-qa/emulator-test-save.xml, SHA-256 81177d8d5b2fd5882991e17cc36f71e2bc3916922464f03befacf044a51a265c. Mỗi process tạo SaveGameSerializer rồi đọc hai lần. Tính tổng thời gian khởi tạo và đọc lần đầu theo từng lượt trước khi lấy trung vị. Đơn vị ms.

| Phương án | 1 | 2 | 3 | 4 | 5 | Trung vị |
|---|---:|---:|---:|---:|---:|---:|
| Hook SpaceCore, tạo và đọc lần đầu | 3842 | 4088 | 3658 | 3694 | 3694 | 3694 |
| Bản thử, tạo và đọc lần đầu | 1490 | 1342 | 1451 | 1364 | 1350 | 1364 |
| Hook SpaceCore, đọc lần hai | 791 | 800 | 787 | 813 | 784 | 791 |
| Bản thử, đọc lần hai | 631 | 582 | 641 | 560 | 567 | 582 |

**Giảm 2,330 s ở lần đầu.** Riêng phần đọc sau constructor giảm từ 2927 xuống 1364 ms. Cấp phát managed cho constructor và lần đọc đầu khoảng 658 xuống 198 MiB, không phải RAM đỉnh. Không ưu tiên lần đọc thứ hai.

- Nhánh gốc dùng [Before_GetSerializer](../../mods-src/StardewValleyMods-Android/framework/SpaceCore/Patches/SaveGamePatcher.cs#L191) và SerializerManager trong DLL SpaceCore đã rewrite, không đăng ký thêm kiểu mod. Mô phỏng [nhánh không có mod node](../../mods-src/StardewValleyMods-Android/framework/SpaceCore/Patches/SaveGamePatcher.cs#L504) bằng cùng SaveGameSerializer, XmlReaderSettings và đếm OnUnknownElement. Không chạy toàn bộ DeserializeProxy.
- Bản thử dùng serializer sinh sẵn cho dữ liệu lồng nhau, gọi constructor XmlSerializer không tham số cho XmlSerializer1 và dùng lại reader theo từng XmlReader với stack cho đệ quy. Trong hai lượt đọc có 47.362 lần gọi và 4 lần tạo reader loại này. Vector2 dùng reader riêng. Constructor từ 775 ms xuống dưới 1 ms theo độ phân giải phép đo.
- **Điểm dễ kết luận sai.** Hook SpaceCore thay đường đọc lồng nhau bằng serializer động. Thử chỉ gắn pool với hook bật cho 0 lần vào pool. Chi phí khởi tạo 1.845 tên XML lặp lại thuộc đường vanilla. So với vanilla thuần sẽ phóng đại lợi ích. Bảng đo cả nhóm thay đổi, không gán mức giảm cho riêng pool.
- Dùng Harmony trong process thử để bỏ các thao tác cần texture, dữ liệu game, UI và thế giới đang chạy. Xem danh sách trong build/lat/Program.cs và skip. Thời gian chuẩn bị harness và gắn patch nằm ngoài đồng hồ. Mỗi lượt đủ 440 location và thấy 9 phần tử lạ. Hai lượt kiểm tra riêng ghi XML vào luồng băm. SHA-256 giữa hai nhánh khớp theo từng lần đọc (F058C4B3… và 0A48EC2E…). Hai lần đọc cùng process cho hash khác nhau ở cả hai nhánh. Đây là kiểm tra hồi quy giới hạn, chưa chứng minh giữ được custom property vì callback thử chỉ đếm.

**Đề xuất.** Chỉ dùng nhánh nhanh trong phạm vi đọc save tương thích, giữ handler SpaceCore, không thay toàn cục serializer ghi, không dùng chung reader giữa luồng hay save. Khi không biết kiểu, có mod node hoặc cần serializer riêng, dùng đường cũ ngay từ đầu. Kiểm tra save có custom property, save lỗi, backup, ghi lại và nạp lại trong game trước khi cân nhắc phát hành.

## 3. Khoảng chờ lớn vẫn chưa giải thích được

Log có sẵn ngày 12/12 ở build/android-qa/smapi-emulator.log thuộc bản cũ. Chỉ dùng để xếp thứ tự điều tra. Ba process 2856, 4815, 5256 có dữ liệu và cache khác nhau.

| Khoảng thời gian (s) | 2856 | 4815 | 5256 |
|---|---:|---:|---:|
| Loading mods đến Launching mods | 1,778 | 4,557 | 11,142 |
| Launching mods đến Mods loaded and ready | 5,384 | 8,682 | 5,234 |
| Mods ready đến kết thúc nhóm cue | 8,197 | 16,834 | 7,702 |
| Load_ReadSave | 5,644 | 4,184 | 3,681 |
| Load_LoadForNewGame | 17,855 | 3,166 | 20,385 |
| Load_Locations | 1,408 | 1,432 | 2,885 |

1. **Save.** Trong process 5256, 556 log Content Patcher loaded asset thuộc Maps/ trải từ 10:29:42.491 đến 10:30:02.502, gồm cả tilesheet. Chưa thể quy 20 giây cho parse map. 1.0.7 đã có XMAP và preload theo manifest. Tách thời gian chờ Lazy.Value, giải mã, CP edit, tạo location, GL và GC ở [FastMapCache](../../smapi/src/SMAPI/Mobile/Optimize/FastMapCache.cs#L65) và [AndroidSModHooks](../../smapi/src/SMAPI/Mobile/AndroidSModHooks.cs#L199). So manifest trống, đúng save và tắt preload. Nếu chờ map chiếm phần lớn, thử danh sách theo save được tạo sẵn từ trace, ưu tiên map chặn lâu, giới hạn RAM. Theo dõi cả ReadSave để bắt tranh CPU.
2. **Mở lại.** Hai process đầu có 51 hit cache DLL nhưng vẫn mất nhiều giây sau đó. Đo từng Entry, GetApi, Harmony và thời gian chờ worker trong [SCore](../../smapi/src/SMAPI/Framework/SCore.cs), từng pack tại PrepareRootPatches và commit trong [ScreenManager](../../mods-src/ContentPatcher/ContentPatcher/Framework/ScreenManager.cs#L364). Chỉ hoãn tác vụ không cần trước Home khi có số liệu theo mod. Nhóm cue kết thúc muộn không đồng nghĩa toàn bộ khoảng đó do audio.
3. **Chỉ tiêu quyết định.** Tính từ icon đến khung Home đã bỏ overlay và nhận Load, rồi Load đến danh sách, chọn slot đến khung đầu tiên phản ánh di chuyển. Tách cài mới, mở lại, đọc lại. Không tính cải thiện nếu chi phí bị đẩy sang bước kế tiếp. Hai thử nghiệm trên chưa chứng minh giảm đáng kể tổng 1–2 phút.

## Chạy lại tại workspace đã đo

Các harness, DLL sao chép và log nằm trong build cục bộ, không vào Git. Chạy lần lượt tại gốc repo với đúng bộ dữ liệu trên. Không dùng APK hay dữ liệu đầu vào không tin cậy.

```sh
(cd build/lat-launch && dotnet build -c Release && bash bench.sh)
(cd build/boot && python3 compare.py)
(cd build/lat && bash final.sh)
```

Log tương ứng là build/lat-launch/results, build/boot/compare.log và build/lat/final.log. Bỏ các lượt verify khi tính thời gian vì chúng bao gồm ghi XML.
