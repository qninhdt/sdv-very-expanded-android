# .NET 11.0.0 (`net11.0-android` + CoreCLR) Migration — COMPLETED & VERIFIED (Wave 0)

> **Status:** **COMPLETED, BENCHMARKED & COMMITTED** on branch `spike/dotnet11-coreclr` (commit `9cdd5b28`, `+2,402 / -60,142` lines)  
> **Runtime:** `.NET 11.0.0` (`net11.0-android`, CoreCLR `libcoreclr.so` + `libclrjit.so` RyuJIT ARM64 & x64 + CoreCLR Workstation GC)  
> **Verification:** Clean build (`0 Error`, `0 XA0141`, `0 NU1703`, `0 NU1506`), clean boot (`116/116 mods`: `51/51` C# + `65/65` content packs, **`0 ERROR`, `0 WARN`, `0 ALERT`**), verified on BOTH `emulator-5554` (`x86_64`) and `Redmi Note 13 Pro+` (`RWYL8D8LLB7T8LNF`, ARM64 + Mali-G610 MC4, Android 15 / HyperOS).

---

## 1. Verified Real-Phone Benchmark Results (`Redmi Note 13 Pro+`, ARM64)

| Metric / Scenario | `.NET 9` Mono 9.0.14 | **`.NET 11.0.0` CoreCLR** | Verified Speedup |
|---|---:|---:|---:|
| **`S1_Farm_1.0x`** (`2712×1220`) | `11.4 FPS` (`Draw 47.18 ms`) | **`27.8 FPS`** (`p50 29.2 ms = 34.2 FPS`, `Draw 18.09 ms`) | **2.44× FPS / 2.61× Draw** |
| **`S2_Farm_0.67x`** (`4048×1821`) | `7.2 FPS` (`Draw 83.24 ms`) | **`16.2 FPS`** (`Draw 34.76 ms`) | **2.25× FPS / 2.39× Draw** |
| **`S3_Farm_2.0x`** (`1356×610`) | `25.4 FPS` (`Draw 20.24 ms`) | **`58.9 FPS`** (60 Hz cap! `Draw 7.95 ms`) | **2.32× FPS / 2.55× Draw** |
| **`S5_Town_1.0x`** (`2712×1220`) | `16.0 FPS` (`Draw 36.35 ms`) | **`40.5 FPS`** (`Draw 15.90 ms`) | **2.53× FPS / 2.29× Draw** |
| **`S5_Town_0.67x`** (`4048×1821`) | `8.2 FPS` (`Draw 75.24 ms`) | **`21.8 FPS`** (`Draw 31.52 ms`) | **2.66× FPS / 2.39× Draw** |
| **`CPA.SpriteBatch.AfterDraw`** (`S2`) | `43.86 ms/f` | **`12.98 ms/f`** | **3.38×** |
| **`GameLocation.draw`** (`S2`) | `13.14 ms/f` | **`4.20 ms/f`** | **3.13×** |
| **Boot `ContentPatcher` Tick 1** | `23.72 s` | **`11.89 s`** | **2.00× (-11.8s)** |
| **Boot `ModContent.LoadImage`** (662) | `982 ms` (`SkiaSharp 2.88.9`) | **`644 ms`** (`SkiaSharp 3.119.4`) | **-34%** |
| **Save Load `UpdateTicked` Tick 1** | `7.55 s` | **`3.24 s`** | **2.33× (-4.3s)** |
| **Save Load Total (Warm)** | `~54–60 s` | **`~20 s`** (`35 s` cold w/ 509 map misses) | **~2.7×** |
| **Managed Heap (Emulator `x86_64`)** | `2,450 MB` | **`1,711 MB`** | **-740 MB (-30%)** |

---

## 2. Final Implemented Architecture (How All 5 CoreCLR Hurdles Were Solved)

### 1. Native Android ARM64/x64 CoreCLR Harmony & `MonoMod.Core` (`AndroidCoreClrHarmonyInit.cs` + `libmm_exhelper.so`)
- **Packages:** Stable `Lib.Harmony.Thin 2.4.3` (100% binary compatible with all 51 prebuilt `0Harmony 2.x` mods!) + `MonoMod.Core 1.4.0-prerelease.4` (full `.NET 11` CoreCLR support, including `CORINFO_ASYNC_VERSION` fix).
- **Android Bionic OS Layer (`launcher/Launcher/Game/AndroidCoreClrHarmonyInit.cs`):**
  - Implemented `AndroidBionicSystem` extending `MonoMod.Core.Platforms.Systems.LinuxSystem` using Bionic libc P/Invokes (`__errno`, `mmap`, `mprotect`, `mincore`), registered via `PlatformTriple.SetPlatformTriple`.
  - Added 3-line Harmony prefix (`Prefix_MonoModExtensionsIs`) unwrapping `IModifierType` (`modreq(IsVolatile)`) on nested enum fields (fixed `MonoGameAndroidGameView._internalState` under `MonoMod.Utils 25.1`).
- **Native Exception Helper (`launcher/SharedLibs/native/mm_exhelper/`):**
  - Cross-compiled `libmm_exhelper.so` (`arm64-v8a` & `x86_64`, 16 KB ELF page-aligned, depending only on `libc.so` + `libdl.so`) with Android NDK r27c.
- **CoreCLR Runtime Configuration:**
  - Removed `<GenerateRuntimeConfigurationFiles>false</GenerateRuntimeConfigurationFiles>` (which previously blocked `IsCoreClrRuntime=true` embedding into `libxamarin-app.so`).
  - Configured `System.Runtime.TieredCompilation=false` (prevents Tier-0→Tier-1 re-JIT from invalidating Harmony detours while running all code at optimizing RyuJIT quality) and `Switch.System.Reflection.ForceInterpretedInvoke=false`.

### 2. Zero Binary Runtime Patching (`[IgnoresAccessChecksTo]` Replaced `patch-monosgen-*.py`!)
- Added `[assembly: IgnoresAccessChecksTo(...)]` to Launcher, SMAPI, and Cecil-injected into all rewritten mod assemblies inside `smapi/src/SMAPI/Framework/ModLoading/AssemblyLoader.cs`.
- **Deleted 22 obsolete `.NET 9` Mono files** (`libmonosgen-2.0.so` × 2, `patch-monosgen-arm64.py`, `patch-monosgen-x64.py`, old `SharedLibs/0Harmony` + `MonoMod.*`, `ReferenceAssemblies/MonoMod/*`) — **-60,142 lines removed!**

### 3. `.NET 11` APK Assembly Store v3 (`launcher/AssemblyStore/`)
- Updated `AssemblyStoreExplorer.cs`, `AssemblyStoreReader.cs`, and `AssemblyStoreAssembly.cs` to parse `.NET 11`'s `lib/<abi>/libassembly-store.so` (`XABA` format v3 + `XAZS` Zstd compression via `ZstdSharp.Port 0.9.1`) alongside Play Store Stardew Valley's `.NET 9` v2 store.

### 4. Full NuGet & Native 16KB Page-Size Modernization
- Upgraded all outdated dependencies:
  - `Xamarin.Essentials 1.7.7` → `Microsoft.Maui.Essentials 11.0.20` (`GlobalUsings.cs`)
  - `SkiaSharp 2.88.9` → `3.119.4` (also eliminated `libSkiaSharp.so` 16KB `XA0141` warning + `-34%` image decode time!)
  - `Xamarin.AndroidX.AppCompat 1.7.1.4` → `1.8.0`, `Newtonsoft.Json` → `13.0.4`, `Octokit` → `14.0.0`, `K4os.Compression.LZ4` → `1.3.9`, `ZstdSharp.Port` → `0.9.1`, `HtmlAgilityPack` → `1.13.1`, `Markdig` → `1.6.0`, `Pintail` → `2.9.2`.
  - Removed unused `Microsoft.Extensions.Configuration.UserSecrets 6.0.1` and duplicate `PackageVersion` entries.
- Rebuilt `launcher/Launcher/libs/arm64-v8a/liblwjgl_lz4.so` and `libstb_png_writer.so` with NDK r27c `-Wl,-z,max-page-size=16384` (**0 `XA0141` warnings!**).

### 5. CoreCLR & Mod Compatibility Fixes Shipped (`0 ERROR`, `0 WARN`)
- `TaskTool.cs`: Replaced non-volatile `while (!doneMainThread) {}` spin-loop (hoisted by CoreCLR RyuJIT) with `ManualResetEventSlim` + `try/finally`.
- `SMAPI.csproj` & `tools/build-smapi.sh`: Changed `PlatformTarget` to `AnyCPU` so the same `StardewModdingAPI.dll` runs on both `arm64-v8a` phones and `x86_64` emulators.
- `PlatformAssemblyMap.cs`: Fallback to `$"{assembly.GetName().Name}.dll"` when CoreCLR `FullyQualifiedName` returns `<Unknown>`.
- `AssemblyLoader.cs`: Cecil-inject `public float GetForcedScaleFactor() => -1f;` on mod types implementing `IMinigame` (fixed `Sword & Sorcery`).
- `Texture2DRewriter.cs` & `MapMethodToStaticMethodRewriter.cs`: Rewrite `OpCodes.Callvirt` → `OpCodes.Call` when targeting static replacements (fixed `UI Info Suite 2 Alternative` `DayStarted` + restored Calendar/Quest HUD buttons!).
- `smapi/src/SMAPI/Mobile/Mods/BETASFix.cs` + `AndroidPatcher.cs`: Fixed Harmony 2.4 `CodeMatcher.End()` off-by-one in `BETAS.Triggers.MonsterKilled.Transpiler`.
- Fixed 2 content pack warnings in `mods-content/East Scarp REMASTERED/East Scarp NPCs/content.json:1082` and `mods-content/TDIT - Portraits for East Scarp/content.json:86`.

---

## 3. Retired Pre-`.NET 11` Ideas (No Longer Needed)
- **Retired:** `SMAPI.FastEngine.dll` selective LLVM-AOT inversion — CoreCLR RyuJIT natively compiles ALL game, MonoGame, xTile, SMAPI, and mod IL to optimized ARM64 machine code!
- **Retired:** `MONO_GC_PARAMS` / Mono SGen 4 MB nursery tuning — CoreCLR Workstation GC manages the large heap natively (`-30%` heap footprint automatically!).
- **Retired:** `System.Private.Xml` LLVM-AOT exclusion workarounds — CoreCLR RyuJIT executes `System.Private.Xml` natively; remaining XML save-load latency is solved cleanly via streaming `SaveGamePatcher` in `SpaceCore` (Wave 3, [05-loading-and-warp.md](./05-loading-and-warp.md)).
