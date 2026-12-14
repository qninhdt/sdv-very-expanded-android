# Kế hoạch giảm thời gian chờ trên Android

**13/12/2026 · SVVE 1.0.3 · Giai đoạn khảo sát.** Ưu tiên thời gian từ thao tác đến khi game phản hồi được. Bản 1.0.3 chưa có số đo đầu cuối trên điện thoại. [Vòng 1 và 2](./07-scout-1.0.3.md) lưu phép đo từng công đoạn và các giả thuyết. Thứ tự dưới đây thay thế thứ tự ở hai vòng đó.

## Ba kết quả cần theo dõi

| Hành trình | Bắt đầu | Kết thúc | Mốc dễ đo nhầm |
|---|---|---|---|
| Mở game | Thả nút Play trên launcher | Home đã vẽ, hết lớp chắn, nút Load nhận chạm | BOOT_TO_TITLE chạy ở tick 2 trước khi callback vẽ ẩn lớp chắn |
| Vào save | Chạm Load trên Home và ghi thêm mốc thả tay trên slot | Một lệnh di chuyển hợp lệ được game xử lý và kết quả xuất hiện trên màn hình | perf_profile load bỏ qua menu và bộ đếm chọn slot. SAVE_LOAD_TO_FARMHOUSE ở sau DayStarted, trước khi xác nhận input |
| Warp | Game nhận yêu cầu đổi map | Người chơi điều khiển được ở đích | Player.Warped chỉ là một sự kiện giữa quá trình chuyển map |

Ghi cả hai khoảng Load → danh sách dùng được và chọn slot → di chuyển được. Trừ thời gian người chơi chủ động chọn hoặc đọc hộp thoại. Báo riêng lần đầu sau cài, lần đầu sau cập nhật, lần mở lại process và lần tải lại trong cùng phiên.

## 1. Khoảng chờ trước khi game bắt đầu đọc save

Đối chiếu các phương thức trong `build/game-sdk/StardewValley.dll` với bước thời gian mặc định của MonoGame trong `build/game-sdk/MonoGame.Framework.dll`. Mô hình dưới đây giả sử 60 update/giây, mỗi update 166.667 tick TimeSpan, phần mili giây nguyên là 16. Đây là phép tính từ điều kiện trong DLL, chưa đo thời gian trên Android. Mod, nhịp update và UI scale có thể thay đổi kết quả.

- **Chạm Load.** TitleMenu.performButtonAction đặt buttonsDX bằng 1. TitleMenu.update cộng 16 vào globalXOffset mỗi update. Chỉ khi offset đạt width mới tạo LoadGameMenu, kiểm tra quyền và khởi chạy FindSaveGames. Thời gian trượt phụ thuộc Game1.uiViewport.Width. Không lấy chiều rộng vật lý thay cho giá trị này.
- **Chờ danh sách.** FindSaveGames duyệt tuần tự thư mục save. Nếu không đọc được SaveGameInfo và các bản dự phòng, game có thể deserialize cả save để lấy Farmer. Giao diện chờ _initTask hoàn tất mới thêm danh sách. Đếm riêng fallback này. Không tự xóa hay ghi lại save lỗi.
- **Chọn slot thường.** SaveFileSlot đặt ActivateDelay bằng 2.150. LoadGameMenu.releaseLeftClick đặt timerToLoad bằng 2.151. Mỗi update trừ 16 cho đến khi hết 135 update, tương đương 2,25 giây. Sau đó mới kiểm tra backup và gọi Activate → SaveGame.Load. [Lệnh load của profiler](../../smapi/src/SMAPI/Mobile/Commands/PerfProfileCommand.cs#L47) gọi thẳng SaveGame.Load nên bỏ qua cả hai khoảng chờ.

| Chiều rộng UI giả định | Tick trượt | Trượt | Đếm ngược slot | Tổng hai bộ đếm |
|---:|---:|---:|---:|---:|
| 1.280 | 80 | 1,33 s | 2,25 s | 3,58 s |
| 1.920 | 120 | 2,00 s | 2,25 s | 4,25 s |
| 2.400 | 150 | 2,50 s | 2,25 s | 4,75 s |
| 2.712 | 170 | 2,83 s | 2,25 s | 5,08 s |

**Thử nghiệm A đầu tiên.** Đặt thời lượng trượt cố định khoảng 150 ms độc lập độ rộng, giới hạn xác nhận slot thường khoảng 100 ms. Nếu UI rộng 1.920 và giữ được 60 update/giây, phần chờ theo mô hình giảm khoảng 4 giây. Đo lại cả hành trình vì preload map có thể đang tận dụng thời gian này. Giữ chặn nhấn kép, cuộn, xóa, kiểm tra phiên bản, restore backup và QuickSave. Không gọi thẳng SaveGame.Load thay cho quy trình xác nhận.

## 2. Mở game đến Home

Đối chiếu log điện thoại cũ ngày 09/12 trong `build/device-backups/20261209-191656-zircon/smapi-after-upgrade.txt`. Log có độ phân giải một giây, 53 mod và 70 content pack. Log kết thúc trước khi xác nhận Home nhận chạm. Đây là các khoảng giữa mốc liên tiếp, không phải thời gian CPU độc quyền của từng mod.

| Mốc trên máy | Khoảng | Quan sát |
|---|---:|---|
| 19:21:51 → 19:21:54 | ~3 s | Log SMAPI bắt đầu → Loading mods |
| 19:21:54 → 19:21:58 | ~4 s | Loading mods → Launching mods, gồm cả chuẩn bị bản dịch |
| 19:21:58 → 19:22:08 | ~10 s | Launching mods → Mods loaded and ready |
| 19:22:08 → 19:22:13 | ~5 s | Chuẩn bị nội dung, event và đăng ký trigger MigrateIds |
| 19:22:13 → 19:22:21 | ~8 s | Từ đăng ký trigger của CP đến yêu cầu invalidate 6.950 tên asset |
| 19:22:21 → 19:22:22 | ~1 s | CP báo 1.134 hit và 84 miss |
| 19:22:22 → 19:22:24 | ~2 s | Nhóm 120 cue hoàn tất trong 2,222 s, có công việc khác xen kẽ |

**Thử nghiệm B ưu tiên cao nhất cho Home.** [GetContentPacks đã chạy trước khi đăng ký trigger](../../mods-src/ContentPatcher/ContentPatcher/ModEntry.cs#L259). Khoảng ~8 giây nằm sau bước đọc cấu hình gốc, trước yêu cầu invalidation. Không quy toàn bộ khoảng này cho JSON hoặc xử lý 6.950 asset. Đo riêng chuẩn bị patch, Include đệ quy, chờ worker chậm nhất, CommitParallelBatch, đăng ký location và invalidation trong [ScreenManager](../../mods-src/ContentPatcher/ContentPatcher/Framework/ScreenManager.cs#L98). Cache tốt vẫn có thể chờ lâu như log trên. Thử chuẩn bị mô hình đầu vào bất biến của Include tĩnh trong lúc các mod khác chạy Entry, thay cho bước chỉ đọc trước file vật lý. Giữ tính token, migration phụ thuộc trạng thái và commit đúng thứ tự sau GameLaunched. Đo xem thời gian tick đầu giảm có bị bù bởi Entry chậm hơn hay không.

**Thử nghiệm C cho 10 giây khởi tạo mod.** [SCore.LoadMods](../../smapi/src/SMAPI/Framework/SCore.cs#L2243) đợi từng Entry rồi mới lấy API và chuyển sang mod kế tiếp. Đo thời gian xếp hàng → bắt đầu, Entry, postfix Android, GetApi riêng từng mod. Với hai mod chiếm nhiều thời gian nhất, thử hoãn đúng phần khởi tạo chỉ phục vụ menu tùy chọn hoặc tính năng chưa dùng. Giữ nguyên đăng ký event, patch và API mà mod sau cần. Không quy thời gian từ đầu danh sách tới SpaceCore.GetApi cho riêng SpaceCore.

**Cửa chặn cuối.** [SCore](../../smapi/src/SMAPI/Framework/SCore.cs#L696) có thể bỏ cả update khi [audio chưa hoàn tất](../../smapi/src/SMAPI/Mobile/Audio/CustomAudioCueModificationManager.cs#L125). Đếm thời gian chỉ audio còn chặn. Đối chiếu thời điểm overlay ẩn với TitleMenu.ShouldAllowInteraction và buttonsToShow. [SkipStuckSplash](../../smapi/src/SMAPI/Mobile/TitleMenuSplashFix.cs#L15) gọi skipToTitleButtons, nhưng trong DLL hàm đó chưa bảo đảm tất cả nút nhận chạm ngay. Chỉ rút ngắn phần chờ còn lại sau khi hệ thống đã sẵn sàng.

## 3. Chọn save đến khi di chuyển được

[Wave 5 mục 7A](./01-profiling-plan-and-data.md) ghi 23 giây Load_ReadSave → SAVE_LOAD_TO_FARMHOUSE. Load_ReadSave chiếm 7,261 giây, trong đó deserialize chiếm 5,823 giây. DayStarted chiếm 2,674 giây. Phần còn lại xấp xỉ **13 giây** theo mốc làm tròn. Đây là phần cần phân rã trước khi chọn sửa XML. Không cộng deserialize lần nữa, không gán 13 giây cho parse map.

**Thử nghiệm D.** Bám theo SaveGame.getLoadEnumerator và [AndroidSModHooks](../../smapi/src/SMAPI/Mobile/AndroidSModHooks.cs#L199). Với mỗi tác vụ, lấy thời điểm yêu cầu, bắt đầu, kết thúc và lần MoveNext tiếp theo. Đếm thời gian giữa các tác vụ để không bỏ sót xử lý đồng bộ.

| Mốc | Cần tách | Quyết định thử nghiệm |
|---|---|---|
| SaveGame.Load → Load_ReadSave | Quyền, backup, tạo loader, chờ lượt update | Đo từ lúc chạm thật. Giữ đầy đủ phục hồi save |
| Load_ReadSave | Đọc, deserialize, fallback, GL chặn worker | So A/B preload tắt, giới hạn worker, hiện tại. Theo dõi thời gian XML tăng do tranh CPU |
| Bước 20 → 24 → 25 | SaveParsed, Load_LoadForNewGame, chờ map chưa sẵn sàng | Ưu tiên danh sách map thực dùng theo thứ tự cần. Xác thực khóa và loại parse trùng |
| Bước 26 → 36 → 50 | Load_Farmer, SaveLoadedBasicInfo, Load_Locations | Xác định dữ liệu bị dựng hai lần và thời gian worker đợi main thread. Không bỏ stage của mod |
| Bước 50 → 100 → điều khiển | Tilesheet đầu, texture flush, SaveLoaded, DayStarted, tick đầu và input | So số asset thực sự đổi giữa các lần cập nhật CP. Tách spawn FTM và thời gian chờ callback vẽ |

[CP cập nhật toàn bộ context](../../mods-src/ContentPatcher/ContentPatcher/Framework/ScreenManager.cs#L143) ở SaveParsed, BasicInfo, lần đầu Preloaded/Loaded và DayStarted. Đây là bốn cơ hội đo phần việc trùng. PatchManager vẫn lọc theo token thay đổi. Chỉ tái sử dụng kết quả khi đầu vào không đổi. Không gộp bốn mốc vì mod có thể thay đổi dữ liệu giữa chúng.

## 4. Warp và thời gian khóa điều khiển

Game1.warpFarmer với DoFade bật gọi ScreenFade.FadeScreenToBlack và khóa CanMove. Trong nhánh bình thường, không event, không pause, alpha tăng 0,0019 × 16 mỗi update từ 0 đến vượt 1,1. Mất **37 update, khoảng 0,62 giây** trước khi xử lý callback đổi map ở update tiếp theo. Nếu nửa sáng lại bắt đầu ở alpha 1, nó cần thêm khoảng 37 update để xuống dưới −0,1. Game1.onFadedBackInComplete mở lại CanMove khi phù hợp. Đây là mô hình fade, không phải số đo mọi warp. Các callback có thể thay đổi alpha, nhánh hoặc thời điểm mở điều khiển.

**Thử nghiệm E.** So sánh 2 × 2 trên cùng tuyến với fade gốc hoặc ngắn và tải sheet gốc hoặc có chọn lọc. Mục tiêu thử nghiệm cho warp đơn chơi thường là 120–150 ms mỗi nửa fade. Không bỏ callback chuyển map. Loại trừ event, festival đặc biệt, multiplayer, ngất, qua ngày và warp có điều khiển riêng. Đo thời gian tối dần, màn đen, resetForPlayerEntry, LoadTileSheets, CP/DR, sáng lại và lúc nhận input. Nếu màn đen chiếm nhiều nhất, ưu tiên xử lý công việc đồng bộ bên trong nó. Không kết luận từ thời gian Player.Warped đơn lẻ.

## Kiểm chứng sau khi được phép triển khai

Dùng cùng đồng hồ đơn điệu giữa launcher và game, đánh dấu đoạn thực thi trên UI, GL và worker. Theo [Android Developers về TTID và TTFD](https://developer.android.com/topic/performance/issues/launch-time), khung đầu và thời điểm dùng được là hai mốc riêng. Theo dõi các [đoạn trace tùy chỉnh](https://developer.android.com/topic/performance/tracing/custom-events) trong Perfetto để phân biệt chạy CPU, chờ luồng và đợi khung hình. Chỉ số mở launcher của Android không bao trùm hành trình Play → Home trong game.

Giữ cùng bản save, thiết bị, nhiệt độ, UI scale và bộ mod. Chạy xen kẽ bản gốc và từng thử nghiệm. Ghi cả 5 lần cho mỗi trạng thái boot/save và ít nhất 20 lượt mỗi tuyến warp. Đo thêm Play → điều khiển để phát hiện chuyển chi phí giữa các chặng. Ghi khựng 2 giây tiếp theo, lỗi input, backup, âm thanh và mod. Loại thay đổi chỉ làm progress chạy sớm hơn hoặc đẩy chờ sang bước kế tiếp.
