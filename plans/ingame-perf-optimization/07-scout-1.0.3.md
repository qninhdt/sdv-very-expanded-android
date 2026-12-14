# Khảo sát FPS và thời gian tải SVVE 1.0.3 ngày 13/12/2026

APK arm64 6a5ffaa2-a283df68-0d6447. Không sửa game. Chạy lại vòng đầu trong workspace có thư mục build từ thư mục gốc bằng `bash build/android-qa/scout-1213/run.sh` với APK, game-sdk và staging cùng bản. Script dùng thư mục tạm độc lập. Kết quả cục bộ trong benchmark.log và scan.log, lần lặp trong repeat.log. Số đo vòng hai lưu riêng trong loading.log cùng thư mục. Các file build không được Git theo dõi.

**Ưu tiên hiện tại** — [Giảm thời gian từ thao tác đến khi chơi được](./08-latency.md). Các đề xuất chưa triển khai.

## Phạm vi đo

Máy i5-11400H, .NET 11 Release x64, TieredPGO tắt. Mỗi phép đo chạy làm nóng 2 lần rồi lấy trung vị 11 lần. Dùng DLL đã build với dữ liệu lấy từ APK. Bộ nạp desktop trỏ tham chiếu xTile của TMXTile tới xTile trong game-sdk. Số MiB là cấp phát trên luồng đo, không phải RAM đỉnh. Không đo Android, GPU, tổng thời gian tải hay ANR.

| Phép đo độc lập | Lần 1 | Lần 2 | Cấp phát lần 1 |
|---|---:|---:|---:|
| 1.703 cấu hình JSON trong RAM | 170,50 ms | 149,36 ms | 152,31 MiB |
| Cùng cấu hình giải mã cpbin trong RAM | 67,96 ms | 58,37 ms | 126,54 MiB |
| 29 TMX trong RAM | 148,57 ms | 145,30 ms | 103,28 MiB |
| Cùng bản đồ đọc xmap trên đĩa đã làm nóng | 51,85 ms | 50,97 ms | 48,39 MiB |
| 362 bản dịch từ stream trong RAM | 114,79 ms | 110,99 ms | 68,73 MiB |
| 362 bản dịch từ file đã làm nóng | 107,66 ms | 111,03 ms | 87,79 MiB |

Mẫu CP gồm 68 content.json và các JSON có chuỗi "Changes" đọc được. Bỏ 4 lỗi JsonReaderException. Không phải mọi file đều kích hoạt trong một save. Đo giải mã riêng, chưa tính tạo cache, đọc archive, áp dụng patch hay kiểm chứng tương đương tất cả trường. Chọn mỗi bản đồ thứ 40 sau khi sắp tên TMX. Hai đường đọc bản dịch cho cùng 173.312 khóa và giá trị, chưa có lý do ưu tiên đổi đường đọc này.

## Kết quả vòng đầu

1. **FPS** — WorldRenderOptimizer.cs dòng 428 kiểm tra sự tồn tại của @Flip hoặc @Rotation. Trên 1.143 TMX đọc được, 3.350.018 ô khác null đều có thuộc tính, chỉ 19.650 ô cần biến đổi theo quy tắc SDisplayDevice.cs dòng 44–58. 5 TMX của GI Extra Locations không đọc được trong harness. Đây là phân bố dữ liệu, không phải tần suất xuất hiện trên màn hình. Trên mẫu 9.000 ô x 100 lượt, kiểm tra khóa tốn 16,95 ms, đọc và phân tích hai giá trị tốn 51,97 ms, đọc cờ tính trước tốn 0,37 ms. Chưa tính cập nhật cache, DrawTile, Harmony hay GPU. Đề xuất lưu cờ khi dựng lại hàng, xử lý thay đổi thuộc tính tại chỗ và tile động, giữ nhánh gốc cho tile biến đổi, lọc phản chiếu và trường hợp chưa chắc chắn. Kiểm tra ảnh so sánh map lật, xoay, nước và placement.
2. **Vào menu** — ContentConfigBinaryCache.cs dòng 144–149 trả về khi FileInfo.Exists sai, trước cả đếm cache miss. Cả 68 content.json của CP trong layout APK là streamed. Dùng định danh nội dung đang hoạt động và phiên bản định dạng làm khóa, vẫn ưu tiên file ghi đè. Đếm riêng bypass, hit và miss. Đối chiếu nội dung sau giải mã, cập nhật gói và rollback. ContentPatcherAnimationsOptimizer.cs dòng 445 cũng dùng File.Exists nên có thể bỏ qua Animated Clothes.
3. **Tải save** — FastMapCache.cs dòng 126–132 chỉ tìm trên đĩa khi chưa có manifest. Layout có 1.584/1.585 map streamed. SCore.cs dòng 802 gọi bước liệt kê trước khi trả khung hình menu. Dời cả bước tìm kiếm sang nền và ưu tiên danh sách map thực sự dùng, giới hạn bộ nhớ. Không tải sẵn toàn bộ. Với manifest cũ, xác thực lại khóa theo nội dung hiện tại trước khi đọc hoặc ghi. Tránh hai luồng cùng parse một map.
4. **Khựng hình** — RenderTargetOptimizer.cs dòng 226–244 trả về lớp thế giới sau mỗi lượt UI. So với bd571b42, kiểm tra số lần đổi render target ở HUD, dialogue và menu trống. Chỉ gộp khi chứng minh không xen lệnh vẽ thế giới hoặc hook mod. Không khôi phục gộp toàn bộ. Các vòng loader có ngân sách 100–150 ms, một tác vụ đồng bộ có thể vượt mức này. Cần trace luồng UI và GL trước khi kết luận nguyên nhân ANR.

## Đo đối chứng trên điện thoại khi triển khai

Mốc cũ trong [dữ liệu đo trên thiết bị](./01-profiling-plan-and-data.md) mục 7 trên Redmi Note 13 Pro+ là 28 giây SMAPI tới menu, 23 giây vào save, 59,6 FPS Farm và 60,1 FPS Town. Gói hiện tại khác bản đo đó.

Giữ cùng thiết bị, save, thời tiết, nhiệt độ và zoom. So sánh bản hiện tại với từng thay đổi riêng. Dùng enable-load-profile và perf_profile có sẵn. Đo 5 lượt có cache và 5 lượt cache lạnh trên dữ liệu thử nghiệm riêng. Tách mở app tới menu tương tác được và chọn save tới điều khiển được. Ghi trung vị, tối đa, Mod.Entry, CP tick 1, cache bypass, PreloadHits, Misses và RAM đỉnh. Đo 3 lượt 30 giây tại Farm và Town ở 1x và 0,67x, thêm mưa, zoom và warp. So sánh p50/p95/p99 thời gian khung, tỷ lệ trên 33,3 ms, DrawTile, đổi render target, GC và tốc độ tick. Kiểm tra thêm khi tắt profiler.

<a id="loading"></a>
## Vòng hai — Giảm thời gian chờ

Đo từ khi bấm Play đến khi menu nhận thao tác, từ lúc chọn save đến khi điều khiển được nhân vật, và từ khi yêu cầu warp đến khi bản đồ mới nhận thao tác. Ghi riêng lúc hiện khung hình đầu và thời gian chờ sau đó. Không cộng thời gian các luồng chạy song song. Không tính việc chuyển công việc sang khung hình đầu trong game là cải thiện nếu tổng thời gian chờ giữ nguyên.

| Ưu tiên | Việc cần làm sau khảo sát | Chỉ số quyết định |
|---|---|---|
| P0 | Phân biệt cài mới, cập nhật, mở lại game, tải lại save trong cùng phiên | Thời gian từng chặng, cache thực sự dùng được, thời gian luồng chính chờ |
| P0 | Khôi phục cache CP và trọng số Include cho file trong APK | Tick đầu CP, số bypass, thời gian worker cuối, số patch và thứ tự áp dụng |
| P0 | Sửa danh sách tải trước, xác thực khóa, loại parse trùng | Thời gian Load_LoadForNewGame, số map dùng được trước khi cần, RAM đỉnh |
| P1 | Tách chờ âm thanh khỏi menu nếu đo thấy chặn, rà Mod.Entry tốn nhất | Thời gian game thực sự ngừng cập nhật, cue chưa sẵn sàng, lỗi âm thanh |
| P1 | Giảm tải tilesheet không dùng khi warp và đo invalidation CP | Warp lần đầu và quay lại, p95, số decode/upload, khựng sau khi đi tiếp |
| P1 | Đo chi phí dựng đối tượng save và thuộc tính tile mặc định | Thời gian deserialize, cấp phát, pause GC và tính toàn vẹn save |
| P2 | Đọc save theo luồng, giảm đọc lặp chỉ mục nếu đáng kể | RAM đỉnh và thời gian từ Play, tách chi phí trước SMAPI |

### Mở game lần đầu và mở lại

- [LauncherActivity](../../launcher/Launcher/UI/LauncherActivity.cs#L474) chạy provisioning rồi [GameCloner](../../launcher/Launcher/UI/GameCloner.cs#L16) trước SMAPIActivity. Sao chép và patch DLL chỉ xảy ra khi cần setup. Tách kiểm thử cài mới, đổi build code nhưng nội dung giữ nguyên, cập nhật nội dung và mở lại. Không quy toàn bộ chi phí setup cho mỗi lần Play.
- [ContentUpdateStore](../../launcher/Launcher/Bundle/ContentUpdateStore.cs#L65) gọi File.Exists trước khi phân loại streamed lúc đặt bộ nội dung gốc. APK có 16.595 đường dẫn streamed khớp index. Với cài sạch, đo số lần kiểm tra file vắng mặt. Chỉ bỏ qua nếu bảo đảm thư mục mới trống. Khi nâng cấp vẫn cần dọn file cũ và giữ cơ chế rollback.
- [ApkContent](../../smapi/src/SMAPI/Mobile/ApkContent.cs#L19) đọc index và layout khi khởi tạo lần đầu. Thử giải mã hai JSON trong RAM bằng ContentLayout và tạo dictionary tra cứu đường dẫn không phân biệt hoa thường theo OrdinalIgnoreCase mất **48,24 và 47,35 ms**, cấp phát **21,56 MiB** mỗi lần. Phép đo dùng index gốc trong APK thay cho index đã cài. Không bao gồm I/O Android. Đo theo process trước khi cân nhắc tái sử dụng, không dùng lại bảng cũ sau ApplyPending.
- [ScreenManager](../../mods-src/ContentPatcher/ContentPatcher/Framework/ScreenManager.cs#L392) cho Include trọng số mặc định 500 khi FileInfo.Exists sai. Trong 68 file gốc có 535 Include cấp đầu, 6 dùng token, **529 đường dẫn tĩnh đều streamed**. Kích thước nhỏ nhất / trung vị / lớn nhất là **196 / 4.532 / 251.077 byte** theo file đầu tiên. Các tác vụ lớn có thể bị xếp cuối. Dùng metadata của cùng nguồn đã xác thực cho cache và lịch tải. Chỉ đổi thứ tự chuẩn bị song song, giữ nguyên CommitParallelBatch. Đo thời gian chờ worker cuối vì dung lượng chưa phản ánh độ sâu Include. Không coi 529 là số patch chắc chắn kích hoạt.
- Khi kiểm tra [ContentConfigBinaryCache](../../mods-src/ContentPatcher/ContentPatcher/Framework/ContentConfigBinaryCache.cs#L144), tách lần đầu chưa có archive khỏi lần mở lại. Nếu lần đầu vẫn tốn nhiều thời gian, thử tạo sẵn archive cho nội dung bất biến khi đóng gói. Khóa theo phiên bản serializer, mod, đường dẫn và hash. Khi không khớp hoặc archive lỗi, đọc JSON gốc. Chỉ làm sau khi so sánh mô hình giải mã, thứ tự patch và cấu hình mod.
- [CustomAudioCueModificationManager.OnGameUpdating](../../smapi/src/SMAPI/Mobile/Audio/CustomAudioCueModificationManager.cs#L125) trả true khi còn cue chưa xử lý xong. [SCore](../../smapi/src/SMAPI/Framework/SCore.cs#L696) bỏ qua update thường trong trường hợp này. Log điện thoại ngày 09/12 ghi 120 cue trong 2.221,8 ms. Đây là thời gian của nhóm tác vụ, chưa xác định phần chặn menu. Đo khoảng trùng với CP và các lần skip chỉ do audio. Nhạc OGG streamed đã đọc header. Nếu còn chờ dài, ưu tiên âm thanh menu, chỉ hoãn cue có thể đăng ký an toàn trước lần phát đầu.
- [AndroidModLoaderManager](../../smapi/src/SMAPI/Mobile/AndroidModLoaderManager.cs) gọi Entry đồng bộ và luồng nạp đợi từng tác vụ. Wave 5 từng ghi 9,456 giây cho 51 mod. Lấy top 15 bằng DeepLoadProfiler trên bản hiện tại, phân tách Harmony, đọc cấu hình và chờ hàng đợi. Không chạy song song Entry tùy ý vì thứ tự đăng ký event và API phụ thuộc mod.

### Tải save

1. **Vòng đời tải trước.** [FastMapCache](../../smapi/src/SMAPI/Mobile/Optimize/FastMapCache.cs#L83) dùng một cờ chung. Nếu lần gọi ở menu đã đặt cờ với lowPriority, lần gọi Load_ReadSave không tăng số worker kể cả khi việc trước đã xong. Manifest chỉ ghi map trong Load_LoadForNewGame rồi hủy và xóa phần còn lại. Đo số map bắt đầu, hoàn thành, được dùng, bị bỏ và được yêu cầu lần đầu trong Load_Locations. PreloadHits đã nằm trong CacheHits. Tính hit đĩa bằng hiệu hai số này.
2. **Trùng việc và cache cũ.** Khi một map đang parse, LoadMap có thể tự parse tiếp nếu chưa có kết quả. Manifest lưu đường dẫn cache cũ. Nếu nguồn đổi và file cache cũ mất, worker có thể ghi dữ liệu mới dưới khóa cũ. Xác thực lại nguồn trước khi xếp lịch. Dùng chung công việc đọc dữ liệu bất biến, mỗi lần dùng cần đối tượng Map riêng. Kiểm tra khi đổi save, quay về menu giữa chừng, cập nhật và rollback. Tránh chờ worker đang cần chính luồng GL.
3. **Chi phí của tile mặc định.** [FastMapCache](../../smapi/src/SMAPI/Mobile/Optimize/FastMapCache.cs#L444) chỉ dùng dạng đơn giản khi không có thuộc tính. Trong 29 map vòng đầu, 56.161/56.532 static tile chỉ chứa hai thuộc tính xoay/lật bằng 0. Trên bản sao trong thư mục tạm, thử bỏ hai thuộc tính này để đo chi phí. Kích thước xmap giảm từ 3.602.382 xuống 2.310.519 byte. Đọc bằng ReadMapFast trên đĩa đã làm nóng cho kết quả sau.

| Thử nghiệm 29 map | Trung vị lượt 1 | Trung vị lượt 2 | Cấp phát |
|---|---:|---:|---:|
| Cache gốc | 61,40 ms | 57,84 ms | 48,39 MiB |
| Mẫu đối chứng lược bỏ thuộc tính | 43,31 ms | 43,64 ms | 34,73 MiB |

Mẫu đối chứng thay đổi dữ liệu, chỉ dùng để khoanh vùng chi phí. Không xóa thuộc tính trong game vì mod có thể kiểm tra sự tồn tại hoặc sửa chúng. Thử mã hóa riêng cặp mặc định, khôi phục đúng kiểu và giá trị, đổi phiên bản cache. Đo lại sau khi khôi phục thuộc tính vì tạo lại dictionary có thể làm mất lợi ích RAM.

4. **Đọc XML và dựng thế giới.** Trong DLL game đi kèm, SaveGame.TryReadSaveFile đọc trọn file vào byte[] trước khi bọc MemoryStream. Trên fixture XML có sẵn 15.761.982 byte, quét cùng 1.900.647 node bằng XmlReader mất **47,80 ms / 15,15 MiB** với ReadAllBytes và **42,95 ms / 0,18 MiB** với FileStream tuần tự 64 KiB. Lợi ích chính trong mẫu là giảm cấp phát. Chưa đo dựng object, Netcode, tác vụ mod hay đọc flash Android. [SpaceCore](../../mods-src/StardewValleyMods-Android/framework/SpaceCore/Patches/SaveGamePatcher.cs#L482) đã có serializer biên dịch sẵn. Đo riêng nhánh này, nhánh thử lại, DOM khi có mod nodes và thời gian chờ serializer. Giữ nguyên khả năng seek, save nén, phục hồi bản cũ và QuickSave. Không ghi đè save thử nghiệm.
5. **Sau khi đọc XML.** Ghi riêng Load_Farmer, Load_Locations, các lần FlushDeferredTexturePropagations, SaveLoaded, DayStarted và tick đầu. Đo FTM theo số đối tượng sinh ra, với cùng seed và ngày. Tránh chuyển việc tạo đối tượng gameplay sang sau khi người chơi được phép di chuyển.

### Chuyển bản đồ

- Trong DLL game, sau resetForPlayerEntry, nhánh warp thường gọi Map.LoadTileSheets. xTile lặp toàn bộ danh sách và XnaDisplayDevice.LoadTileSheet gọi ContentManager.Load. [LazyTilesheetOptimizer](../../smapi/src/SMAPI/Mobile/Optimize/LazyTilesheetOptimizer.cs#L70) chỉ chặn trong phạm vi defer. Một lần gọi Load có thể đã trúng cache.
- Kiểm kê 1.143 TMX đọc được với TMXFormat(16,16,4,4), tính cả mọi frame của tile động. **6.196 lượt khai báo tilesheet, 4.688 được tile tham chiếu, 4.243 được tham chiếu trong vùng giữa 43 × 20 ô.** 544 map có ít nhất một sheet không được tham chiếu. Có 1.508 lượt khai báo dư, tương đương 24,3%. Đây là thống kê map gốc gồm cả mảnh patch, không phải số ảnh duy nhất hay phần trăm thời gian warp có thể tiết kiệm. 5 TMX lỗi trong harness có thông báo path1 null. Chưa kết luận chúng lỗi trong game.
- Thử ưu tiên sheet cần ở vị trí đến sau khi CP áp patch. Dùng cache đã có và cơ chế tải khi vẽ cho phần còn lại. Không quét toàn bản đồ ngay lúc warp. Đo riêng lần đầu, quay lại, bước đi sau warp, đổi mùa, đổi thời tiết, mỏ và sự kiện. Giữ đúng các hook mod và tránh texture trống.
- [TokenManager](../../mods-src/ContentPatcher/ContentPatcher/Framework/TokenManager.cs#L154) đã giới hạn token theo sự kiện. [PatchManager](../../mods-src/ContentPatcher/ContentPatcher/Framework/PatchManager.cs#L479) đã invalidate theo tập tên khi không verbose. Không lặp lại giải pháp cũ. Đếm texture thực sự reload, số manager đồng thời giữ một texture, lần đổi GL handle thất bại và lần CopyFromTexture. So sánh FarmHouse ↔ Farm, Farm ↔ Town và Town ↔ cửa hàng để tách ảnh hưởng IsOutdoors, phản chiếu và chi phí vào map lần đầu.

### Điều kiện nghiệm thu

Lặp lại ít nhất 20 warp mỗi tuyến và mỗi cấu hình, tách lần đầu. Ghi thời gian fade, resetForPlayerEntry, tải sheet, Player.Warped, frame đầu và 2 giây kế tiếp. Báo trung vị và p95. Đối chiếu với lượt tắt profiler. Với boot và save, giữ 5 lần mỗi trạng thái cache, công bố cả 5 kết quả. Chỉ nhận thay đổi khi chênh lệch vượt dao động giữa các lần chạy, không tăng thời gian chờ ở chặng kế tiếp và không làm sai dữ liệu, hình ảnh hoặc âm thanh. Chưa có số đo đầu cuối trên điện thoại cho 1.0.3.
