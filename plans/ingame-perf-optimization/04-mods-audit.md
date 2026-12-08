# Exhaustive Audit of All 51 C# Mods (53 DLLs) — `.NET 11.0.0` CoreCLR ARM64

> **Methodology:** Automated `Mono.Cecil` IL inspection across all 53 mod DLLs + line-by-line `ilspycmd` decompilation + live `.NET 11.0.0` CoreCLR ARM64 profiling on `Redmi Note 13 Pro+` (`RWYL8D8LLB7T8LNF`).

---

## Tier 1: Confirmed High-Impact Performance Killers (Code-Proven + Profile-Proven)

### M1. `ContentPatcherAnimations` (`ContentPatcherAnimations.dll`) — **#1 IN-GAME KILLER**
- **Measured `.NET 11` Phone Baseline (`S2_Farm_0.67x`):** **`12.98 ms/frame`** (37% of entire `Game1.Draw`!), **`9,151` calls/f**, **`3,796.6 KB/f`** (**92% of all managed allocations!**), **`104` Gen0 GCs in 6s**!
- **Decompiled Root Causes:**
  1. **Double-Firing Bug (`2.02×` calls per sprite!):** `SpriteBatchPatcher.Apply` patches **all 7 overloads** of `SpriteBatch.Draw`. `SpriteBatch.Draw(..., float scale, ...)` (`SpriteBatch.cs:244-248`) delegates directly to `Draw(..., new Vector2(scale, scale), ...)` — causing **`After_Draw` to fire TWICE on every tile and sprite** (`4,625` sprites → `9,151` `After_Draw` calls)!
  2. **~415 B Heap Allocation Per Call:** Every `After_Draw` calls `Mod.instance.Helper.GameContent.ParseAssetName(texture.Name)` → allocates a `Func<string, LanguageCode?>` closure (`64 B`), `AssetName` (`48 B`), `PathUtilities.NormalizeAssetName` (`80–160 B`), `Name.ToLowerInvariant()` (`60–120 B`), and localized concat (`~415 B × 9,151 = 3.80 MB/f`)!
  3. **Modpack Reality:** Only **1** content pack (`mods-content/[CP-A] Animated Clothes/content.json`, 22 patches, **1–4 unique `Texture2D` instances**) uses `AnimationFrameTime` in the entire 116-mod pack!
  4. **Secondary Bug in `Mod.UpdateAnimations()`:** Unconditionally sets `Game1.graphics.GraphicsDevice.Textures[0] = null` **every tick** even when 0 animations advance, and calls `IReflectedProperty.GetValue()` 44×/tick (boxing reflection) inside `PatchData.RefreshIfNeeded()`.
- **Exact Zero-Allocation O(1) Fix (Extend [ContentPatcherAnimationsOptimizer.cs](../../smapi/src/SMAPI/Mobile/Optimize/ContentPatcherAnimationsOptimizer.cs)):**
  1. Unpatch all 7 CPA `SpriteBatch.Draw` postfixes (`After_Draw` & `After_Draw_WithoutSourceRectangle`). If `AnimatedPatches.Count == 0`, install **zero** `SpriteBatch.Draw` hooks!
  2. Patch ONLY the 5 terminal `SpriteBatch.Draw` overloads (excluding `float scale` wrappers!) with a flat 1–4 element reference table rebuilt only on `CollectPatches()` / `PatchData.RefreshIfNeeded()`:
     ```csharp
     if (texture == null) return;
     Texture2D[] targets = s_targets; // 1–4 entries (incl. unwrapped STexture for ScaledTexture2D)
     for (int i = 0; i < targets.Length; i++) {
         if (ReferenceEquals(texture, targets[i])) {
             s_trackDelegate(s_tracker!, s_targetNames[i], sourceRectangle); // pre-parsed IAssetName!
             return;
         }
     }
     ```
     *(Fallback to `GetDrawTracker()` if `Context.IsSplitScreen`.)*
  3. Gate `GraphicsDevice.Textures[0] = null` inside `UpdateAnimations()` so it only executes immediately before an actual `Target.SetData(...)` call.
- **Expected Impact:** **`12.98 ms/f → < 0.15 ms/f`**, **`3.80 MB/f → 0 B/f`** (-92% total game allocations!), Gen0 GCs `104 → < 8`.

---

### M2. `DynamicReflections` (`DynamicReflections.dll`) — **#2 IN-GAME & #1 PINCH-ZOOM KILLER**
- **Measured `.NET 11` Phone Baseline:**
  - Pinch-Zoom (`S4`): **`2,017.8 ms` total** across 20 frames (**`100.9 ms/f`**, **`max 516.9 ms`**, causing **`4.9 FPS` / `670 ms` freeze**)!
  - Steady-State (`S2_Farm_0.67x`): **`5.88 ms/f`** `DrawNormalPre+Post` + **quadruples `Back` layer (`7,424 / 8,949` `DrawTile` calls!)** + **8 redundant RT switches/f** + **`~420 MB` VRAM**!
  - Map Warp (`S1`): **`109.51 ms`** per warp!
- **Decompiled Root Causes:**
  1. **14 Full-Res RTs (Incl. Dead `cloudRenderTarget`):** `LoadRenderers()` allocates 14 full-res RTs (`4096×1843` = ~30 MB each = ~420 MB VRAM); **`cloudRenderTarget` is never referenced anywhere in the assembly!** `OnWindowResized` calls `LoadRenderers()` on every pinch-zoom frame.
  2. **4× `Back` Layer Passes Even On Sunny Days:** `PuddleSettings.ShouldGeneratePuddles` defaults to `true` and `OnUpdateTicked:483` sets `shouldDrawPuddlesReflection = true` unconditionally even with **0 puddles on map**! On a sunny day, DR runs: (1) `RenderPuddles()` → `DrawNormalReversePatch`, (2) `DrawNormalPrefix` water filter → `DrawNormalReversePatch`, (3) original `Layer.DrawNormal` land pass, (4) `DrawNormalPostfix` → `DrawNormalReversePatch` AGAIN (`4 × 1,856 = 7,424` tiles!).
  3. **4 Dictionary Lookups Per Tile (`DisplayDevicePatch.ActualDrawTilePrefix`):** `m_tileSheetTextures.ContainsKey` + `tile.TileIndexProperties.TryGetValue("Water")` (3 nested dictionary lookups + string key allocation on first touch) on all `8,949` tiles/f!
  4. **Hidden GPU Double-Clear + `4× Clear(bgColor)` + Dead Empty `Begin/End`:** `RegenerateRenderer` uses 6-arg `new RenderTarget2D(...)` → `RenderTargetUsage.DiscardContents` (MonoGame clears to magenta, then DR clears to Transparent); `StopRendering()` calls `Clear(Game1.bgColor)` on `screen` 4×/f; `CacheSpriteBatchSettings` does 7 SMAPI `Reflection.GetField` calls/f; `DrawRenderedCharacters:1226-1230` has a dead empty `Begin()/End()`; `OnUpdateTicked:447-450` calls `GMCMHelper.RefreshLocationListing()` every tick!
  5. **Warp Cost (`109.51 ms`):** `TileManager.LoadMapPreset` rescans 130,000+ tiles on every warp; `PuddleManager.GenerateByPercentage` scans 22,100 tiles even when `percent == 0` (sunny day!); `DetectMirrorsForActiveLocation` uncached per `Map`.
- **Exact Safe Solution (2-Tier):**
  - **Default Config:** Disable `DynamicReflections` by default in Very Expanded mobile bundle (0 other mods depend on it; expose opt-in toggle in Launcher Settings!).
  - **Mobile-Lite Optimizer (Always active when user enables DR!):**
    1. **Debounced & Lazy `LoadRenderers`:** Never call synchronously in `OnWindowResized`; wait `18` ticks (~300 ms) after pinch settles before recreating RTs (skip reflection passes while resizing). Never allocate dead `cloudRenderTarget`; lazily allocate mirror RTs (8), puddle RTs (2), and nightSky RT (1) ONLY when the current location actually uses them (`14 RTs → 1–2 active RTs`!). Use `RenderTargetUsage.PreserveContents`.
    2. **Half-Resolution (`0.5×`) Reflection RTs (4× fewer Mali fragments & 4× less VRAM):** Allocate active reflection RTs at `(fullW/2, fullH/2)`. Post-multiply render `SpriteBatch.Begin` `transformMatrix` by `Matrix.CreateScale(0.5f, 0.5f, 1f)` (XNA row-vector math), composite back to full-res with `SamplerState.LinearClamp` (`wavy.mgfx` and `mask.mgfx` use normalized `[0..1]` UVs so they align 1:1!).
    3. **Viewport-Aware Early Exit + O(1) Water Mask:** Recompute `hasVisibleWater` (scanning DR's existing `bool[w,h]` `waterTileCache` within viewport bounds = `< 2 µs` on viewport move), `hasVisiblePuddles` (`puddleCount > 0`), and `hasMirrors` (`mirrors.Count > 0 || Map.GetLayer("Mirrors") != null`). Skip disabled passes completely (cuts `8,949 → ~2,800` tiles & `-8` RT switches/f!). Replace 4-dict water tile check with per-`TileSheet` cached `bool[] isWaterTile`.
    4. **Cleanups & Warp Cache:** Cache `SpriteBatch` field getters once; remove dead empty `Begin/End`; gate `GMCMHelper.RefreshLocationListing()`; short-circuit `PuddleManager.GenerateByPercentage` when `percent <= 0`; cache `TileManager.LoadMapPreset` & `DetectMirrorsForActiveLocation` per `Map` via `ConditionalWeakTable`.

---

### M3. `SpaceCore` (`VanillaAssetExpansion.GameLoop_UpdateTicking`) — **#1 PER-TICK MOD ALLOCATOR**
- **Measured `.NET 11` Phone Baseline:** `62.4 ms / 6s` (`636 µs/f`, **`57.9 KB/f`** on `S2_Farm_0.67x`, `max 2.75 ms`, plus `11–15 ms` animation load spikes).
- **Root Cause ([VanillaAssetExpansion.cs](../../mods-src/StardewValleyMods-Android/framework/SpaceCore/VanillaAssetExpansion/VanillaAssetExpansion.cs#L338-L461)):**
  1. Allocates **9+ heap collections every single tick** (`GetEquippedItems().ToList()`, `toCheck.ToList()`, `new Queue<Ring>()`, `Where().Cast().ToList()`, `new List<string>()`, `combinedRings.ToList().ForEach()`, `new Dictionary<string, List<Buff>>()`, `new List<Buff>()`) even when `wearables.Count == 0` or no custom wearable is equipped!
  2. Line 366 calls `Game1.content.Load<Texture2D>(frame.FilePath)` on every animated texture override frame change.
- **Exact Fix (We own source in `mods-src/`!):**
  1. Early-exit when `wearables.Count == 0`.
  2. Reuse `static` pooled `List<Item>`, `Queue<Ring>`, and `List<string>` (0 allocs); only scan `AppliedBuffs.Values` directly against pre-cached `"wearable_" + id` string when a worn item hits `wearables.ContainsKey(id)`.
  3. Cache resolved `Texture2D[]` per animation (invalidated on `AssetsInvalidated`).
- **Expected Impact:** `58 KB/f → 0 B/f`, `636 µs/f → < 15 µs/f`.

---

### M4. `NPCMapLocations` (`NPCMapLocations.dll`) — **#2 PER-TICK MOD SPIKE & ALLOCATOR**
- **Measured `.NET 11` Phone Baseline:** `50–57 ms / 6s` (`max 6.17 ms`, **`76.5 KB/f`** steady-state; **`98.7 ms` / `677 KB/f`** on `WindowResized` during pinch-zoom!).
- **Decompiled Root Cause (`NPCMapLocations.ModEntry:583, 715-726`):**
  1. `OnUpdateTicked` calls `UpdateMarkers(flag.Value || Context.IsMainPlayer)` every `NpcCacheTicks`. Because **`Context.IsMainPlayer` is ALWAYS `true` in single-player**, `UpdateNpcs()` calls `GetVillagers()` (**scanning all 440 locations**) and recomputes map coordinates/quests for 100+ NPCs even when the minimap is hidden AND the world map is closed!
  2. `OnWindowResized` unconditionally calls `UpdateMarkers(true)` + `UpdateFarmBuildingLocations()` + `Minimap.OnWindowResized()` every pinch frame.
- **Exact Safe Fix:**
  - Harmony Prefix on `NPCMapLocations.ModEntry.UpdateMarkers(ref bool forceUpdate)`: when `!Context.IsMultiplayer`, if `!IsModMapOpen.Value && !(ShowMinimap.Value && Minimap.Value != null)` (and not inside `OnDayStarted`), return `false` immediately! Trigger `UpdateMarkers(true)` when opening the map or toggling minimap.
  - Debouncing `PinchZoom` (`E1`) automatically eliminates `OnWindowResized` thrashing.
- **Expected Impact:** Eliminates `5–6 ms` spikes and `62–76 KB/f` steady-state + `677 KB/f` resize churn.

---

### M5. `ContentPatcher` (`TimeChanged = 23.8 ms` Periodic Spike, `Warped = 492.6 ms`, Boot `Tick 1 = 11.9s`)
- **Measured `.NET 11` Phone Baseline:** `GameLoop.TimeChanged` = **`23.77 ms`** single-frame stutter every 7 real seconds; `Warped` = **`492.56 ms`**; Boot `Tick 1` = **`11.89s`**.
- **Exact Fix (`mods-src/ContentPatcher`):**
  - Pre-index `OnTimeChangePatches` (patches with `UpdateRate.OnTimeChange` or `Time`-dependent token graph) and scope `TokenManager.UpdateContext(OnTimeChange)` to only update `Time` (skipping 40+ unrelated global tokens across 440 locations!).
  - Full `Warped` & Boot `Tick 1` fixes detailed in [05-loading-and-warp.md](./05-loading-and-warp.md).
- **Expected Impact:** `TimeChanged` stutter **`23.8 ms → < 1.5 ms`**.

---

### M6. `UIInfoSuite2Alt` (`UIInfoSuite2Alt.dll`) — **21× Duplicate Handlers & Per-Frame Boxed Enumerators**
- **Measured `.NET 11` Phone Baseline:** `69–94 ms / 6s` combined across `21` `UpdateTicked` + `21` `RenderingHud` + `6` `RenderedHud` + `3` `RenderedWorld` handlers (`561–707 µs/f`, `14–29 KB/f`). *(Note: `HideTreesPatch` measured only `0.005–0.017 ms/f` — negligible!)*
- **Decompiled Per-Frame Offenders:**
  1. `ShowItemEffectRanges.OnRenderingHud`: calls `DrawTileHighlights(e, (IEnumerable<Point>)_effectiveArea*.Value, ...)` 3× every frame — **boxing 3 `HashSet<Point>.Enumerator` structs every frame** even when all 3 `HashSet`s have `Count == 0`!
  2. `ShowWhenAnimalNeedsPet`: runs `UpdateTicked`, `OnRenderedWorld_DrawNeedsPetTooltip`, and `OnRenderingHud_DrawAnimalHasProduct` every frame even on maps with `animals.Length == 0` and no `Pet` in `characters`.
  3. `ShowTileTooltips.OnUpdateTicked` (every 8 ticks) & `ShowArtifactSpotTooltip.OnUpdateTicked` (every 4 ticks): recompute hovered tile & `BuildTooltipContent()` even when cursor tile, location, and held item haven't changed (especially idle on Android touch!).
  4. `ShowMachineProcessingItem.OnUpdateTicked`: scans all `Objects.Pairs` (~2,000 on Frontier Farm) every 15 ticks even if icon mode is disabled.
- **Exact Safe Fix (`AndroidModFixManager` Harmony Prefixes, no fork needed):**
  - Prefix `ShowItemEffectRanges.OnRenderingHud`: return `false` when all 3 `_effectiveArea*.Value.Count == 0`.
  - Prefix `ShowWhenAnimalNeedsPet` handlers: skip when `loc.animals.Length == 0` and no `Pet` in `loc.characters`.
  - Prefix `ShowTileTooltips` / `ShowArtifactSpotTooltip`: skip when `(location, cursorTile, heldItem)` unchanged.
  - Gate `ShowMachineProcessingItem` when icons disabled + optional 15 → 30 tick throttle.

---

### M7. `SwordAndSorcerySMAPI` (`SwordAndSorcerySMAPI.dll`) — **NEW FINDING: `GetApi` + `eventsSeen.Any` at 60 Hz!**
- **Measured `.NET 11` Phone Baseline:** `18.1–20.6 ms / 6s` (`109–210 µs/f`) in `GameLoop.UpdateTicking`.
- **Decompiled Smoking Guns (`ModSnS.GameLoop_UpdateTicking`, executed 60×/second!):**
  1. Calls **`SpaceCore = Helper.ModRegistry.GetApi<ISpaceCoreApi>("spacechase0.SpaceCore");` ON EVERY SINGLE TICK** (invoking `InterfaceProxyFactory.CreateProxy` → Pintail `ProxyManager.ObtainProxy` 60×/sec!).
  2. Calls **`Game1.player.eventsSeen.Any(m => m.StartsWith("SnS.Ch4.Victory"))` ON EVERY SINGLE TICK** (linear LINQ scan across hundreds of Very Expanded event IDs 60×/sec for the entire game before Chapter 4!).
  3. Calls **`Game1.onScreenMenus.Any(m => m is AdventureBar)` ON EVERY SINGLE TICK** (LINQ enumerator + delegate alloc).
  4. Executes **5× `SkillExtensions.GetCustomSkillLevel(...)` checks ON EVERY SINGLE TICK** (only needed 1×/sec!).
- **Exact Safe Fix (Harmony replace/prefix on `ModSnS.GameLoop_UpdateTicking`):**
  - Cache `SpaceCore` once when `null`, gate `eventsSeen` scan & 5× `GetCustomSkillLevel` checks behind `e.IsOneSecond`, and replace `onScreenMenus.Any(...)` with a zero-alloc `for` loop.
- **Expected Impact:** `20.6 ms / 6s → < 0.5 ms / 6s` (**-97%**).

---

### M8. `PartOfTheCommunity` (`PartOfTheCommunity.dll`) — **NEW FINDING: `new List<Child>()` + String Alloc Storm at 60 Hz!**
- **Measured `.NET 11` Phone Baseline:** `9.1–11.5 ms / 6s` (`69–103 µs/f`, `2.3–4.2 KB/f`) — scales up linearly as more villagers are talked to each day!
- **Decompiled Smoking Guns (`SpaceBaby.PartOfTheCommunity.ModEntry.OnUpdateTicked`, executed 60×/second!):**
  1. Iterates all `farmer.friendshipData.Pairs` (100+ Very Expanded NPCs) every tick; for **every NPC talked to today**, allocates **2 new strings every tick** (`$"{id}_{name}"` and `"processed_" + text` — 15 villagers = **1,800 string allocs/sec**!).
  2. Line 508 calls **`farmer.getChildren().Count` every single tick** — verified in `StardewValley.Farmer.getChildren()` that this allocates a **brand-new `List<Child>` 60×/sec** (instead of `farmer.getChildrenCount()`)!
  3. While `ShopMenu` is open, uses `Helper.Reflection.GetField<Item>(shopMenu, "heldItem")` every tick.
- **Exact Safe Fix (Harmony Prefix on `ModEntry.OnUpdateTicked`):**
  - Throttle to 4 Hz (`if (!e.IsMultipleOf(15u)) return false;` — 93.3% immediate reduction, 0.25s latency imperceptible for friendship witness/shop/wedding bonuses), or replace `getChildren().Count` with `getChildrenCount()` + cache talked-to NPCs by raw `string` name for ~98% reduction.

---

## Tier 2: Loading-Time Mod Offenders (Zero/Tiny Per-Frame Cost, Major Boot/Save-Load/Warp Impact)

*(Full code-verified root causes and fixes documented in [05-loading-and-warp.md](./05-loading-and-warp.md):)*
- **`SpaceCore` (`SaveGamePatcher` & `SerializerManager`):** Unconditional `XmlDocument` DOM + 80 MB `OuterXml` double-parse on Save Load/QuickSave (`-4–8s`, `-300 MB RAM`), plus 5 eager `XmlSerializer` `TempAssembly` tasks contending with CP Tick 1 (`-2–3s` boot).
- **`Automate` (`MachineManager.ReloadQueuedLocations`):** Synchronous 440-location scan on Tick 1 (`~2.0s → ~50 ms`).
- **`FarmTypeManager` (`Utility.GetTypeFromName` + `LoadFarmData` + `TileValidator`):** Uncached `null` reflection scan of 30,000+ types for `"TMXLoader.TMXLoaderMod"` + unconditional `content.json` flash re-writes on every `DayStarted` + O(N²) `IndexOf`/`Remove` (`2.52s → ~0.3s`).
- **`EastScarp` (`OnPlayerWarped`):** First-warp lazy load of `Mods/EastScarp/LocationMetadata` (`46.2 ms → < 0.1 ms` via `SaveLoaded` pre-warm).
- **`SwordAndSorcerySMAPI` (`GameLaunched = 2.15s`):** Defers all `111` `[HarmonyPatch]` classes into `GameLaunched`.
- **`TrinketTinker`:** Re-verify `.NET 11` CoreCLR timing (`2.24s` on Mono was first-time Newtonsoft contract JIT + Major GC; CoreCLR RyuJIT should drop to ~50–150 ms).

---

## Tier 3: Verified Low-Impact / Negligible In-Game Mods (`< 0.05 ms/frame` on `.NET 11`)
- `MistyCore.drawWaterTile` (`0.024–0.037 ms/f`), `UIIS2.HideTreesPatch` (`0.005–0.017 ms/f`), `QuestHelper.NPC_draw` (`0.030–0.039 ms/f` on Town; optional cache if tested at 40-NPC festivals), `SignLock`, `PredictReactionToGift`, `MiniBars`, `StardewUI`, `ItsStardewTime`, `ChestsAnywhere`, `LookupAnything`, `GMCM`, `BetterAlwaysActive`, `MEEP`, `SVE` `RenderingStep`, `RidgesideVillage`, `CustomCompanions`, `UnlockableBundles`, `WorldNavigator`, `AndroidUIFixes`, `BETAS`, `BuildableGingerIslandFarm`, `CalendarAnniversary`, `EventLimiter`, `ExtraGIMapsRedux`, `FasterPathSpeed`, `FontSmasher`, `IntegratedMinecarts`, `ItemExtensions`, `LivestockBazaar`, `MailFrameworkMod`, `NovaNPCTest`, `PortraitsForAll`, `QuickSave`, `Renamer`, `SittingRestoresEnergy`, `SkipOrSocialize`, `SocialPageOrderRedux`, `WhatDoesTrashBearWant`.
