# Tổng hợp kết quả Đợt 1–5 · Tối ưu mở SVVE và vào save trên desktop

14/12/2026 · Linux x64, i5-11400H, .NET 11 Release, `DOTNET_TieredPGO=0`. Mốc đối chứng SVVE 1.0.7 (`06d891c3`). [Kế hoạch](loading-optimization.md) · [Báo cáo Đợt 1](loading-benchmark-01.md) · [CSV Đợt 1](loading-benchmark-01.csv) · [CSV Đợt 2–5](loading-benchmark-02.csv)

**Kết quả chính** — Đã triển khai và đo đối chứng A/B trên desktop cho cả 5 wave (`P1.1` SpaceCore XML save read, `P0.2` Content Patcher load, `P0.1` FastMapCache & `map-compiler`, `P1.2` AssemblyLoader v5 + seed xác thực SHA-256, và **Wave 5 · `Icon → Home`** gồm Audio lazy/non-blocking, `.cpbin` v2 cho CP streamed, A3/A4 và hoãn in-game optimizers). Chưa có số đo đầu cuối T0–T7 trên thiết bị Android thật; mọi kết luận về mức giảm tổng thời gian chờ của người chơi vẫn phải chờ mốc M2 trên APK Release.

## 1. Bảng tổng hợp Before / After (trung vị 5 cặp độc lập mỗi nhánh)

| Wave | Hạng mục & Workload | Before (trung vị, min–max) | After (trung vị, min–max) | Giảm theo cặp (trung vị) | Cấp phát managed | Kiểm chứng tính đúng |
|---|---|---:|---:|---:|---:|---|
| **Wave 1** (`P1.1`) | Đọc XML Farmer + SaveGame 440 location (`SpaceCore`) | 4.203 ms (`4179–4295`) | **1.404 ms** (`1360–1464`) | **−2.821 ms (−66,6%)** | 517 → **216 MiB** (−58,2%) | Khớp SHA-256 XML đối chứng, 440 location, custom property, item mod JSON |
| **Wave 2** (`P0.2`) | Khởi tạo Content Patcher (`prewarm=0`, 68 pack / 23.057 patch) | 2.767 ms (`2727–2798`) | **2.257 ms** (`2219–2396`) | **−501 ms (−18,1%)** | 2.053 → **1.402 MiB** (−31,8%) | 20/20 lượt khớp `23.057` patch & SHA-256 `A737D304...` |
| **Wave 2** (`P0.2`) | Khởi tạo Content Patcher (`prewarm=5000`, 68 pack / 23.057 patch) | 2.433 ms (`2377–2958`) | **1.846 ms** (`1685–1948`) | **−703 ms (−28,9%)** | 1.762 → **1.088 MiB** (−36,9%) | 20/20 lượt khớp `23.057` patch & SHA-256 `A737D304...` |
| **Wave 3** (`P0.1`) | Giải mã 162 XMAP (1.208 layer) + `map-compiler` | 752 ms (`728–781`) | **700 ms** (`681–709`) | **−55 ms (−7,3%)** | 402 → **342 MiB** (−14,9%) | `verify mismatch=0/162`; `map-compiler` tăng **0/7 → 6/7** map lỗi trước đây |
| **Wave 4** (`P1.2`) | Nạp 54 DLL mod khi cache trống (`miss` vs `seed` xác thực full SHA-256) | 3.813 ms (`3751–4103`) | **177 ms** (`177–181`) | **−3.636 ms (−95,4%)** | 2.050 → **33 MiB** (−98,4%) | 15/15 lượt khớp `warningsHash`, `orderHash`, `assumeCompatible=false`; 9/9 fault test PASS |
| **Wave 4** (`P1.2`) | Nạp 54 DLL mod khi cache sẵn (`hit` v5, full SHA-256 mỗi lần nạp) | 3.813 ms (`miss`) | **124 ms** (`120–127`) | **−3.692 ms (−96,8%)** | 2.050 → **20 MiB** (−99,0%) | 54/54 cache hit, không khởi tạo Mono.Cecil |
| **Wave 5** (`P0.2`) | Audio OGG 146 file / 212 MiB (`eager` EOF scan vs `lazy` header) | 823 ms (`808–881`) | **13 ms** (`13–14`) | **−810 ms (−98,4%)** | 334 MiB → **54 KiB** (−99,98%) | 5/5 PASS (khớp `StreamDuration`, `SampleRateHz`, `IsMono` + `FileNotFoundException`) |
| **Wave 5** (`P0.2`) | Content Patcher (`prewarm=0`, Wave 2 + `.cpbin` v2 warm streamed) | 2.732 ms (`2674–2766`) | **2.062 ms** (`2039–2099`) | **−681 ms (−24,9%)** | 2.053 → **1.302 MiB** (−36,6%) | 10/10 lượt khớp `23.057` patch & SHA-256 `A737D304...`; `hits=1661–1668, misses=0, bypasses=0` |
| **Wave 5** (`P0.2`) | A3/A4 + Hoãn in-game optimizers (Android runtime) | *Chưa đo T0–T7* | *Chờ M2 trên máy thật* | *Cần log Android* | — | Build sạch `0 Error(s)`, `boot-faults` 9/9 PASS, `cp` 10/10 khớp SHA-256 |

> Không cộng dồn các dòng thay thế nhau (ví dụ Wave 2 vs Wave 5 CP, `prewarm=0` vs `prewarm=5000`, hoặc `seed` vs `hit`), và không cộng thời gian desktop để ngoại suy số giây thực tế trên Android.

---

## 2. Chi tiết Wave 2 · Content Patcher (`P0.2`)

**Phân tích gốc (`build/loading-wave/cp.nettrace`):** 33% CPU thực tập trung ở `TokenParser`, `TokenString`, `InputArguments`, `ContextualState` và `InvariantSet.GetEnumerator()` (#4 exclusive, 3,75% / 6,4% inclusive).

**Thay đổi đã implement (`mods-src/ContentPatcher/`):**
- `Common/Utilities/InvariantSet.cs` & `ContentPatcher/Framework/InvariantSets.cs`: thêm `SingleInvariantSet` cho tập 1 phần tử (bỏ cấp phát `HashSet<string>` ở các hằng và `TranslationValueProvider.GetValues`).
- `ContentPatcher/Framework/ContextualState.cs`: khởi tạo lazy 4 `MutableInvariantSet?` và kiểm tra trực tiếp `IsEmpty` thay vì tạo `IInvariantSet` + gọi `.Any()`.
- `ContentPatcher/Framework/LogPathBuilder.cs`: đổi từ `Array.Copy` mỗi lần gọi `With(...)` sang chuỗi node cha–con O(1), dựng mảng `Segments` lazy, thêm `LastSegment`.
- `ContentPatcher/Framework/Conditions/TokenString.cs`: `Path` lazy, thay LINQ trong constructor / `GetTokenPlaceholders(false)` bằng vòng lặp trực tiếp, fast-path 1 token không dùng `StringBuilder` và đọc thẳng `SingleInvariantSet.SingleValue`.
- `ContentPatcher/Framework/Tokens/InputArguments.cs` & `EmptyInputArguments.cs`: fast-path đối số positional thuần không chứa `|` hay `{{`, dùng chung `EmptyInputArguments.EmptyArgValues`.
- `ContentPatcher/Framework/TokenParser.cs`, `Tokens/Token.cs`, `ValueProviders/BaseValueProvider.cs`, `Patches/IncludePatch.cs`, `Lexing/Lexer.cs`: bỏ `SelectMany`, bỏ reflection `GetProperties()` trên `IncludePatch.GetInvalidFields`, thay `LinkedList` + `HashSet` trong `Lexer.ParseBitQueue` bằng `List<ILexToken>`.

**Dữ liệu theo cặp (5 cặp xen kẽ mỗi chế độ, 20 process):**
- `prewarm=0`: chênh tổng (`before − after`) = `+555, +501, +563, +470, +362 ms` (trung vị **501 ms**); `parse` giảm từ 2.152 → **1.685 ms** (trung vị theo cặp **−467 ms**); RAM đỉnh 876 → **765 MiB**.
- `prewarm=5000`: chênh tổng = `+551, +1.112, +748, +703, +429 ms` (trung vị **703 ms**); `parse` giảm từ 2.128 → **1.512 ms** (trung vị theo cặp **−674 ms**); RAM đỉnh 792 → **685 MiB**.
- Kiểm chứng: tất cả 20/20 lượt đều nạp `68/68` pack, `23.057` patch, SHA-256 `A737D3042B6595744FF46760F2DA56069A034C329D338D6D1F3FDCC5355DACC4`.

---

## 3. Chi tiết Wave 3 · FastMapCache & `map-compiler` (`P0.1`)

**Phân tích gốc (`build/loading-wave/maps.nettrace`):** `AnimatedTile..ctor` (`Array.Copy` 26,83% exclusive), `ReadPropertiesFast` (22,74% inclusive), `StaticTile..ctor` + `TileArray.set_Item` (15,46%), và `MemoryStream` copy (~11%). Trên toàn APK 1.0.7 có 1.559 map unique streamed, trong đó 7 map fail biên dịch XMAP.

**Thay đổi đã implement:**
- `smapi/src/SMAPI/Mobile/Optimize/FastMapCache.Codec.cs`: dùng `[UnsafeAccessor]` khởi tạo `StaticTile`, `AnimatedTile` (bỏ `Array.Copy` mảng frame) và giữ nguyên thứ tự `Map.m_tileSheets` (sửa lỗi round-trip khi map có 2 tileset trùng `Id` như `RSVxSVE-Town-JojaChristmas.tbin.tmx`); ghi thẳng `layer.Tiles.Array` với tối đa 1 lần `MarkRowDirty(y)` mỗi hàng; `EnsureCapacity` + thoát sớm `count == 0` ở `ReadPropertiesFast`; xử lý `PropertyValue` có `m_value == null` (sửa `NullReferenceException` trên `RSVOpenPlot.tmx`); dùng `ArrayPool<byte>.Shared` (`ReadStreamPooled`).
- `smapi/src/SMAPI/Mobile/Optimize/FastMapCache.cs`: dùng `ReadStreamPooled` khi đọc XMAP từ APK; thay `Parallel.ForEach` trong `StartParallelPreload` bằng hàng đợi `Interlocked.Increment` giữ chặt thứ tự lần dùng đầu (FIFO).
- `tools/map-compiler/Program.cs`: hỗ trợ nạp `<tileset source="*.tsx">` bằng cách đối chiếu đường dẫn logic từ `content-layout.json` vào thư mục tạm giữ nguyên cấu trúc tương đối.

**Kết quả đo & kiểm chứng:**
- `map-compiler` trên 7 map trước đây fail: tăng từ **0/7 → 6/7** map biên dịch + qua round-trip thành công (4 map GI Extra Locations dùng `grass_to_river.tsx`, `RSVOpenPlot.tmx`, `RSVxSVE-Town-JojaChristmas.tbin.tmx`). Còn 1 map duy nhất (`EastHill-locked.tmx`) fallback về nguồn do bản mod không kèm file `../z_summer_daisyextras.tsx`.
- Round-trip 162 XMAP: `verify mismatch=0/162`.
- Benchmark A/B 5 cặp: `before` = `[752, 733, 781, 776, 728] ms` (trung vị 752 ms, 402 MiB) vs `after` = `[697, 706, 681, 700, 709] ms` (trung vị **700 ms**, **342 MiB**); chênh theo cặp = `+55, +27, +100, +76, +19 ms` (trung vị **+55 ms**).
- Trace sau tối ưu (`maps-after.nettrace`): `Array.Copy` giảm từ 26,83% → **1,81%**, `Dictionary.TryInsert` từ 15,29% → **4,15%**. Phần còn lại nằm ở cấp phát đối tượng `xTile` (`Array.Ctor` 13,1%, `PropertyCollection` mỗi tile), dừng tối ưu sâu theo ngưỡng kế hoạch.

---

## 4. Chi tiết Wave 4 · AssemblyLoader v5 & Seed xác thực (`P1.2`)

**Thay đổi đã implement (`smapi/src/SMAPI/Framework/ModLoading/AssemblyLoader.cs`, `Constants.Android.cs`):**
- Stamp `v5-coreclr-net11` bao gồm `Constants.ApiVersionForAndroid`, cờ `rewriteMods`/`paranoidMode` và **full SHA-256** của `StardewValley.dll` + `StardewModdingAPI.dll`.
- Khóa cache và metadata `.meta` dùng **đường dẫn tương đối** dưới `mod.RootPath` + tên file phẳng `cachedDllFileName`, chặn path traversal (`..`, đường dẫn gốc, ngoài thư mục cho phép).
- Xác thực **full SHA-256** cho cả DLL nguồn lẫn DLL đã rewrite (`relSourcePath|length|sourceFullSha256|isRewritten|cachedDllFileName|cachedDllFullSha256`); không dùng `assumeCompatible=true` ở production và từ chối cache hit khi `BrokenCodeLoaded` nếu `assumeCompatible=false`.
- Bổ sung log lý do miss từng mod, thời gian rewrite (ms) và dòng tổng kết `[RewriteCache] summary` khi `Dispose()`.
- Thêm `CreateSeedArchive` và `TryInstallSeedArchive`: giải nén phẳng chống zip-slip vào `.stage.<guid>`, kiểm tra `seed-manifest.txt` + full SHA-256 toàn bộ `.meta`/`.dll`/nguồn, kích hoạt nguyên tử qua `.bak` và tự phục hồi `RecoverInterruptedCacheSwap` nếu bị ngắt giữa chừng.

**Kiểm thử fault-injection (`bench.dll boot-faults`, 9/9 PASS):**
1. `T1` — Metadata v5 lưu đúng đường dẫn tương đối + full SHA-256 64 ký tự.
2. `T2` — Gói seed tạo từ thư mục `modsA` cài và xác thực thành công sang thư mục `modsB` khác đường dẫn (`ok:1`).
3. `T3` — Sửa 1 byte DLL trong seed bị từ chối (`seed-file-hash-mismatch`), giữ nguyên cache đang hoạt động.
4. `T4` — Sai stamp bị từ chối (`seed-stamp-mismatch`).
5. `T5` — Zip-slip (`../evil.meta`) bị chặn (`seed-path-traversal`).
6. `T6` — Sửa 1 byte DLL mod gốc sau khi tạo seed bị từ chối (`seed-source-hash-mismatch`).
7. `T7` — DLL trong cache runtime bị hỏng bị phát hiện (`cached-dll-hash-mismatch`) và fallback về Cecil rewrite.
8. `T8` — Metadata có `BrokenCodeLoaded` bị từ chối khi `assumeCompatible=false` (`broken-code-not-assumed`).
9. `T9` — Giao dịch bị ngắt giữa chừng (còn `.bak` + `.stage.*`) tự khôi phục về cache cũ và dọn thư mục tạm.

**Dữ liệu theo cặp (5 cặp xen kẽ, 15 process trên 54/54 mod thật, `assumeCompatible=false`, `boot-seed.zip` = 3,54 MiB):**
- `miss`: `[4103, 3926, 3757, 3751, 3813] ms` (trung vị **3.813 ms**, `loadMs` 3.725 ms, 2.050 MiB, peak 460 MiB).
- `seed`: `[177, 177, 181, 177, 177] ms` (trung vị **177 ms**, gồm `seedMs` 57 ms + `loadMs` 31 ms, 33 MiB, peak 103 MiB); chênh `miss − seed` = `[3926, 3749, 3576, 3574, 3636] ms` (trung vị **3.636 ms / −95,4%**).
- `hit`: `[124, 124, 120, 127, 121] ms` (trung vị **124 ms**, `loadMs` 34 ms, 20 MiB, peak 99 MiB); chênh `miss − hit` = `[3979, 3802, 3637, 3624, 3692] ms` (trung vị **3.692 ms / −96,8%**).
- Tính đúng: cả 15/15 lượt đều nạp đủ `54/54` mod (`failed=0`), khớp tuyệt đối `warningsHash=399F1F4921504797` và `orderHash=F2AE16348A80F375`.

---

## 5. Chi tiết Wave 5 · Tối ưu sâu chặng `Icon → Home` (`P0.2`)

**Phân tích log máy thật (`build/android-qa/vi-final-runtime.log`, PID `8062` cache ấm 100%):** riêng phần bên trong SMAPI trên điện thoại thật vẫn tốn `43,5 s` đến Home, trong đó các nút thắt lớn gồm Audio cue blocking (`4,1–5,6 s`, 132 track streamed quét EOF mất `19,8 s` CPU), `.cpbin` bị bypass 100% trên APK 1.0.7 khi chuyển 68 CP pack sang streamed, `ReloadTranslations` đơn luồng (`1,47 s`), nạp lặp `Data/Locations` + đăng ký GMCM trên Tick 1, `LogFileManager` `AutoFlush = true` (`~2.400` syscall `write()`), và các Harmony patch chỉ dùng in-game chạy đồng bộ trong `AndroidModFixManager.OnAsmLoad`.

**Thay đổi đã implement (15 file, `+701 / −178` dòng):**
- **Audio lazy header + không chặn Home (`OggStreamSoundEffect.cs`, `CustomAudioCueModificationManager.cs`):**
  - `CreateOggStreamFromFileName` chỉ kiểm tra `ApkContent.Exists` (O(1)), trì hoãn đọc header Vorbis đến lần phát đầu tiên hoặc khi đọc thuộc tính, đồng thời tái sử dụng `VorbisReader` vừa mở cho `streamThread`.
  - Bỏ đăng ký `AndroidGameLoopManager.RegisterOnGameUpdating` khóa vòng update ở Home; track `StreamedVorbis` gắn ngay trong `PrepareCue`, chỉ còn SFX PCM ngắn giải mã nền không chặn Home.
- **Khôi phục `.cpbin` v2 cho CP streamed (`ContentConfigBinaryCache.cs`):**
  - Đọc `.svve-content-index.json` một lần/process để định danh file JSON streamed bằng `(size, 128-bit SHA-256)`, luôn ưu tiên file vật lý trên đĩa nếu có override.
  - Nâng định dạng `.cpbin` lên v2, lưu sẵn `IncludeWeight` trong header để lập lịch ưu tiên ngay cả khi `prewarm=0`; tăng worker `StartBackgroundPreload` lên `Clamp(ProcessorCount / 2, 2, 4)`; báo cáo tách rõ `hits / misses / prepared / bypasses`.
- **Nhóm A3/A4 (`SCore.cs`, `LogFileManager.cs`, `Monitor.cs`, `LogManager.cs`, `CustomLocationManager.cs`, `PatchManager.cs`, `ScreenManager.cs`, `ModEntry.cs`):**
  - Song song hóa đọc JSON trong `SCore.ReloadTranslations` (`2–4` luồng), áp `SetTranslations` và ghi log theo đúng thứ tự mod ban đầu.
  - Chuyển `LogFileManager` Android sang đệm `16 KiB` (`AutoFlush = false`), flush định kỳ `250 ms` và flush ngay cho `Warn/Error/Alert/Critical`, `WriteCrashLog`, `Dispose`.
  - Gộp `Data/Locations` của `CustomLocationManager` vào đợt `PatchManager.UpdateContext` đầu tiên (bỏ reload 2 lần liên tiếp).
  - Hoãn đăng ký GMCM của các content pack trong `ContentPatcher.ModEntry` sang sau Tick 2 (`Game1.ticks >= GmcmDeferUntilTick`, rải `12 pack/tick`).
- **Hoãn in-game optimizers (`AndroidModFixManager.cs`, `DynamicReflectionsOptimizer.cs`, `HotModsOptimizer.cs`, `SaveLoadModsOptimizer.cs`, `SCore.cs`):**
  - Thêm `RegisterOnModLoadedDeferred`, chạy rải 1 optimizer/frame sau khi Title Screen đã hiện (`AndroidBootUpdateTicks >= 2`) và `EnsureDeferredInGameOptimizersApplied()` trước mọi bước load save (`OnLoadStageChanged`).
  - Chuyển sang deferred: 6 patch in-game + 13 delegate của `DynamicReflectionsOptimizer` (giữ `LoadRenderers` eager để tránh cấp phát 14 FBO lúc boot), 4 mod in-game trong `HotModsOptimizer` (`NPCMapLocations`, `UIInfoSuite2Alt`, `SwordAndSorcerySMAPI`, `PartOfTheCommunity`), và 2 mod save-load trong `SaveLoadModsOptimizer` (`Automate`, `FarmTypeManager`).

**Dữ liệu theo cặp trên desktop (5 cặp độc lập mỗi nhánh):**
- **Audio (`audio-ab-wave5.log`, 146 `.ogg` / 212 MiB / 15.381,3s):**
  - `eager`: `[808, 855, 881, 823, 808] ms` (trung vị **823 ms**, `alloc=334 MiB`).
  - `lazy`: `[13, 13, 14, 13, 13] ms` (trung vị **13 ms**, `alloc=54–60 KiB`).
  - Chênh theo cặp (`eager − lazy`): `[795, 842, 867, 810, 795] ms` (trung vị **−810 ms / −98,4%**); 5/5 `lazy-verify=PASS`.
- **Content Patcher Wave 2 + `.cpbin` v2 warm (`cp-ab-wave5.log`, `prewarm=0`, 10 process xen kẽ `before`/`after`):**
  - `before` (`cp-before.dll`): `total = [2732, 2720, 2766, 2755, 2674] ms` (trung vị **2.732 ms**, `parse` 2.124 ms, `alloc` 2.053 MiB, `peak` 874 MiB).
  - `after` (Wave 2 + `.cpbin` v2 warm): `total = [2049, 2039, 2099, 2062, 2099] ms` (trung vị **2.062 ms**, `parse` 1.494 ms, `alloc` 1.302 MiB, `peak` 706 MiB).
  - Chênh theo cặp (`before − after`): `total = [683, 681, 667, 693, 575] ms` (trung vị **−681 ms / −24,9%**); `parse = [619, 653, 618, 631, 602] ms` (trung vị **−619 ms**); `alloc = [749, 754, 753, 751, 724] MiB` (trung vị **−751 MiB / −36,6%**).
  - Cache stats 5/5 lượt warm: `hits=1661–1668, misses=0, prepared=1365–1372, bypasses=0`; 10/10 lượt khớp `23.057` patch & SHA-256 `A737D3042B6595744FF46760F2DA56069A034C329D338D6D1F3FDCC5355DACC4`.
- **Build & kiểm chứng hồi quy:** `SMAPI` (`Android Release`), `ContentPatcher` (`Release`) và `tools/loading-bench` build sạch `0 Error(s)`; `bench.dll boot-faults` giữ nguyên **9/9 PASS**.

---

## 6. Rủi ro còn mở & Bước tiếp theo trên Android (M2/M3)

- **Chưa đo đầu cuối T0–T7 trên Android thật:** các phần vòng đời `SMAPIActivity`, Java/ART, GL texture upload, hiệu quả thực tế của nhóm A3/A4 + hoãn in-game optimizers + Audio non-blocking và dựng location chỉ xác nhận được khi cài APK Release gốc/thử lên thiết bị Android (mốc M2).
- **Đánh đổi của Wave 1 (SpaceCore):** chi phí ghi save có tăng trên desktop (ghi ngay 1.121 → 2.057 ms; sau chuẩn bị nền 380 → 653 ms). Cần kiểm tra khung hình khi tác vụ nền chạy sau `SaveLoaded` 5 giây và kịch bản QuickSave xảy ra sớm.
- **Kích hoạt seed P1.2 & pre-build `.cpbin` trong pipeline phát hành:** `AssemblyLoader.CreateSeedArchive` / `TryInstallSeedArchive` đã sẵn sàng (9/9 fault test PASS), nhưng chưa gắn vào bước đóng gói APK/launcher; chỉ nên kích hoạt cho kịch bản cài mới / sau cập nhật nếu log Android cho thấy tỷ lệ cache miss cao.
- **Khúc lớn còn lại chưa đụng tới (cần trace M2 trên Android trước khi quyết định):** `Mod.Entry` tuần tự của 54 mod (~13,4 s trên máy thật, đứng đầu là Sunberry / SpaceCore / SVE), đổi locale `en → vi` sau CP Tick 1 (+1,3 s khi dùng tiếng Việt), và Profiled AOT ở `Launcher.csproj`.

## 7. Hash định danh & Cách chạy lại

```text
APK-1.0.7              fe757e9128ecd8dd6b7a005caf37df86890a98fc7b30f80dbab5d75baa4fabbc
StardewValley.dll      498a7f316c6cec8f0f89e8b91e99b810849614f03ea9c536f3e58b82a9a7c8a8
SMAPI-wave4            d0e632f809a2950c536e33da2a95998d34c0ba414288bd660a95d3c559ac8b0b
SMAPI-wave5            407b338684f037e9df83b55cadc449533a812da5cd2dcae76315a55c5db449b9
ContentPatcher-base    1bea8d2e876bf5ce684581d93d598b6d3d9a1f1c34bcd7512947e1e254d5b24d
ContentPatcher-wave2   0012f688cf7cca1c091e847848909332c3fe4f42a516b5c425401494e75402a1
ContentPatcher-wave5   54786ed3169f9cd2fbd78b466d05003055cda12933ede18522885a6f6a083bc6
boot-seed.zip          42906d7423d19a9a96e8073e94c48827b1f74bb492902e968f563985e3774bb9
```

```sh
# Wave 2 (Content Patcher A/B 5 cặp, không .cpbin streamed)
bash build/loading-wave/run-cp-ab.sh

# Wave 3 (Maps round-trip + benchmark)
DOTNET_TieredPGO=0 dotnet tools/loading-bench/bin/Release/net11.0/bench.dll \
  maps dist/SVVE-1.0.7-*arm64.apk build/android-qa/smapi-emulator.log verify

# Wave 4 (Fault-injection + Boot A/B 5 cặp)
bash build/loading-wave/run-boot-ab.sh

# Wave 5 (Audio lazy OGG 146 file + Content Patcher .cpbin v2 warm)
DOTNET_TieredPGO=0 dotnet tools/loading-bench/bin/Release/net11.0/bench.dll \
  audio dist/SVVE-1.0.7-*arm64.apk both
```
