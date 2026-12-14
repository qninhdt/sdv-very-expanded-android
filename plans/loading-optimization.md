# Kế hoạch giảm thời gian mở SVVE và vào save

**Ngày 14/12/2026 · Mốc tham chiếu SVVE 1.0.7, commit 06d891c3 · Hoàn tất M0–M1 trên desktop (Wave 1–5), chờ xác nhận Android (M2–M3)**

**Đợt 1–5 (desktop)** · [Báo cáo Đợt 1 (P1.1 + mốc đo)](loading-benchmark-01.md) · [Báo cáo tổng hợp Đợt 1–5 (P0.1, P0.2, P1.1, P1.2 + Wave 5 Icon → Home)](loading-benchmark-02.md) · [CSV Đợt 2–5](loading-benchmark-02.csv). Đã implement và benchmark A/B 5 cặp trên desktop cho cả 5 wave (thêm Audio lazy/non-blocking, `.cpbin` v2 cho 68 CP pack streamed, song song `ReloadTranslations`, bỏ double invalidate `Data/Locations`, hoãn GMCM của CP sang sau Tick 2, buffered `LogFileManager`, và hoãn in-game optimizers trong `AndroidModFixManager`); chưa xác nhận T0–T7 trên thiết bị Android thật và chưa bật đóng gói seed P1.2 vào release APK.

Ưu tiên người chơi **mở lại game từ icon và vào save lần đầu trong phiên**. Họ đang chờ khoảng 1–2 phút theo phản ánh. Chưa có phép đo đầu cuối xác nhận con số này cho từng chặng. Mọi thay đổi phải chỉ ra người chơi bớt chờ bao lâu, kể cả thời gian phải trả ở chặng sau.

Giai đoạn hiện tại chỉ dùng desktop. Không chạy giả lập. Phần xác nhận trên Android là công việc sau này vì desktop không thực thi được vòng đời Activity, Java, GL và input của bản Release. Phạm vi kết thúc khi người chơi điều khiển được nhân vật. FPS ổn định, warp và tối ưu lúc build nằm ngoài phạm vi, trừ khi thay đổi lúc build trực tiếp giảm chờ khi chơi.

## 1. Quyết định ưu tiên

| Thứ tự | Câu hỏi cần trả lời | Bằng chứng hiện có | Quyết định |
|---|---|---|---|
| P0.1 | Trong lúc dựng thế giới, game đang làm gì hoặc đợi ai? | Load_LoadForNewGame từng mất 17,855 / 3,166 / 20,385 giây | Phân rã toàn bộ chặng, ưu tiên giải thích độ chênh giữa các lượt |
| P0.2 | Khi DLL đã có cache, đoạn nào còn chặn Home? | Hai phiên có 51 hit vẫn mất 5,384 và 8,682 giây từ Launching mods đến Mods ready | Đo Entry, Harmony, GetApi, GameLaunched, Content Patcher và thời gian chặn thực tế của audio |
| P1.1 | Có giảm được chi phí tạo serializer và đọc save mà giữ đủ dữ liệu mod? | Desktop giảm từ 3,694 xuống 1,364 giây trong thử nghiệm giới hạn | Mở rộng kiểm thử tương thích trước khi cân nhắc tích hợp |
| P1.2 | Có tránh rewrite DLL khi cài mới hoặc cache bị mất? | Desktop giảm từ 3,829 xuống 0,205 giây khi cache trống. Cache có sẵn chỉ mất 0,151 giây | Chỉ xét cho tình huống có nhiều cache miss |

Hai dòng P0 dùng [log cũ được tổng hợp trong báo cáo desktop](ingame-perf-optimization/09-desktop-loading.md). Ba process có bộ dữ liệu và trạng thái cache khác nhau. Khoảng cách giữa chúng chưa chứng minh tác dụng của một thay đổi cụ thể. Hai dòng P1 dùng trung vị 5 process desktop mới. Không cộng bốn dòng để dự báo tổng thời gian tiết kiệm.

**Ngưỡng đề xuất để xét kết quả** — Nhắm giảm ít nhất 20% và ít nhất 10 giây cho hành trình mở lại từ icon đến điều khiển được. Đây là mục tiêu để xét cả đợt tối ưu, chưa phải dự báo. Báo riêng kết quả từng chặng. Chỉ dành một đợt triển khai riêng cho giả thuyết có cơ hội giảm ít nhất 2 giây chờ thực. Nếu một thay đổi chỉ tiết kiệm vài trăm ms đến 1 giây, dừng hoặc giữ làm dữ liệu chẩn đoán. Không ưu tiên index launcher, cache DLL đã hit hay lần đọc XML thứ hai.

## 2. Đo đúng trải nghiệm

### Mốc bắt đầu và kết thúc

| Mốc | Sự kiện cần ghi | Dùng để tính |
|---|---|---|
| T0 | Hệ thống nhận thao tác mở icon. Khi tự động hóa, ghi riêng thời điểm phát lệnh launch và sai số so với chạm thật | Điểm đầu của toàn hành trình |
| T1 | Vào SMAPIActivity.OnCreate | T0 → T1 gồm tạo process và phần hệ thống trước callback |
| T2 | PrepareGame hoàn tất | T1 → T2 gồm UI đầu, kiểm tra cập nhật, chuẩn bị file và bootstrap |
| T3 | Khung Home đã vẽ, overlay biến mất, nút Load nhận thao tác | T0 → T3 là thời gian mở game gồm launcher |
| T4 | Game nhận thao tác Load tại Home | Bắt đầu chặng vào save |
| T5 | Danh sách đã vẽ và chọn được slot | T4 → T5 gồm chuyển màn, quét và đọc danh sách |
| T6 | Người chơi thả tay trên slot hợp lệ | Bắt đầu chặng tải slot, gồm đếm ngược và kiểm tra backup |
| T7 | Khung đầu phản ánh lệnh di chuyển hợp lệ sau khi tải | T6 → T7 là thời gian từ chọn save đến chơi được |

- **Thời gian vào save** bằng (T5 − T4) + (T7 − T6). Báo riêng cả hai số. **Tổng chờ** bằng (T3 − T0) cộng thời gian vào save trong cùng lượt. Trừ thời gian người dùng tự chọn hoặc đọc hộp thoại, giữ nguyên thời gian game khóa input.
- Tính trung vị sau khi tính tổng từng lượt. Dùng chung đồng hồ đơn điệu hoặc đồng bộ mốc giữa trace hệ thống và process. Nếu thiếu T0 hay T7, ghi rõ đoạn đo được. Không thay T0 bằng OnCreate.
- Release đặt MainLauncher ở [SMAPIActivity](../launcher/Launcher/Game/SMAPIActivity.cs#L30). Theo dõi cả PrepareGame, chờ Activity resumed và LaunchIfReady. Không lấy nút Play của launcher Debug làm điểm đầu.
- [BOOT_TO_TITLE và SAVE_LOAD_TO_FARMHOUSE](../smapi/src/SMAPI/Framework/SCore.cs#L800) là mốc trung gian. Kiểm tra bằng khung hình và input. Lệnh gọi trực tiếp SaveGame.Load bỏ qua UI. Xem [phân tích menu và bộ đếm](ingame-perf-optimization/08-latency.md) để tránh nhầm thời gian mô hình với số đo thật.

### Ma trận chạy

| Kịch bản | Trạng thái trước lượt chạy | Dùng để quyết định |
|---|---|---|
| A · Mở lại, ưu tiên cao nhất | Process mới, cài đặt ổn định, giữ cache DLL và manifest map đúng save | Mức cải thiện hằng ngày |
| B · Cài mới | Thư mục thử nghiệm mới, không có cache, cùng bản sao save | Chi phí provision, rewrite và lần đầu tạo manifest |
| C · Sau cập nhật | Bản cũ có cache, nâng lên bản thử với nội dung đã biết | Tính đúng của invalidation, cập nhật và rollback |
| D · Đọc lại | Trở về Home trong cùng process, chọn lại cùng save | Tách JIT, khởi tạo một lần và nguy cơ giữ bộ nhớ |
| E · Đổi save | Manifest của save khác, sau đó chọn save thử | Mức tải thừa, sai cache và ảnh hưởng của preload |

Giữ cố định cấu hình build, mod, ngôn ngữ, độ phân giải, save và thao tác. Chuẩn bị trạng thái trước từng lượt từ bản sao riêng, không xóa dữ liệu người dùng. Chạy xen kẽ A/B gốc và thử, đổi thứ tự giữa các cặp. Ít nhất 5 cặp cho mỗi kịch bản liên quan. Nếu kết quả gần ngưỡng hoặc đổi dấu giữa các lượt, tăng lên 10 cặp và điều tra nguyên nhân trước khi kết luận. Ghi từng lượt, trung vị, min–max, chênh lệch theo cặp, cấp phát, GC, RAM đỉnh và lỗi. Không suy p95 từ 5 mẫu.

## 3. Bước đầu trên desktop — tạo phép đo lặp lại được

- [ ] Chốt hash của APK, DLL game, SMAPI, mod, cấu hình và save. Dùng save 440 location trong [báo cáo gốc](ingame-perf-optimization/09-desktop-loading.md). Bổ sung save nhỏ, save có custom property và save có kiểu riêng của mod. Chỉ dùng bản sao.
- [ ] Chạy lại ba harness dưới đây trước khi sửa. Chuyển phần mã cần thiết từ build sang tools khi bắt đầu triển khai để tái lập được từ checkout sạch. Không đưa APK, DLL độc quyền, dữ liệu cá nhân hoặc save thật vào Git.
- [ ] Mở rộng [DeepLoadProfiler](../smapi/src/SMAPI/Mobile/Optimize/DeepLoadProfiler.cs) nếu đủ dùng. Ghi tên giai đoạn, thời điểm yêu cầu, bắt đầu, kết thúc, thread, tác vụ cha, mod hoặc pack, trạng thái cache, số byte và số lần gọi. Gom số liệu trong RAM, xuất sau khi đo. So profiler bật/tắt để lượng hóa overhead.
- [ ] Vẽ dòng thời gian theo thread. Tách thời gian xếp hàng, thực thi và chờ đồng bộ. Khi tác vụ chạy song song, chỉ tính phần thực sự giữ bước kế tiếp. Tách thời gian cha khỏi thời gian con để tránh cộng trùng.
- [ ] Xuất bảng 10 tác vụ chặn lâu nhất cho từng kịch bản. Ghi cả khoảng chưa gán được nguyên nhân. Nếu phần chưa giải thích lớn hơn ứng viên đứng đầu, ưu tiên bổ sung mốc tại khoảng trống đó.

Lệnh hiện dùng tại gốc workspace với bộ build cục bộ đã đo, chạy tuần tự vì thử nghiệm save dùng DLL SpaceCore trong cache của bài đo boot.

```sh
(cd build/lat-launch && dotnet build -c Release && bash bench.sh)
(cd build/boot && python3 compare.py)
(cd build/lat && bash final.sh)
```

Giữ log mới riêng với build/lat-launch/results, build/boot/compare.log và build/lat/final.log. Loại lượt verify có ghi XML khỏi thống kê tốc độ. Desktop chỉ báo thời gian của đoạn code đã thực thi. Với đoạn cần Android, ghi rõ phụ thuộc còn thiếu và chuẩn bị mốc đo cho giai đoạn sau.

## 4. P0.1 — Phân rã thời gian dựng thế giới

**Điểm vào** — [AndroidSModHooks](../smapi/src/SMAPI/Mobile/AndroidSModHooks.cs#L199), [FastMapCache](../smapi/src/SMAPI/Mobile/Optimize/FastMapCache.cs#L65), [codec XMAP](../smapi/src/SMAPI/Mobile/Optimize/FastMapCache.Codec.cs) và [ModContentManager](../smapi/src/SMAPI/Framework/ContentManagers/ModContentManager.cs).

### Thu thập bằng chứng

1. Ghi các lần chuyển bước của loader và thời gian từ worker hoàn thành đến lần MoveNext kế tiếp. Tách ReadSave, SaveParsed, LoadForNewGame, Farmer, BasicInfo, Locations, SaveLoaded, DayStarted và khung điều khiển đầu.
2. Với từng yêu cầu map, ghi nguồn XMAP đóng gói, cache đĩa hay fallback TMX/TBIN. Tách mở stream, giải nén, DecodeMap, chờ Lazy.Value, áp dụng patch, tạo location, tilesheet và chờ GL. Đếm số map yêu cầu, map độc nhất, preload dùng được trước hạn, preload đến muộn, bỏ phí và parse trùng.
3. Đối chiếu lần preload ưu tiên thấp ở Home với lần gọi tại ReadSave. Kiểm tra cờ PreloadStartedFlag và thời điểm hủy. Xác định có tác vụ nào chặn vì đang đợi đúng map mà worker chưa làm tới.
4. Tái hiện trên desktop theo thứ tự yêu cầu thực tế nếu có manifest hoặc trace đáng tin cậy. Log cũ có 556 dòng Maps/ gồm cả tilesheet. Không biến số dòng này thành 556 map hoặc lấy toàn bộ kho map làm đại diện cho save.

### Thử nghiệm và quyết định

| Thử nghiệm | Giữ cố định | Kết quả quyết định hướng đi |
|---|---|---|
| W0 · Hiện tại, tắt preload, manifest trống, đúng save, sai save | Cùng chuỗi yêu cầu và nội dung map | Nếu tắt preload nhanh hơn, đo tranh CPU với XML, GC và tải thừa trước khi thêm worker |
| W1 · Ưu tiên theo lần dùng đầu và chi phí chờ đã đo | Cùng giới hạn bộ nhớ, thử 1/2/3 worker | Chỉ giữ khi tổng ReadSave đến hết dựng thế giới giảm, RAM và thời gian Home không xấu đi |
| W2 · Kiểm tra công việc lặp | Cùng save và tập patch hoạt động | Nếu parse trùng chiếm nhiều giây, dùng chung kết quả đang xử lý theo khóa nội dung. Nếu CP edit hoặc tạo location chiếm chính, chuyển sang đo từng pack và từng loại location |

1.0.7 đã có XMAP và preload theo manifest. Chỉ đổi thuật toán khi W0 cho thấy chỗ đang mất thời gian. Không tải trước toàn bộ map. Không chia sẻ đối tượng Map đã bị mod sửa giữa các location. Khi đổi APK, nội dung, file ghi đè hoặc save, kiểm tra khóa, hủy worker cũ và giữ đường đọc gốc khi dữ liệu hỏng.

**Kiểm chứng** — So số location, layer, tile, thuộc tính, warp, vật thể, NPC và trạng thái công trình. Kiểm tra map thay theo mùa, map mod, quay lại Home và đổi save. Nếu thử trì hoãn việc dựng location, phải chứng minh mod vẫn nhận đủ dữ liệu ở từng load stage và lần vào map đầu không bị khựng bù.

## 5. P0.2 — Tìm phần chặn Home sau khi DLL đã có cache

**Điểm vào** — [PrepareGame](../launcher/Launcher/Game/SMAPIActivity.cs#L98), [SCore.LoadMods](../smapi/src/SMAPI/Framework/SCore.cs#L2259), [ScreenManager.LoadPatchesInParallel](../mods-src/ContentPatcher/ContentPatcher/Framework/ScreenManager.cs#L249) và [audio](../smapi/src/SMAPI/Mobile/Audio/CustomAudioCueModificationManager.cs).

- [ ] Chia PrepareGame thành khôi phục giao dịch, provision, GameCloner, khởi tạo Harmony, nạp assembly, PatchAll và PrepareAndroid. Đo riêng khoảng chờ resumed và khung GL trên Android thật (M2). Phép đo inventory 120 ms trên desktop chỉ bao phủ một phần của launcher.
- [x] Hoãn các Harmony optimizer chỉ chạy in-game trong [AndroidModFixManager](../smapi/src/SMAPI/Mobile/Mods/AndroidModFixManager.cs) (`DynamicReflectionsOptimizer` 6 patch in-game, `HotModsOptimizer` 4 mod, `SaveLoadModsOptimizer` 2 mod), song song hóa `SCore.ReloadTranslations` và chuyển `LogFileManager` sang buffered flush 16 KiB / 250 ms. *(Vẫn cần đo tách từng `Mod.Entry` / `GameLaunched` trên Android M2.)*
- [x] Tối ưu đường parse/token của Content Patcher (Wave 2), khôi phục `.cpbin` v2 cho 68 CP pack streamed kèm `IncludeWeight` (Wave 5: 2.732 → 2.062 ms, −24,9% ở `prewarm=0`, 0 misses / 0 bypasses), gộp bỏ double invalidate `Data/Locations` và hoãn đăng ký GMCM sang sau Tick 2.
- [x] Chuyển [OggStreamSoundEffect](../smapi/src/SMAPI/Mobile/Audio/OggStreamSoundEffect.cs) sang đọc header Vorbis lazy (146 `.ogg` / 212 MiB: 823 → 13 ms, 334 MiB → 54 KiB trên desktop) và bỏ chặn vòng update ở Home trong [CustomAudioCueModificationManager](../smapi/src/SMAPI/Mobile/Audio/CustomAudioCueModificationManager.cs). *(Cần xác nhận lại phát nhạc, chuyển cảnh và resume trên Android M2.)*

**Chọn đúng một nhánh cho mỗi lần A/B**

1. Nếu Entry chiếm chính, tách phần chỉ cần khi mở UI tùy chọn của mod đứng đầu. Giữ nguyên đăng ký event, patch và API trước khi mod phụ thuộc chạy. Đo thêm lần mở UI đầu tiên.
2. Nếu CP chờ worker, thử chia lại riêng nhóm tác vụ nặng theo trace. Nếu commit tuần tự chiếm chính, đo và loại phần chuẩn bị trùng có đầu vào bất biến. Giữ thứ tự pack, token động, migration, thứ tự ghi đè và invalidation. Đối chiếu danh sách patch và nội dung asset cuối.
3. Nếu audio là điều kiện chặn cuối đủ lớn, thử ưu tiên cue cần cho Home và save. Giữ đồng bộ truy cập audio, hành vi khi cue chưa sẵn sàng và kiểm tra phát nhạc, chuyển cảnh, tắt tiếng, resume. Không mở khóa input trước khi game an toàn để chơi.

Đo lại cả icon → Home và Home → điều khiển. Nếu thời gian chờ chỉ chuyển sang chạm Load, lần mở menu đầu hay hai giây đầu sau vào farm, loại phương án.

## 6. P1 — Hai thử nghiệm đã có bằng chứng desktop

### P1.1 · Đọc save với SpaceCore

[SaveGamePatcher](../mods-src/StardewValleyMods-Android/framework/SpaceCore/Patches/SaveGamePatcher.cs#L482) và [SerializerManager](../mods-src/StardewValleyMods-Android/framework/SpaceCore/Framework/SerializerManager.cs#L145) quyết định serializer nào thực sự chạy. Hook SpaceCore có thể khiến pool của reader vanilla không được dùng lần nào.

- [x] Lấy đường gốc có Before_GetSerializer làm đối chứng. Đo riêng constructor, lần đọc đầu, lần đọc thứ hai, cấp phát và GC (Đợt 1: 4.203 → 1.404 ms, cấp phát 517 → 216 MiB).
- [x] Chạy đầy đủ DeserializeProxy với HandleVanillaUnknownElement, custom property và item mod JSON phụ; giữ nguyên serializer ghi và chuẩn bị writer trên tác vụ nền sau SaveLoaded 5 giây.
- [ ] Mở rộng kiểm thử trên save thật nhiều kiểu mod trên Android (QuickSave sớm trước/trong lúc chuẩn bị writer, giật khung hình khi chạy nền, backup và rollback).

### P1.2 · Chuẩn bị sẵn DLL cho cài mới

- [x] Tại [AssemblyLoader](../smapi/src/SMAPI/Framework/ModLoading/AssemblyLoader.cs), ghi lý do cache miss theo mod, chi phí rewrite (ms) và dòng tổng kết hit/miss khi `Dispose()`.
- [x] Chuyển metadata v5 sang đường dẫn tương đối an toàn (chặn path traversal), full SHA-256 cho nguồn, game, SMAPI và đầu ra, bỏ cờ `assumeCompatible=true` trong harness desktop (`54/54` mod, `failed=0`).
- [x] Thêm `CreateSeedArchive` & `TryInstallSeedArchive` giải nén phẳng chống zip-slip vào vùng staging, xác thực full SHA-256 toàn bộ nguồn + đầu ra, kích hoạt nguyên tử qua `.bak` kèm tự phục hồi khi ngắt giữa giao dịch; qua 9/9 bài test fault-injection (`bench.dll boot-faults`) và 5 cặp A/B (3.813 → 177 ms cho `seed`, 124 ms cho `hit`).
- [ ] Tích hợp ký số theo chuỗi tin cậy phát hành và đo lại trên thiết bị Android thật nếu log cài mới/cập nhật cho thấy tỷ lệ cache miss cao.

## 7. Điều kiện hoàn tất và bàn giao

| Mốc | Sản phẩm bắt buộc | Quyết định |
|---|---|---|
| M0 · Đo được | Bộ chạy lặp lại, dữ liệu đầu vào định danh bằng hash, log từng lượt và khoảng chưa đo | Chốt hai nguyên nhân lớn nhất mỗi chặng hoặc nêu rõ phần bị chặn bởi Android |
| M1 · Thử nghiệm desktop | Một thay đổi mỗi lượt, bảng A/B, đối chứng và kiểm tra tính đúng | Giữ ứng viên có tác động đáng kể, loại thay đổi nhỏ hoặc chỉ chuyển chi phí |
| M2 · Xác nhận Android sau này | Cùng APK Release gốc/thử, trace T0–T7 cho A–E, kiểm tra input và khung hình | Chỉ lúc này mới kết luận mức giảm thời gian người dùng chờ |
| M3 · Quyết định phát hành | Kết quả từng nhánh và khi kết hợp, kiểm thử save, cập nhật, fallback và rollback | Nếu sai dữ liệu, mất mod, crash, ANR hoặc tăng chờ ở chặng khác, quay về đường gốc và điều tra |

Mỗi báo cáo ghi phiên bản, trạng thái cache, số lượt thành công/thất bại, thời gian từng chặng, tổng từng lượt, RAM đỉnh, GC, lỗi, phần chưa đo và quyết định giữ hoặc loại. Nếu chưa đạt mục tiêu tổng, quay lại bảng thời gian chặn mới nhất để chọn bước tiếp theo. Không dùng tổng các phần trăm của các phép đo riêng lẻ làm kết quả phát hành.
