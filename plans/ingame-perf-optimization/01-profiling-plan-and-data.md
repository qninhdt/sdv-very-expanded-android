# Live Profiling Plan & Measured Baseline Data

> **13/12/2026 · SVVE 1.0.3** — [Kế hoạch giảm thời gian chờ](./08-latency.md) · [Dữ liệu khảo sát](./07-scout-1.0.3.md). Các số đo và đề xuất bên dưới thuộc những bản trước. Ưu tiên vào menu, tải save và chuyển bản đồ.

> **Rule:** Every optimization in this plan is grounded in measured data — zero guesswork. Every wave is re-profiled using the exact same scenarios on BOTH emulator and real phone to verify gains and zero regressions.  
> **Diagnostic Tools:** [InGamePerfProfiler.cs](../../smapi/src/SMAPI/Mobile/Optimize/InGamePerfProfiler.cs) + [PerfProfileCommand.cs](../../smapi/src/SMAPI/Mobile/Commands/PerfProfileCommand.cs) + [DeepLoadProfiler.cs](../../smapi/src/SMAPI/Mobile/Optimize/DeepLoadProfiler.cs) (0.00 ms overhead when inactive; dynamically attaches/detaches Harmony probes only during profiling runs).

---

## 1. Benchmark Environments & Captured Baselines

| Baseline | Date | Device / ABI | Runtime | Commit / Build |
|---|---|---|---|---|
| **Baseline A** | 2026-12-08 | Emulator (`RedmiNote13ProPlus_API35_x86_64`, `2712×1220`, Host Mesa GPU) | `.NET 9` Mono 9.0.14 Mini-JIT | `8022d333` (`net9.0-android`) |
| **Baseline B** | 2026-12-08 | **Real Phone** (`Redmi Note 13 Pro+`, `RWYL8D8LLB7T8LNF`, Dimensity 7200-Ultra ARM64 `[2× A715 + 6× A510]`, Mali-G610 MC4, `2712×1220`, Android 15 / HyperOS) | `.NET 9` Mono 9.0.14 Mini-JIT | `8022d333` (`net9.0-android` Release arm64) |
| **Baseline C** *(Current)* | 2026-12-08 | **Real Phone** (`Redmi Note 13 Pro+`, `RWYL8D8LLB7T8LNF`, ARM64 + Mali-G610 MC4) | **`.NET 11.0.0` CoreCLR RyuJIT** | `9cdd5b28` (`net11.0-android` Release arm64, `0 ERROR`, `0 WARN`) |
| **Baseline C-Emu** *(Current)* | 2026-12-08 | Emulator (`RedmiNote13ProPlus_API35_x86_64`) | **`.NET 11.0.0` CoreCLR RyuJIT** | `9cdd5b28` (`net11.0-android` Release x64) |

---

## 2. Headline Comparison: `.NET 9` Mono vs `.NET 11.0.0` CoreCLR (Real Phone ARM64)

| Scenario (`RWYL8D8LLB7T8LNF`) | `.NET 9` Mono FPS | **`.NET 11` CoreCLR FPS** | Speedup | `.NET 9` Draw (ms) | **`.NET 11` Draw (ms)** | `.NET 9` Frame avg/max (ms) | **`.NET 11` Frame avg/p50/max (ms)** |
|---|---:|---:|---:|---:|---:|---:|---:|
| **S1_Farm_1.0x** (`2712×1220`) | `11.4` | **`27.8`** *(p50 = 34.2)* | **2.44×** | `47.18` | **`18.09`** | `86.8 / 109.0` | **`35.8 / 29.2 / 942.3`** *(incl. 1st-frame warp)* |
| **S2_Farm_0.67x** (`4048×1821`) | `7.2` | **`16.2`** | **2.25×** | `83.24` | **`34.76`** | `134.8 / 217.4` | **`61.2 / 54.9 / 546.0`** |
| **S3_Farm_2.0x** (`1356×610`) | `25.4` | **`58.9`** *(60 Hz cap)* | **2.32×** | `20.24` | **`7.95`** | `39.2 / 144.7` | **`16.9 / 16.7 / 60.7`** |
| **S4_Farm_PinchZoom** (4s) | `5.0` | **`4.9`** | *1.00× (FBO-bound)* | `44.67` | **`22.90`** | `181.3 / 475.7` | **`198.6 / 144.4 / 670.1`** (`DR.LoadRenderers = 2,017.8 ms`) |
| **S5_Town_1.0x** (`2712×1220`) | `16.0` | **`40.5`** | **2.53×** | `36.35` | **`15.90`** | `62.3 / 84.1` | **`24.6 / 24.5 / 37.5`** |
| **S5_Town_0.67x** (`4048×1821`) | `8.2` | **`21.8`** | **2.66×** | `75.24` | **`31.52`** | `120.8 / 167.8` | **`45.7 / 46.3 / 57.6`** |

---

## 3. Baseline C — Real Phone `.NET 11.0.0` CoreCLR ARM64 Detailed Data (`RWYL8D8LLB7T8LNF`)

### 3A. Scenario Overview Table (`6.0s` steady-state, `4.0s` pinch-zoom, 440 world locations, ~328 empty)

| Scenario | Zoom / `screen` RT | Avg FPS | Frame Total avg / p50 / p95 / max (ms) | Update avg / max (Updates/Frame) | Draw avg / max (ms) | Alloc / frame (Rate) | Gen0 / Gen1 GCs | DrawCalls / Sprites / RT Switches |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| **S1_Farm_1.0x** | `1.000` (`2712×1220`) | **27.8** | `35.83 / 29.24 / 53.68 / 942.29` | `2.93 / 138.23` (`1.75×`) | `18.09 / 151.74` | `1,818 KB` (`54.6 MB/s`) | `81 / 2` | `298 / 2,084 / 23.5` |
| **S2_Farm_0.67x** | `0.670` (`4048×1821`) | **16.2** | `61.17 / 54.90 / 71.99 / 545.99` | `4.18 / 498.14` (`3.31×`) | `34.76 / 44.94` | `4,125 KB` (`70.3 MB/s`) | `104 / 1` | `551 / 4,625 / 23.0` |
| **S3_Farm_2.0x** | `2.000` (`1356×610`) | **58.9** | `16.92 / 16.66 / 19.74 / 60.70` | `2.68 / 46.94` (`1.02×`) | `7.95 / 16.70` | `776 KB` (`47.7 MB/s`) | `71 / 1` | `143 / 871 / 23.0` |
| **S4_Farm_PinchZoom** (4s) | `0.732` (`3705×1667`) | **4.9** | `198.63 / 144.39 / 670.05 / 670.05` | `2.66 / 9.00` (`4.00×`) | `22.90 / 41.62` | `2,102 KB` (`15.2 MB/s`) | `16 / 0` | `325 / 2,385 / 23.0` |
| **S5_Town_1.0x** | `1.000` (`2712×1220`) | **40.5** | `24.58 / 24.48 / 31.69 / 37.49` | `1.93 / 9.13` (`1.47×`) | `15.90 / 21.71` | `1,455 KB` (`61.7 MB/s`) | `93 / 0` | `153 / 1,737 / 23.0` |
| **S5_Town_0.67x** | `0.670` (`4048×1821`) | **21.8** | `45.69 / 46.26 / 52.11 / 57.55` | `1.79 / 6.53` (`2.73×`) | `31.52 / 36.37` | `3,276 KB` (`74.5 MB/s`) | `112 / 0` | `297 / 3,921 / 23.0` |

### 3B. Exact Draw & Update Subsystem Breakdown (`.NET 11.0.0` CoreCLR ARM64)

| Subsystem | S1 Farm 1.0x | S2 Farm 0.67x | S3 Farm 2.0x | S5 Town 1.0x | S5 Town 0.67x | `.NET 9 → .NET 11` Speedup (`S2`) |
|---|---:|---:|---:|---:|---:|---:|
| **`Game1.Draw` Total** | **18.09 ms** | **34.76 ms** | **7.95 ms** | **15.90 ms** | **31.52 ms** | **2.39×** |
| ↳ **`CPA.SpriteBatch.AfterDraw`** | **5.82 ms** (`4,068` calls, `1.67 MB/f`) | **12.98 ms** (`9,151` calls, `3.80 MB/f`) | `2.24 ms` (`1,643`, `0.66 MB/f`) | `5.35 ms` (`3,372`, `1.30 MB/f`) | **12.19 ms** (`7,739`, `3.06 MB/f`) | **3.38×** |
| ↳ `xTile.Layer.DrawNormal` *(10 calls/f)* | `9.51 ms` | **`21.05 ms`** | `3.15 ms` | `11.10 ms` | **`24.49 ms`** | **2.57×** |
| ↳ `XnaDisplayDevice.DrawTile` | `7.55 ms` (`3,658`) | **`18.08 ms`** (`8,949`) | `2.10 ms` (`1,113`) | `9.17 ms` (`4,302`) | **`21.45 ms`** (`9,474`) | **2.77×** |
| ↳ **`DR.DrawNormalPre+Post`** *(20 calls/f)* | `3.28 ms` | **`5.88 ms`** | `1.35 ms` | `2.98 ms` | **`5.26 ms`** | **1.59×** |
| ↳ **`GameLocation.draw`** *(objs=1,993 Farm)* | `1.95 ms` | **`4.20 ms`** | `0.86 ms` | `0.44 ms` | `0.54 ms` | **3.13×** |
| ↳ **`GameLocation.drawAboveFr`** *(tf=621)* | `1.32 ms` | **`2.04 ms`** | `0.76 ms` | `0.26 ms` | `0.62 ms` | **2.39×** |
| ↳ `GameLocation.drawWater` *(2 calls/f)* | `0.30 ms` | `0.41 ms` | `0.03 ms` | `0.05 ms` | `0.06 ms` | **3.10×** |
| ↳ **`SpriteBatcher.DrawBatch`** *(60 calls/f)* | `2.07 ms` | **`3.50 ms`** *(maxBatch 1,869)* | `1.06 ms` | `1.49 ms` | `2.57 ms` | **1.54×** |
| ↳ **`SpriteBatcher.FlushVA`** *(client-side GLES)* | `1.64 ms` (`317`) | **`2.53 ms`** (`572` flushes) | `0.86 ms` (`158`) | `1.14 ms` (`169`) | `1.84 ms` (`315`) | **1.50×** *(GLES-bound)* |
| ↳ `Game1.renderScreenBuffer` | `0.53 ms` | `0.63 ms` | `0.59 ms` | `0.57 ms` | `0.60 ms` | **1.17×** *(GPU-bound)* |
| **`Game1.UpdateLocations`** *(440 maps, 328 empty)* | `1.93 ms/tick` | **`2.54 ms/tick`** (`28.6 KB/tick`) | `2.25 ms/tick` | `1.66 ms/tick` | `1.52 ms/tick` | **1.57×** |
| **`SMAPI Watchers` (Update+Snap+Reset)** | **`2.73 ms/tick`** | **`2.59 ms/tick`** (`26.2 KB/tick`) | `2.82 ms/tick` | `2.59 ms/tick` | `2.35 ms/tick` | *2× duplicate bug!* |
| ↳ `SMAPI Watchers.Update` | `1.502 ms` (`23.05 KB`) | `1.385 ms` (`23.05 KB`) | `1.633 ms` | `1.461 ms` | `1.259 ms` | — |
| ↳ `SMAPI WatcherSnapshot` | `0.749 ms` (`2.27 KB`) | `0.740 ms` (`2.27 KB`) | `0.738 ms` | `0.713 ms` | `0.684 ms` | — |
| ↳ `SMAPI Watchers.Reset` | `0.482 ms` (`0.86 KB`) | `0.468 ms` (`0.86 KB`) | `0.444 ms` | `0.419 ms` | `0.410 ms` | — |
| **Unaccounted Mali GPU/Swap + GC Gap** | `~12.6 ms/f` | **`~12.6 ms/f`** | `~6.2 ms/f` | `~5.8 ms/f` | `~9.3 ms/f` | 23 RT switches + Gen0 GC |

### 3C. Top Mod Event Handlers & Warp Spikes (`.NET 11.0.0` CoreCLR ARM64)

| Event :: Mod | S1 (incl. 1 Warp) | S2 Farm 0.67x | S4 PinchZoom (4s) | S5 Town 0.67x | Code-Verified Root Cause |
|---|---|---|---|---|---|
| **`Display.WindowResized::Dynamic Reflections`** | — | — | **`2,018.2 ms` tot (`100.9 ms/f`, `max 516.9 ms`)** | — | Destroys & reallocates 14 full-res GL FBOs every pinch frame |
| **`Player.Warped::Content Patcher`** | **`492.56 ms`** (`max 492.6 ms`) | — | — | — | 52+ `IsOutdoors` `EditImage` `CopyFromTexture` (`glReadPixels`) + 40+ global token scan + FUSE `File.Exists` + predicate `InvalidateCache` |
| **`Player.Warped::Dynamic Reflections`** | **`109.51 ms`** (`max 109.5 ms`) | — | — | — | `LoadMapPreset` (130k tile scan) + sunny-day `PuddleManager` (22.1k tiles) + uncached `Mirrors` |
| **`Display.WindowResized::NPC Map Locations`** | — | — | **`98.67 ms` tot (`4.93 ms/f`, `677 KB/f`)** | — | Calls `UpdateMarkers(true)` + `UpdateFarmBuildingLocations()` every pinch frame |
| **`Player.Warped::East Scarp: C#`** | **`46.22 ms`** | — | — | — | First-warp lazy load of `Mods/EastScarp/LocationMetadata` |
| **`GameLoop.UpdateTicking::SpaceCore`** | `51.0 ms` (`306 µs/f`, `30 KB/f`) | `62.4 ms` (`636 µs/f`, **`58 KB/f`**) | `13.0 ms` (`71 KB/f`) | `54.7 ms` (`418 µs/f`, `48 KB/f`) | `VanillaAssetExpansion` 9+ allocs/tick + `Game1.content.Load` spikes |
| **`GameLoop.UpdateTicked::NPC Map Locations`** | `48.1 ms` (`max 6.07 ms`, `41 KB/f`) | `50.0 ms` (`max 5.22 ms`, **`76 KB/f`**) | `12.5 ms` (`102 KB/f`) | `53.1 ms` (`max 6.04 ms`, `62 KB/f`) | Scans all 440 locations even with minimap & map closed (`Context.IsMainPlayer == true`) |
| **`Display.RenderedHud + RenderingHud + UpdateTicked::UI Info Suite 2 Alt`** | `93.8 ms` combined (`561 µs/f`) | `69.3 ms` combined (`707 µs/f`, `29 KB/f`) | `24.3 ms` | `79.3 ms` combined (`605 µs/f`) | 21× `UpdateTicked` + 21× `RenderingHud`; `ShowItemEffectRanges` boxes 3 `HashSet` enumerators/f when empty |
| **`GameLoop.TimeChanged::Content Patcher`** | — | **`23.77 ms`** single spike | — | — | Scans all 25,000+ patches every 10 in-game minutes |
| **`GameLoop.UpdateTicking::Sword and Sorcery`** | `18.1 ms` (`109 µs/f`) | **`20.6 ms` (`210 µs/f`)** | `4.3 ms` | `19.9 ms` (`152 µs/f`) | Calls `GetApi<ISpaceCoreApi>` (Pintail) + `eventsSeen.Any(...)` + 5× `GetCustomSkillLevel` **60×/sec!** |
| **`GameLoop.UpdateTicked::Part of the Community`** | `11.5 ms` (`69 µs/f`) | **`10.1 ms` (`103 µs/f`)** | `2.2 ms` | `9.1 ms` (`70 µs/f`) | Calls `farmer.getChildren().Count` (`new List<Child>()` **60×/sec!**) + 2 string allocs/NPC/tick |

### 3D. Boot & Save-Load Comparison (`.NET 9` Mono vs `.NET 11.0.0` CoreCLR, Real Phone ARM64)

| Phase / Metric (`RWYL8D8LLB7T8LNF`) | `.NET 9` Mono ARM64 | **`.NET 11.0.0` CoreCLR ARM64** | Change |
|---|---:|---:|---|
| **Boot `ContentPatcher` Tick 1** | `23.72 s` | **`11.89 s`** | **2.00× faster (-11.8s)** |
| **Boot `ModContent.LoadImage`** (662 images) | `982 ms` (`SkiaSharp 2.88.9`) | **`644 ms`** (`SkiaSharp 3.119.4`) | **-34% (-338 ms)** |
| **Boot `Mod.Entry`** (51 mods) | `9.60 s` | `11.57 s` | RyuJIT first-time compile of ~400 Harmony detours |
| **Boot `GameLaunched`** | `4.14 s` | **`3.43 s`** | **-17%** (`Sword & Sorcery` `111` `[HarmonyPatch]` classes) |
| **Save Load `UpdateTicked` Tick 1 (`Automate`+mods)** | `7.55 s` | **`3.24 s`** | **2.33× faster (-4.3s)** |
| **Save Load `LoadStageChanged` (`ContentPatcher`)** | `3.19 s` | **`2.87 s`** | **-10%** (3× redundant `PropagateTexture`) |
| **Save Load `DayStarted` (`FTM`+mods)** | `4.37 s` | `5.19 s` | Dominated by `FTM` `TMXLoader` reflection scan + flash re-writes |
| **Save Load `ModContent.LoadImage`** (312 images) | `1.92 s` | **`1.78 s`** | Needs `LoadStageChanged` texture coalescing |
| **Total Save Load (Cold Post-APK / Warm)** | `~54–60 s` | **`35 s` cold (`509` map misses = `15.3s` `TMXFormat`) / `~20 s` warm** | **~2.7× faster warm** |

---

## 4. Baseline C-Emu — Emulator `.NET 11.0.0` CoreCLR `x86_64` Summary (`RedmiNote13ProPlus_API35_x86_64`)

| Scenario (`x86_64` KVM) | `.NET 9` Mono FPS | **`.NET 11` CoreCLR FPS** | Frame avg / p50 / max (ms) | Draw avg (ms) | `CPA.AfterDraw` (ms) | Heap (MB) |
|---|---:|---:|---:|---:|---:|---:|
| **S1_Farm_1.0x** | `31.5` | **`53.4`** | `18.65 / 16.81 / 62.34` | `7.27` | `2.56` (`2.02 MB/f`) | **`1,711 MB`** *(was `2,450 MB`!)* |
| **S2_Farm_0.67x** | `15.3` | **`20.5`** | `48.61 / 39.33 / 101.04` | `15.52` | `5.87` (`3.89 MB/f`) | `1,715 MB` |
| **S3_Farm_2.0x** | `54.9` | **`55.7`** | `17.88 / 16.88 / 64.81` | `3.31` | `1.06` (`0.70 MB/f`) | `1,712 MB` |
| **S5_Town_0.67x** | `20.0` | **`25.0`** | `39.73 / 25.78 / 81.87` | `11.21` | `4.06` (`3.10 MB/f`) | `1,744 MB` |

---

## 5. Key Audit Correction Recorded (Replacing Pre-Research Assumption)

- **Corrected `SCore.RaiseRenderEvent` RT-Switch Diagnosis:**
  - Early static notes hypothesized `SCore.RaiseRenderEvent` caused extra `uiScreen` RT switches on 22 `RenderSteps`/frame.
  - Final deep decompilation of `SGame.ShouldDrawOnBuffer()` (`smapi/src/SMAPI/Framework/SGame.cs:223-235`) proved `ShouldDrawOnBuffer()` **ALWAYS returns `true` whenever `Context.IsWorldReady`**, so `GraphicsDevice.RenderTargetCount == 1` in-world and `SCore.RaiseRenderEvent` performs **0 RT switches in-world**!
  - All **23** measured RT switches/frame have now been traced 1-by-1 to their exact call sites in [02-engine-and-monogame.md](./02-engine-and-monogame.md): **`2` (`Game1.Draw` initial `uiScreen` clear) + `8` (`DynamicReflections` 4 reflection passes) + `12` (`Game1._draw` UI ping-pong incl. `drawMouseCursor` 0-draw switch!) + `1` (`renderScreenBuffer` → `null`) = `23`!**

---

## 6. Historical Archive: Pre-`.NET 11` Mono Baselines (A & B)

<details>
<summary>Baseline B — Real Phone `.NET 9` Mono 9.0.14 ARM64 (`8022d333`)</summary>

| Scenario | Avg FPS | Frame avg / p95 / max (ms) | Update avg (Updates/f) | Draw avg (ms) | `CPA.AfterDraw` (ms / MB) | `xTile.DrawNormal` | Alloc/f | Gen0 (5s) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| **S1_Farm_1.0x** | `11.4` | `86.8 / 104.3 / 109.0` | `4.74` (`5.14×`) | `47.18` | `22.27` (`2.34 MB`) | `27.49` | `2,527 KB` | `44` |
| **S2_Farm_0.67x** | `7.2` | `134.8 / 164.5 / 217.4` | `4.66` (`6.78×`) | `83.24` | `43.86` (`4.52 MB`) | `54.03` | `4,770 KB` | `50` |
| **S3_Farm_2.0x** | `25.4` | `39.2 / 57.4 / 144.7` | `4.64` (`2.34×`) | `20.24` | `8.18` (`0.79 MB`) | `8.07` | `948 KB` | `36` |
| **S4_PinchZoom** | `5.0` | `181.3 / 475.7 / 475.7` | `4.95` (`4.00×`) | `44.67` | — | — | `2,290 KB` | `16` |
| **S5_Town_1.0x** | `16.0` | `62.3 / 81.7 / 84.1` | `3.59` (`3.71×`) | `36.35` | — | — | `1,825 KB` | `42` |
| **S5_Town_0.67x** | `8.2` | `120.8 / 137.2 / 167.8` | `3.53` (`6.93×`) | `75.24` | `39.16` (`3.80 MB`) | `63.52` | `4,016 KB` | `48` |

</details>

<details>
<summary>Baseline A — Emulator `.NET 9` Mono 9.0.14 `x86_64` (`8022d333`)</summary>

| Scenario | Avg FPS | Frame avg / max (ms) | Draw avg (ms) | `CPA.AfterDraw` (ms / MB) | Alloc/f | Gen0 (5s) |
|---|---:|---:|---:|---:|---:|---:|
| **S1_Farm_1.0x** | `31.5` | `31.6 / 49.9` | `17.94` | `10.32` (`2.40 MB`) | `2,575 KB` | `106` |
| **S2_Farm_0.67x** | `15.3` | `64.8 / 142.1` | `37.11` | `23.04` (`4.62 MB`) | `4,856 KB` | `100` |
| **S3_Farm_2.0x** | `54.9` | `18.1 / 41.1` | `7.28` | `3.93` (`0.83 MB`) | `954 KB` | `68` |
| **S4_PinchZoom** | `9.1` | `106.8 / 213.5` | `19.92` | — | `2,411 KB` | `30` |
| **S5_Town_1.0x** | `42.4` | `23.5 / 44.0` | `14.37` | — | `1,817 KB` | `100` |
| **S5_Town_0.67x** | `20.0` | `49.6 / 112.9` | `32.73` | `19.88` (`3.81 MB`) | `4,081 KB` | `107` |

</details>

---

## 6. Final Verified Results — Waves 0–4 Release ARM64 APK (`RWYL8D8LLB7T8LNF`)

> **Tested Build:** `dist/SDV-VeryExpanded-ve-1.0-c00b1ef4-76d393e0-Release-arm64.apk` (`.NET 11.0.0` CoreCLR ARM64, **Dynamic Reflections Mobile-Lite ON by default**, `0 ERROR`, `0 Harmony Warning`, visually crisp verified screenshots).

### 6A. In-Game FPS, Draw Time & Memory Progression (Real Phone ARM64)

| Scenario (`RWYL8D8LLB7T8LNF`) | `.NET 9` Mono | Wave 0 (`.NET 11`) | Wave 1 *(DR Off)* | **Final APK (W1–W4, DR Mobile-Lite ON)** | Speedup vs Mono |
|---|---:|---:|---:|---:|---|
| **S1 FarmRiver `1.0x`** (`2712×1220`) | `11.4 FPS` (`47.2 ms`) | `27.8 FPS` (`18.1 ms`) | `54.9 FPS` (`6.62 ms`) | **`59.8 FPS`** (`Draw 6.25 ms`, `RT=6`, `DR=0.94 ms`) | **5.25× FPS**, Draw **-87%** |
| **S2 FarmRiver `0.67x`** (`4048×1821`) | `7.2 FPS` (`83.2 ms`) | `16.2 FPS` (`34.8 ms`) | `60.0 FPS` (`8.79 ms`) | **`60.0 FPS`** (`Draw 9.75 ms`, `max 24.4 ms`, `RT=6`) | **8.33× FPS**, Draw **-88%** |
| **S3 Farm `2.0x`** (`1356×610`) | `25.4 FPS` (`20.2 ms`) | `58.9 FPS` (`7.95 ms`) | `60.1 FPS` (`3.86 ms`) | **`60.0 FPS`** (`Draw 4.51 ms`, `p99 19.75 ms`) | **60 Hz cap** |
| **S4 Pinch-Zoom** (4s continuous) | `5.0 FPS` (`max 476 ms`) | `4.9 FPS` (`max 670 ms`) | `59.5 FPS` (`max 26.6 ms`) | **`59.9 FPS`** (`max 28.8 ms`, `DR.LoadRenderers=0`) | **12.0× FPS**, -96% hitch |
| **S5 Town `1.0x`** *(no water in view)* | `16.0 FPS` (`36.4 ms`) | `40.5 FPS` (`15.9 ms`) | `60.0 FPS` (`4.70 ms`) | **`60.1 FPS`** (`Draw 3.76 ms`, `RT=4`, `DR=0.063 ms`) | **3.76× FPS**, Draw **-90%** |
| **S6 Town `0.67x`** *(river visible)* | `8.2 FPS` (`75.2 ms`) | `21.8 FPS` (`31.5 ms`) | `60.0 FPS` (`6.98 ms`) | **`59.2 FPS`** (`Draw 8.30 ms`, `p50 16.57 ms`, `RT=6`) | **7.22× FPS**, Draw **-89%** |

### 6B. Warps, Boot, Save Load & Memory Summary

| Metric (`RWYL8D8LLB7T8LNF`) | Wave 0 (`.NET 11`) | **Final Release APK (W1–W4)** | Gain |
|---|---:|---:|---|
| **Warp: `Player.Warped::Content Patcher`** | `492.56 ms` | **`33.5 ms` avg** (`max 52.55 ms`, 5 warps) | **14.7× faster (-93%)** |
| **Warp: `Player.Warped::Dynamic Reflections`** | `109.51 ms` | **`9.0 ms` avg** (`max 26.44 ms`) | **12.1× faster (-92%)** |
| **Warp: `Player.Warped::East Scarp`** | `46.22 ms` | **`< 2 ms`** *(pre-warmed on SaveLoaded)* | **>20× faster** |
| **Warm Boot to Title** | `~35 s` (`~48 s` Mono) | **`25 s`** (`51/51` RewriteCache hits, `0` DLL rewrites) | **-10 s vs W0 (-23 s vs Mono)** |
| **Save Load `LoadStageChanged` (`CP`)** | `2.87 s` | **`1.79 s`** *(coalesced texture propagation)* | **-38% (-1.08 s)** |
| **Save Load `DayStarted` (`FTM`+mods)** | `5.19 s` | **`4.30 s`** *(FTM 2.33s spawning 1,545 objs)* | **-17% (-0.89 s)** |
| **Managed Heap (In-Game)** | `~2,550 MB` | **`1,866–1,884 MB`** *(streaming XML + List<IPatch>)* | **-670 MB RAM (-26%)** |
| **Alloc / Frame (`S2 Farm 0.67x`)** | `4,125 KB/f` (`104` Gen0) | **`75.4 KB/f`** (`7` Gen0, `0` Gen1/Gen2) | **-98.2% GC churn** |
| **SMAPI Watchers / Tick** | `2.59 ms` (`26.2 KB`) | **`0.077 ms`** (`0.23 KB`) | **33.6× faster** |
| **Post-APK Bundle Provisioning** | Always re-extracts 14k files | Split `smapiSha256` / `modpackSha256` + content-hash `FastMapCache` & `RewriteCache` | **0 misses on SMAPI updates** |

---

## 7. Wave 5 Boot & Save-Load Optimization Results (Real Phone `RWYL8D8LLB7T8LNF`, Release ARM64)

> **Tested Build:** `dist/SDV-VeryExpanded-ve-1.0-433a4716-716c5c13-Release-arm64.apk` (`TieredCompilation` + QuickJIT enabled, Vanilla pre-compiled `SaveGameSerializer` fast-path + `OnUnknownElement` custom properties in `SpaceCore`, lossless `ContentConfigBinaryCache`, flat CP parallel loader, extended `LazyTilesheetOptimizer` for `Load_ReadSave` & `FTM DayStarted`, `ModContentManager` tilesheet cache, unchanged-mods malicious scan skip). `0 ERROR`, `0 WARN`.

### 7A. Boot & Save-Load Real-Phone Comparison (`test_456349352`, Day 2 Spring Y1)

| Phase / Metric (`RWYL8D8LLB7T8LNF`) | Before Wave 5 (`phone_final_smapi.log`) | **Wave 5 (`phone_w5_boot2` + `phone_w5_saveload1`)** | Gain |
|---|---:|---:|---|
| **SMAPI Boot to Title** (`Log start → BOOT_TO_TITLE`) | `39 s` (`16:59:24 → 17:00:03`) | **`28 s`** (`19:22:04 → 19:22:32`, `31s` wall-clock) | **-11 s (-28%)** |
| ↳ `Mod.Entry` (51 mods) | `13,045 ms` | **`9,456 ms`** *(TieredCompilation QuickJIT)* | **-3.59 s (-28%)** |
| ↳ `Content Patcher` Tick 1 | `11,818 ms` | **`8,260 ms`** *(`1,195/1,195` `.cpbin` hits, 0 misses)* | **-3.56 s (-30%)** |
| ↳ `GameLaunched` | `3,897 ms` | **`2,864 ms`** | **-1.03 s (-27%)** |
| **SMAPI Save Load** (`Load_ReadSave → SAVE_LOAD_TO_FARMHOUSE`) | `34 s` (`17:00:03 → 17:00:37`) | **`23 s`** (`19:23:58 → 19:24:21`, `26s` wall-clock) | **-11 s (-32%)** |
| ↳ `Load_ReadSave` (`DeserializeProxy<SaveGame>`) | `14,830 ms` (`14,757 ms` proxy) | **`7,261 ms`** (`5,823 ms` Vanilla fast-path) | **-7.57 s (2.5× proxy)** |
| ↳ `DayStarted` (`FTM` + mods) | `4,300 ms` (`FTM 2,330 ms`) | **`2,674 ms`** (`FTM 1,489 ms`, `UB 217 ms`, `UIS2A 264 ms`) | **-1.63 s (-38%)** |
| ↳ `FixTilesheets` (`527` maps, `0` misses) | `495 ms` | **`195 ms`** | **-61%** |
| **Total Boot + Save Load (SMAPI Time)** | **`73 s`** (`39s + 34s`) | **`51 s`** (`28s + 23s`, `57s` wall-clock) | **-22 s (-30% E2E!)** |

### 7B. TieredCompilation In-Game Verification (`RWYL8D8LLB7T8LNF`)

- `W5_Phone_Farm10` (`1.0x` + bush behind Shipping Bin): **`59.6 FPS`**, `Draw 4.92 ms`, `Alloc 72.6 KB/f`, `0 ERROR / 0 WARN`, bush Z-fighting fix visually verified solid.
- `W5_Phone_Farm067` (`0.67x`): **`59.6 FPS`**, `Draw 4.96 ms`, `Alloc 68.2 KB/f`.
- `W5_Phone_Town10` (`1.0x`): **`60.1 FPS`**, `Draw 3.57 ms`, `Alloc 52.7 KB/f`.
- Emulator (`RedmiNote13ProPlus_API35_x86_64`) Warm Boot #2: **`18s` wall-clock** (`15s` SMAPI, `1,195` CP cache hits), `W5_Tiered_Town` **`59.6 FPS`** (`Draw 1.41 ms`).
