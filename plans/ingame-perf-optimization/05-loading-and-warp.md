# Boot, Save-Load, QuickSave & Map Warp Performance Audit (`.NET 11.0.0` CoreCLR ARM64)

> **13/12/2026 · SVVE 1.0.3** — [Kế hoạch giảm thời gian chờ](./08-latency.md) · [Dữ liệu khảo sát](./07-scout-1.0.3.md). Các số đo và đề xuất bên dưới thuộc những bản trước. Ưu tiên vào menu, tải save và chuyển bản đồ.

> **Scope:** Map Warp freeze (`~650 ms/warp`), Warm Boot (`ContentPatcher` Tick 1 `11.89s`, `Mod.Entry` `11.57s`, `GameLaunched` `3.43s`), Save Load (`~20s` warm / `35s` cold post-APK), and QuickSave Restore/Write on `Redmi Note 13 Pro+` (Dimensity 7200-Ultra `[2× Cortex-A715 + 6× Cortex-A510]`, Android 15 FUSE).  
> **Prior Work Already Shipped:** `FastMapCache` (RLE binary map cache + parallel preload), `LazyTilesheetOptimizer` (defers unused tilesheets/portraits/NPC sprites during `loadForNewGame`/`loadDataToLocations`), `ContentPatcherAnimationsOptimizer` (`CollectPatches` `1,700ms → 15ms`), batched `AudioCue` loader, `.NET 11.0.0` CoreCLR RyuJIT (`2.0×–2.7×` speedup over `.NET 9` Mono!).

---

## 1. Map Warp Freeze (`>650 ms` on Every Map Transition → Target `< 40 ms`)

### W1. `Player.Warped::Content Patcher` (`492.56 ms` Measured on `.NET 11` Phone!)
**Call Chain:** `ModEntry.OnWarped` → `ScreenManager.OnWarped()` (`ScreenManager.cs:197`) → `UpdateContext(ContextUpdateType.OnLocationChange)` (`ScreenManager.cs:234`) → `TokenManager.UpdateContext` + `PatchManager.UpdateContext` → `ContentCoordinator.InvalidateCache` → `CoreAssetPropagator.Propagate`.

**Four Compounding Code-Verified Root Causes:**
1. **1,065 `OnLocationChange` Patches Triggering ~52+ Synchronous `Texture2D` Rebuilds + `glReadPixels` GPU Stalls (~300–400 ms on Indoors↔Outdoors Warps):**
   - `mods-content/` contains **1,065** `"Update": "OnLocationChange"` patches (`SVE = 653`, `RSV = 147`, `East Scarp = 50`, `Sword & Sorcery = 44`, `Eli & Dylan = 32`).
   - Largest single offender: `SVE/code/Items/BigCraftables.json` alone has **208** `EditImage` patches (`52` BigCraftables × `4` seasons) with `"When": { "Season": "...", "IsOutdoors": true }, "Update": "OnLocationChange"` (plus `Seasonal Cute Characters`, `RSV Seasonal Outfits`, `SVE` `Critters`/`Galdora`/`MapPatches`/`EnchantedGrove`).
   - Every indoors↔outdoors warp (`FarmHouse ↔ Farm`, `Town ↔ shop`) flips `IsOutdoors`, invalidating ~52+ cached `Texture2D`s.
   - `CoreAssetPropagator.PropagateTexture` (`CoreAssetPropagator.cs:195-245`) synchronously reloads each texture (`useCache: false`, PNG decode + `EditImage` + GL upload) and calls `texture.CopyFromTexture(newTexture.Value)` → **`Texture2DRewriter.FixCopyFromTexture` (`Texture2DRewriter.cs:125-153`) calls `other.GetData(Color[])` (FULL Mali-G610 `glReadPixels` GPU→CPU pipeline stall!) + 6 reflection calls + `dstTexture.SetData(...)` (2nd GL upload!)** — **~52 times synchronously on a single warp!!**
2. **Full Global Token Recomputation (`TokenManager.UpdateContext`, `TokenManager.cs:123-153`):**
   - Even on `OnLocationChange`, `TokenManager` still updates **ALL 40+ global tokens** + all 55+ packs' `ModTokenContext`:
     - `VillagerHeartsValueProvider` & `VillagerRelationshipValueProvider` (`TokenSaveReader.cs:468-487, 733-774`) run `GameStateQuery.CheckConditions(CanSocialize)` on ~200+ NPCs AND scan **all 440 locations' `characters`**, cloning `SortedDictionary`s!
     - `WeatherValueProvider` calls `TokenSaveReader.GetContexts()` (`TokenSaveReader.cs:321-336`) iterating **all 440 locations + building interiors**!
     - 15+ `PerPlayerValueProvider`s (`HasReadLetter`, `HasFlag`, `HasSeenEvent`, `HasCaughtFish`, `HasCookingRecipe`, etc.) allocate new `InvariantSet` copies of 500–2,000 strings and run `SetEquals` on every warp!
     - In `ModTokenContext.UpdateContext` (`ModTokenContext.cs:241-277`), any dynamic token touching `LocationName`/`IsOutdoors`/`LocationContext` inside `InterdependentTokens` triggers `resetDynamicTokens = true` — resetting & re-evaluating EVERY dynamic token in that pack!
3. **Raw Android FUSE `File.Exists()` Syscalls (`Patch.NormalizeLocalAssetPath`, `Patch.cs:476-481`):**
   - Calls `File.Exists(fullPath)` / `File.Exists($"{fullPath}.xnb")` instead of `this.ContentPack.HasFile(newPath)` (O(1) in-memory `HashSet`).
4. **O(AllCachedAssets + 440 Locations) Predicate Invalidation Scan (`ContentCoordinator.cs:369-438`):**
   - `PatchManager.cs:393` passes a predicate lambda to `InvalidateCache`, which iterates **every cached asset in every `IContentManager`** (calling `ParseAssetName` + allocating `new AssetInfo(...)` thousands of times!) + scans all 440 `Game1.locations`.

**Exact Solutions (`492.56 ms → ~15–35 ms`, saving ~460 ms/warp!):**
1. **Scoped `TokenManager.UpdateContext(ContextUpdateType)`:** On `OnLocationChange`, ONLY update location-sensitive tokens (`LocationName`, `LocationUniqueName`, `LocationContext`, `IsOutdoors`, `LocationOwnerId`, `HasVisitedLocation`, + mod-provided tokens). Cache `TokenSaveReader.GetContexts()` & `GetSocialVillagerNames()` per day / location-list change; guard `PerPlayerValueProvider` with Netcode collection `Count`/version fast-checks.
2. **Direct Key-Set `InvalidateCache(IReadOnlySet<IAssetName>)`** in `ContentCoordinator` (O(N) lookup in `BaseContentManager.ContentCache`, 0 full-cache scan, 0 `AssetInfo` allocs).
3. **Zero-Readback `CopyFromTexture` + Deferred Off-Screen Texture Propagation:**
   - Pass CPU `IRawTextureData` directly into `CopyFromTexture` (or GPU FBO blit / `glCopyImageSubData`), cache reflection setters as delegates → **0 `glReadPixels` GPU stalls!**
   - For invalidated textures NOT referenced by the active map/inventory/UI (e.g., SVE's 52 `BigCraftables` when none are placed in `e.NewLocation`), evict from cache (lazy reload on demand) or defer propagation 2–3/tick in background! Saves **~300–400 ms** on every `FarmHouse ↔ Farm` and `Town ↔ Interior` warp!
4. **Replace `File.Exists` with `this.ContentPack.HasFile`** in `Patch.NormalizeLocalAssetPath` (`Patch.cs:476-481`).

---

### W2. `Player.Warped::Dynamic Reflections` (`109.51 ms` → `< 2 ms` or `0 ms` if disabled)
- **Root Causes (`DynamicReflections.OnWarped:420-442`):**
  1. `TileManager.LoadMapPreset(e.NewLocation, resetCache: true)` discards cache and rescans **all 6+ layers × up to 170×130 tiles = 130,000+ tile checks** on EVERY warp!
  2. `PuddleManager.GenerateByPercentage` scans all `22,100` tiles of `Back` layer writing `PuddleIndex = -1` and calling `isTileLocationTotallyClearAndPlaceable` + `doesTileHaveProperty("Diggable")` **EVEN ON SUNNY DAYS when `percentOfDiggableTiles == 0`!!**
  3. `SkyManager.GeneratePerTile` scans all `22,100` tiles a 2nd time calling `isWaterTile(i, j)` per tile.
  4. `DetectMirrorsForActiveLocation` rescans `"Mirrors"` layer on every warp without caching per `Map`.
- **Fixes (when DR enabled):** Short-circuit `PuddleManager.GenerateByPercentage` when `percent <= 0`; cache `TileManager.LoadMapPreset` and `DetectMirrorsForActiveLocation` per `Map` reference (`ConditionalWeakTable`); read `location.waterTiles` array directly in `SkyManager`.

---

### W3. `Player.Warped::East Scarp` (`46.22 ms` → `< 0.1 ms`)
- **Root Cause (`EastScarp.ModEntry.OnPlayerWarped:505`):** First warp lazily triggers `Game1.content.Load<Dictionary<string, LocationDataModel>>("Mods/EastScarp/LocationMetadata")` + ContentPatcher edits synchronously (~45 ms).
- **Fix:** Pre-warm `Mods/EastScarp/LocationMetadata` during `SaveLoaded` and ensure no `OnLocationChange` patch needlessly invalidates it.

---

## 2. Save Load & QuickSave (`~20s` Warm / `35s` Cold Post-APK → Target `~7–10s` Warm / `~8–12s` Cold)

### L1. SMOKING GUN — `SpaceCore` `SaveGamePatcher` `XmlDocument` DOM + `80 MB` `OuterXml` Double-Parse (`-4s to -8s` Save Load, `-50%` QuickSave, `-300 MB` Peak RAM!)
- **Code Proof (`mods-src/StardewValleyMods-Android/framework/SpaceCore/Patches/SaveGamePatcher.cs:357-395, 434-483`):**
  ```csharp
  XmlDocument doc = new();
  doc.Load(stream); // #1: Builds ~500,000+ XmlNode DOM tree (~250-400 MB RAM + Gen2 GCs!)
  OptimizedModNodeList modNodes = OptimizedModNodeList.LoadFromFile(filePath);
  if (modNodes.ModNodes.Any())
      SaveGamePatcher.RestoreModNodes(doc, doc, modNodes, "/1");
  using var reader = new XmlTextReader(new StringReader(doc.OuterXml)); // #2: Allocates 40-80 MB LOH string & re-parses!
  object? result = serializer.Deserialize(reader); // #3: Deserializes!
  ```
  - **EVEN WHEN `spacecore-serialization.json` IS COMPLETELY EMPTY OR MISSING**, `DeserializeProxy` STILL builds the 500,000-node `XmlDocument` DOM and allocates the 40–80 MB `doc.OuterXml` string!
  - `SerializeProxy` performs the exact same `MemoryStream → XmlDocument.Load → DOM walk → WriteContentTo` waste on every Save & QuickSave!
- **Exact Fix (We own `mods-src/.../SpaceCore`!):**
  1. **Zero-DOM Fast Path (`!modNodes.ModNodes.Any()`):** Stream `stream` directly into `XmlReader.Create(stream)` → `serializer.Deserialize(reader)`! Zero `XmlDocument`, zero 80 MB LOH string, zero double-parse!
  2. **Streaming Mod-Node Path (`modNodes.ModNodes.Any()`):** Wrap `XmlReader.Create(stream)` in a lightweight streaming `ModNodeInjectingXmlReader : XmlReader` tracking child element paths (`/1/2/...`) and splicing `modNode.XmlNode` inline without ever building an `XmlDocument`!
  3. **Streaming `SerializeProxy`:** `ModNodeExtractingXmlWriter : XmlWriter` that diverts only `xsi:type="Mods_*"` subtrees into `modNodes` on the fly.
- **Secondary Check (`.NET 11` `XmlSerializer` Mode):**
  - On `.NET 11` CoreCLR (`RuntimeFeature.IsDynamicCodeSupported == true`), `new XmlSerializer(baseType, types)` generates dynamic `TempAssembly` IL (`XmlSerializationReaderILGen`). Add a 1-line diagnostic log verifying `_isReflectionBasedSerializer == false` (ensuring `CustomPropertyInfo.FakePropertyInfo` does NOT silently fall back to `ReflectionXmlSerializer`!).
  - **Defer & Trim `SerializerManager.RunTaskInitializeSerializers()`:** Only pre-build `SaveGame` + `Farmer` on background threads **starting at Tick 2 (AFTER `ContentPatcher` Tick 1 finishes!)** so they finish cleanly on the Title Screen without fighting CP Tick 1 over the **2× Cortex-A715 big cores** (`-2s to -3s` Boot!). Lazy-init `GameLocation`, `DescriptionElement`, `legacyDescriptionElement` only if requested.

---

### L3. `Automate` Tick 1 Freeze (`~2.0s` CoreCLR → `~50 ms`)
- **Decompiled Root Cause (`Automate.dll`, `ModEntry.OnDayStarted` + `MachineManager.ReloadQueuedLocations`):**
  - `OnDayStarted` queues ALL **440+ locations** into `ReloadQueue`; on Tick 1, `ReloadQueuedLocations()` synchronously scans all 440 locations in a single frame!
- **Exact Safe Fix (Harmony optimizer in SMAPI):**
  1. Skip locations with zero `Objects`, zero `Buildings`, zero `TerrainFeatures`, and zero `JunimoHut`/connectors (~330 of 440 locations!).
  2. Process `Game1.currentLocation` + `"Farm"` + `"Greenhouse"` + `"Cellar"` immediately on Tick 1; drain remaining locations in batches of **15–20/tick** over the next ~0.3s.

---

### L4. `FarmTypeManager` `DayStarted` (`2.52s` → `~0.3s`, Saves `~2.2s` on Save Load & EVERY Morning!)
- **Decompiled Root Causes (`FarmTypeManager.dll` — THREE Bugs!):**
  1. **Uncached Negative Reflection Scan (`Utility.GetTypeFromName:2626-2660, 3106`):** Every unresolved `MapName` calls `GetTypeFromName("TMXLoader.TMXLoaderMod")`, which scans **all ~100 assemblies (~30,000+ types)** and **only caches non-null hits** — repeating the 30,000-type scan over and over because `TMXLoader` isn't installed!
  2. **Unconditional Flash Disk Re-Writes (`Utility.LoadFarmData:2681-2716`):** Re-serializes and overwrites **every FTM pack's `content.json`** (incl. SVE's `851 KB` `content.json`!) + `_SaveData.save` back to Android FUSE flash on EVERY `DayStarted`!
  3. **O(N²) `TileValidator.GetTile` (`lines 13369-13386`):** Calls `TileList.IndexOf(val)` + `TileList.Remove(val)` on lists of up to 20,000 tiles!
- **Exact Safe Fixes (Harmony optimizer in SMAPI):**
  1. Prefix `GetTypeFromName` with a `ConcurrentDictionary<string, Type?>` caching **`null` misses**!
  2. Suppress unchanged `content.json` writes during `LoadFarmData()`.
  3. Replace `TileValidator` `IndexOf`+`Remove` with swap-with-last O(1) removal.

---

### L5. `LoadStageChanged` 3× Texture Churn + `312` Eager `ModContent.LoadImage` Calls (`~4.9s` Combined → `~2.0–2.5s`)
- **Root Cause (`ScreenManager.cs:132-187` + `CoreAssetPropagator.cs:195-245`):**
  - `ContentPatcher.OnLoadStageChanged` runs `UpdateContext(All)` **THREE TIMES** during a single save load (`SaveParsed` → `SaveLoadedBasicInfo` → `Preloaded`) + a 4th time on `DayStarted`.
  - Each time, seasonal/save-dependent `EditImage` patches invalidate boot-cached textures (`springobjects`, `Craftables`, `Cursors`, `furniture`, `crops`, `Farmer/*`, `Buildings/*`), causing `CoreAssetPropagator.PropagateTexture` to decode the same `FromFile` PNGs and upload to GL **2–3× per save load**!
- **Exact Fix:** While `SaveGame.IsProcessing` / `LoadStage < LoadStage.Preloaded`, accumulate invalidated texture names into `PendingTexturePropagations` (or evict from cache) and execute `PropagateTexture` **ONCE** at `Preloaded`/`Loaded` (skipping unreferenced textures so they load lazily on demand). Saves **~2.5s** on Save Load!
- *(Note on `TrinketTinker`: `2.24s` on `.NET 9` Mono was first-time Newtonsoft contract JIT + Major GC on 4 small S&S JSONs [24.8 KB]; re-verify `.NET 11` CoreCLR timing via `DeepLoadProfiler` — expected ~50–150 ms.)*

---

### L6. `FastMapCache` (`509` Post-APK Misses = `15.3s` `TMXFormat`) & `RewriteCache` (`51` DLL Rewrites) → `0` Misses!
- **Root Cause (`BundleProvisioner.cs:170-228` + `FastMapCache.cs:233-239` + `AssemblyLoader.cs:111-124`):**
  1. `BundleProvisioner` tracks a single combined `bundleId` — even a SMAPI-only APK update re-extracts all 14,000+ files of `modpack.zip` **without restoring ZIP entry mtimes**, giving all 509 `.tmx`/`.tbin` files brand-new `LastWriteTimeUtc`!
  2. `FastMapCache.GetCachePath` hashes `file.LastWriteTimeUtc.Ticks` → **509/509 cache misses**!
  3. `AssemblyLoader.RewriteCacheStamp` includes `smapiTicks` + mod `LastWriteTimeUtc.Ticks` → all 51 mod DLLs rewritten on every APK update!
- **Exact Fixes:**
  1. **Split `smapiBundleId` vs `modpackBundleId`** in `.ve-bundle-state.json` (SMAPI-only updates skip `modpack.zip` completely!) + restore ZIP entry mtimes (`File.SetLastWriteTimeUtc`) on extraction.
  2. **Content-Hash `FastMapCache` Key:** Key `.xmap` by `FormatVersion | relativePath | file.Length | SHA256(first 4KB + last 4KB)` (ARM64 HW SHA2 = ~15 ms total for 509 maps!).
  3. **Parallel Cold `TMXFormat.Load`:** Decompilation of `TMXTile.TMXFormat` confirms `TMXFormat.Load(Stream)` is **100% stateless & thread-safe** (fresh `TMXParser` per call). On true first-ever cold boot, parse & write `.xmap` across **4–6 worker cores** while `Load_ReadSave` runs on core 0 → cuts true cold map load from **`15.3s → ~2.5–3.5s`**!
  4. **`RewriteCache`:** Key by explicit `RewriteEngineVersion` constant + `src.Length` + fast content hash instead of `smapiTicks`/mtime.

---

## 3. Cold Boot (`ContentPatcher` Tick 1 = `11.89s` → `~4.5–6.0s`, `< 3s` w/ Cache)

### L2. `ContentPatcher` Tick 1 Remaining Bottlenecks (`mods-src/ContentPatcher`)
*(Note: `GetContentPacks()` and top-level `LoadPatchesInParallel()` are already parallelized!)*
1. **`Patch.NormalizeLocalAssetPath` (`Patch.cs:476-481`):** Executes **15,000–30,000 raw Android FUSE `File.Exists()` syscalls** across worker threads contending on Android's single FUSE daemon lock (`~2–3.5s`) → replace with `this.ContentPack.HasFile(...)` (0 syscalls!).
2. **`SpaceCore` `SerializerManager` Big-Core Contention (`~2–3s`):** 5 parallel `XmlSerializer` `TempAssembly` IL-emit tasks saturate the phone's **2× Cortex-A715 big cores** right during CP Tick 1 → defer to Tick 2 (`L1`).
3. **Serial Nested `IncludePatch` Long Tail (`ScreenManager.cs:369-441`, `IncludePatch.cs:139-163`):** `SVE` has only 10 top-level `Include`s (6.69 MB JSON), `Sword & Sorcery` 17 (2.71 MB), and `RSV` 29 (incl. a single `993 KB` `Data/Events/Events.json`) running serially on 1 thread while other cores go idle → **sort/weight work items by file size** (start biggest files first on big cores), **recursively fan out nested `Include`s**, and wire `JsonHelper.PreloadJsonFileBytes` (`28.1 MB` across `1,654` files) in parallel during `Mod.Entry`/`GameLaunched`.
4. **Single-Threaded `PatchManager.CommitParallelBatch` (`PatchManager.cs:132-153`):** Runs **50,000+ `SortedSet<IPatch>` red-black tree insertions** (comparing `int[] IndexPath`) + 25,000 `ResolveTokensUsed` allocations sequentially on main thread → compute `ResolvedTokens` inside worker threads and replace `SortedSet<IPatch>` with `List<IPatch>` (appended in deterministic batch order; sort lazily only on dynamic mutation).
5. **Redundant Double `UpdateContext(All)` (`ScreenManager.Initialize:88, 118`) + Optional Wave 4b Binary/Utf8JsonReader Cache:** `Newtonsoft.Json` allocates 150–250 MB of transient `JToken` nodes parsing 28.1 MB of JSON (`~4–6s` on ARM64). Quick fixes #1–#4 cut **`11.89s → ~4.5–6.0s`**; an optional `Utf8JsonReader` or binary parsed `PatchConfig` cache (keyed by modpack fingerprint) cuts it to **`< 2.5–3.0s`**!

### Minor Boot Cleanup (`Mod.Entry = 11.57s`, `GameLaunched = 3.43s`, `662 LoadImage = 644 ms`)
- `SpaceCore.SerializationPatcher.cs:30, 121-122`: replace `AccessTools.TypeByName("System.Xml.Serialization.StructModel")` (full assembly scan!) with `typeof(XmlSerializer).Assembly.GetType(...)`.
- Optional background PNG pre-decode for known boot textures (`LooseSprites`/`UI`/`ModContent` icons) into one-shot `ConcurrentDictionary<string, RawTextureData>` (`-200–350 ms`).

---

## 4. Summary Priority Table (`.NET 11.0.0` CoreCLR ARM64, Redmi Note 13 Pro+)

| Priority | Target | Current (`.NET 11`) | Expected After Fix | Net Gain |
|---:|---|---:|---:|---:|
| **1** | **Map Warp** (`CP` 493ms + `DR` 110ms + `EastScarp` 46ms) | **`~650 ms/warp`** | **`~20–40 ms/warp`** | **~610 ms EVERY warp** |
| **2** | **Save Load XML** (`SpaceCore` `SaveGamePatcher` streaming + deferred `SerializerManager`) | **~10–15s XML + boot contention** | **~4–6s XML** | **-4s to -8s Save Load** (+50% QuickSave, -300 MB RAM) |
| **3** | **Boot `ContentPatcher` Tick 1** (`HasFile` + SpaceCore defer + nested/weighted parallel + `List<IPatch>`) | **`11.89 s`** | **`~4.5–6.0 s`** (`<3s` w/ cache) | **-6s to -9s Boot** |
| **4** | **Save Load `Automate` Tick 1** (empty-skip + 15–20/tick stagger) | **`~2.0 s`** | **`~50 ms`** | **-1.95s Save Load** |
| **5** | **Save Load `FTM` `DayStarted`** (`TMXLoader` neg-cache + skip flash writes + O(1) `TileValidator`) | **`2.52 s`** | **`~0.3 s`** | **-2.2s Save Load & every new day** |
| **6** | **Save Load `LoadStageChanged` + `312` `LoadImage`** (coalesce `PropagateTexture`) | **`~4.9 s` combined** | **`~2.0–2.5 s`** | **-2.5s Save Load** |
| **7** | **Post-APK `FastMapCache` + `RewriteCache`** (split bundle IDs + content-hash + parallel `TMXFormat`) | **`509` misses (`15.3s`) + `51` DLLs** | **`0` misses** (~3s true cold) | **-10s to -15s after every APK update** |
