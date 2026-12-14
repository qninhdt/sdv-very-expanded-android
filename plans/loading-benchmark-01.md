# Đợt 1 · Đọc save và phân tích loading trên desktop

14/12/2026 · Linux x64, i5-11400H, .NET 11 Release, TieredPGO tắt. Đối chứng SpaceCore tại 06d891c3. [Kế hoạch](loading-optimization.md) · [Mã đo](../tools/loading-bench/Program.cs) · [Dữ liệu từng lượt](loading-benchmark-01.csv)

**Kết quả chính** — Phần XML của một nhân vật rồi save 440 location giảm 2,799 giây, tương đương 66,6%. Chưa đo được icon → Home hoặc chọn slot → điều khiển trên desktop. Android Activity, Java, GL, input, các callback mod và dựng thế giới chưa được chạy đầy đủ. Chưa có cơ sở kết luận đã giảm 10 giây trên toàn hành trình.

## A/B trên DLL SpaceCore build từ mã nguồn

5 cặp mỗi kịch bản, đảo thứ tự giữa các cặp, 20 process độc lập thành công. Mỗi process đọc cùng save hai lần. Đơn vị là ms, số giữa là trung vị. Các lượt ghi và kiểm tra dữ liệu chạy riêng.

| Phần đã đo | Gốc | Mới | Giảm |
|---|---:|---:|---:|
| Đọc XML Farmer của một slot | 1294 | 148 | 1146 |
| Đọc XML SaveGame sau Farmer | 2901 | 1238 | 1663 |
| Tổng hai bước trong từng process | 4203 | 1404 | 2799 |
| Đọc thẳng SaveGame khi chưa đọc Farmer | 3714 | 1397 | 2317 |
| Đọc lại trong kịch bản đọc thẳng | 787 | 568 | 219 |

Tổng hai bước dao động 4179–4295 và 1360–1464 ms. Chênh theo cặp 2891, 2835, 2715, 2821, 2821 ms. Đọc thẳng giảm 2204, 2483, 2305, 2334, 2369 ms. Hai kịch bản thay thế nhau. Không cộng mức giảm.

| Đến hết lần đọc SaveGame đầu | Cấp phát trong bước SaveGame, MiB | GC gen 0/1/2 | Peak working set process, MiB |
|---|---:|---:|---:|
| Sau Farmer, gốc | 517 | 91/31/4 | 345 |
| Sau Farmer, mới | 216 | 39/22/3 | 309 |
| Trực tiếp, gốc | 659 | 117/38/7 | 303 |
| Trực tiếp, mới | 217 | 40/22/4 | 269 |

Đã chạy DeserializeProxy và Before_GetSerializer qua SpaceCore, có đăng ký SetPieceNetData. Dùng nhánh đường dẫn SaveGameInfo trong thư mục tạm để tránh truy cập thư mục Android. Mẫu Farmer lấy từ player trong save, tạo trước khi tính giờ. Đây là chi phí giải mã, chưa gồm quét slot hay chuyển màn. Dùng game DLL Android với [các hàm phụ thuộc world và graphics được thay tạm](../tools/loading-bench/skip) và các stub trong Program.cs. Không chạy toàn bộ modpack hoặc rewrite mod trên thiết bị.

## Thay đổi và đánh đổi

[SaveReadSerializer](../mods-src/StardewValleyMods-Android/framework/SpaceCore/Framework/SaveReadSerializer.cs) gọi trực tiếp reader sinh sẵn cho SaveGame, Farmer và 9 kiểu lồng nhau. Cách này bỏ việc tạo serializer động thừa ở constructor và tái sử dụng reader theo độ sâu đệ quy trên đúng luồng XML. Không thay constructor của game bằng Harmony. Khi game cache serializer trong trường tĩnh, lần ghi hoặc đọc stream khác vẫn chuyển về serializer đầy đủ của SpaceCore. [SaveGamePatcher](../mods-src/StardewValleyMods-Android/framework/SpaceCore/Patches/SaveGamePatcher.cs) giữ nhánh DOM khi có mod node và chuẩn bị writer đã dùng trong tác vụ nền sau SaveLoaded 5 giây.

**Chi phí ghi có tăng.** Mỗi dòng dưới đây là một cặp kiểm tra riêng với kiểu mod thử, chưa đủ mẫu để coi là trung vị. Ghi vào bộ nhớ, chưa gồm I/O, QuickSave hay backup.

| Kiểm tra | Gốc, ms | Mới, ms |
|---|---:|---:|
| Ghi ngay sau đọc, chưa chuẩn bị | 1121 | 2057 |
| Chuẩn bị writer, tính riêng sau khi gọi tác vụ | 668 | 1288 |
| Ghi lần đầu sau khi tác vụ hoàn tất | 380 | 653 |
| Ghi lần hai sau khi tác vụ hoàn tất | 193 | 308 |

Một phần chi phí tạo serializer đã chuyển sang sau khi vào game. Cần kiểm tra giật khung hình khi tác vụ chạy và trường hợp QuickSave xảy ra trước hoặc trong lúc chuẩn bị. Chưa phê duyệt phát hành.

Bốn lượt kiểm tra gốc/mới, ghi ngay/sau chuẩn bị đều qua. XML ghi lại khớp SHA-256 giữa hai bản ở từng lượt. Hash khác giữa lần đọc 1 và 2 trong cùng bản vì thứ tự dictionary, ví dụ bundles. Khi sắp xếp item theo key trên hai bản XML đối chứng, toàn bộ XML trùng nhau. Đã nạp lại XML, kiểm tra số location và tên, thử lỗi XML rồi đọc tiếp, callback BenchmarkValue=42 đúng một lần và khôi phục Item thử có Score=37 qua file JSON phụ. Cùng 9 tên phần tử lạ trên mẫu lớn. Chưa có đủ setter thực từ các mod để xác minh giá trị cả 9 trường, chưa test save thật có nhiều kiểu mod, backup hoặc rollback. Các tên ReadNNN phụ thuộc phiên bản game. Khi nâng game phải đối chiếu lại các method sinh sẵn.

## Home và dựng thế giới

- Chạy lại phép đo launcher trước thay đổi cho 17.413 file, trung vị 288 ms lần đầu và 122 ms lần sau. Bài đo 54 DLL khi mở lại có cache mất 153 ms, khi cache trống 4073 ms. Seed desktop 210 ms vẫn thiếu kiểm tra tương thích và callback Android. Không đưa seed vào production. [Các giới hạn của bài đo cũ](ingame-perf-optimization/09-desktop-loading.md) vẫn áp dụng.
- Dùng log lịch sử để lấy thứ tự yêu cầu ở lần Load_LoadForNewGame cuối, không chạy giả lập. Ghép được 162/556 dòng theo tên file duy nhất có XMAP trong APK 1.0.7. Tên asset có thể khác file CP thực chọn. Đọc ZIP, giải nén, giải mã và giữ 1208 layer trên desktop mất 747, 747, 748, 753, 763 ms, cấp phát 402 MiB. Không ngoại suy cho cả world. Chưa có bằng chứng để đổi số worker hoặc preload toàn kho.
- Launcher ghi thời gian từ OnCreate qua provision, GameCloner, Harmony, PrepareAndroid và LaunchIfReady. SMAPI với marker enable-load-profile ghi chi phí mở và giải nén XMAP, decode, fallback, preload đã sẵn sàng hay phải đợi, số mục còn lại khi hủy, worker chờ main thread, hàng đợi MonoGame và khoảng frame chỉ bị callback audio chặn. Các khoảng có thể chồng nhau. CP bật verbose ghi 10 nhóm patch tốn nhiều thời gian nhất cùng nhóm kết thúc cuối. Đây là mốc chẩn đoán, chưa chứng minh giảm thời gian boot.
- Tiếp theo cần trace thật để tách CP edit, tạo location, chờ GL và GC, đồng thời đo thời gian khởi động khi đã có cache. Chưa có manifest đủ để tái hiện toàn bộ W0. Không thay đổi thứ tự mod, audio hay preload khi chưa xác định bước chặn.

## Chạy lại

Cần output SMAPI Android Release, launcher Release arm64 đã tạo thư mục obj có DLL Android và hai SpaceCore.dll build theo tools/build-mods.sh. Sao lưu riêng DLL gốc trước khi build bản mới. Không đưa save, APK hay DLL vào Git. Tại workspace đã đo, dùng các lệnh sau từ gốc repo.

```sh
bash tools/loading-bench/run.sh build/lat/base.dll \
  mods-src/StardewValleyMods-Android/framework/SpaceCore/bin/Release/SpaceCore.dll \
  build/android-qa/emulator-test-save.xml
for i in {1..5}; do
  DOTNET_TieredPGO=0 dotnet tools/loading-bench/bin/Release/net11.0/bench.dll \
    maps dist/*1.0.7*arm64.apk build/android-qa/smapi-emulator.log
done
```

Log cục bộ nằm ở build/lat/final-pairs.log, build/lat/maps.log, build/boot/before.log và build/lat-launch/before.log. SHA-256 tại thời điểm đo trước khi bổ sung các mốc audio và main thread cuối cùng trong SMAPI.

```text
SpaceCore-base e2c41afa5ca13cab0063c790155438e7a7ebcced494162f92db14942a39818a2
SpaceCore-after fd0fd9dce5ca4d57c2b7520b6fdbaf6b4258e83c8992dd61e73280aa99bba77e
save 81177d8d5b2fd5882991e17cc36f71e2bc3916922464f03befacf044a51a265c
game 498a7f316c6cec8f0f89e8b91e99b810849614f03ea9c536f3e58b82a9a7c8a8
SMAPI a07fefffef00c5e944503b58af2114d196dc318fefa4df3a692f605761cb9d01
APK fe757e9128ecd8dd6b7a005caf37df86890a98fc7b30f80dbab5d75baa4fabbc
```
