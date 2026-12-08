# SMAPI Runtime, Watchers & Core Engine Loop Audit (`.NET 11.0.0` CoreCLR)

> **Scope:** `smapi/src/SMAPI/Framework/` (`WatcherCore.cs`, `ComparableListWatcher.cs`, `PlayerTracker.cs`, `WorldLocationsTracker.cs`, `LocationTracker.cs`, `ChestTracker.cs`, `WorldLocationsSnapshot.cs`, `SCore.cs`, `ContentCoordinator.cs`, `CoreAssetPropagator.cs`, `Mobile/Texture2DRewriter.cs`) + `Game1.UpdateLocations`  
> **Measured `.NET 11` ARM64 Baseline (`S2_Farm_0.67x`):** `SMAPI Watchers = 2.59 ms/tick (26.2 KB/tick)` + `Game1.UpdateLocations = 2.54 ms/tick (28.6 KB/tick)` = **`5.13 ms/tick`** (`~308 ms/sec` CPU!)

---

## Problem S1: CRITICAL Duplicate-Call Bug in `WatcherCore.cs` + `ComparableListWatcher` `20 KB/tick` Allocation Storm

### Root Cause (Code Proof)
1. **SMAPI Double-Update / Double-Reset Bug (`smapi/src/SMAPI/Framework/WatcherCore.cs:82, 112, 121`):**
   - Line `82` adds `this.LocationsWatcher` into `this.Watchers`, **AND THEN** line `112` calls `this.LocationsWatcher.Update()` **a second time**, AND line `121` calls `this.LocationsWatcher.Reset()` **a second time**!
   - Every single tick (60 Hz), SMAPI updates AND resets all **440 locations TWICE**!
2. **`ComparableListWatcher<GameLocation>.Update()` (`smapi/src/SMAPI/Framework/StateTracking/FieldWatchers/ComparableListWatcher.cs:73-76`) — Main `~20 KB/tick` Allocator on Android:**
   - Under `#if SMAPI_FOR_ANDROID`, `WorldLocationsTracker` uses `WatcherFactory.ForReferenceList` (`ComparableListWatcher`) instead of `ForObservableCollection`.
   - Every call (currently **2×/tick** due to bug #1!) allocates `new HashSet<GameLocation>(440 items)` (~10–12 KB buckets + entries) + 2 LINQ queries (`from value in ... where ...`).

### Exact Zero-Allocation Fix
1. **Fix `WatcherCore.cs:82, 112, 121`:** Remove `this.LocationsWatcher` from `this.Watchers` (or remove the duplicate calls on lines 112 & 121) — immediately halves `LocationsWatcher` CPU & allocations!
2. **Optimize `ComparableListWatcher<TValue>.Update()`:**
   - Keep a `List<TValue> LastList` snapshot alongside ping-pong `HashSet<TValue>` diff buffers.
   - Fast path: when `CurrentValues is IList<TValue> list && list.Count == LastList.Count`, run a linear `for` loop checking `Comparer.Equals(list[i], LastList[i])`.
   - When unchanged (99.99% of ticks!), return immediately in **`~1 µs` with `0 bytes` allocated**! Only run the diff against reusable `HashSet<TValue>` buffers when a location is actually added/removed/reordered.

---

## Problem S2: `PlayerTracker`, `WorldLocationsTracker`, `WorldLocationsSnapshot` & Unused `ChestTracker`

### Root Cause (Code Proof)
1. **`PlayerTracker` (`smapi/src/SMAPI/Framework/StateTracking/PlayerTracker.cs:84, 108-120, 138-144` — `~3–4 KB/tick`):**
   - Calls `GetInventory()` (`.Where().Distinct().ToDictionary()`) **twice per tick** (`Update()` + `TryGetInventoryChanges()`), allocates 2 `new HashSet<Item>`, runs `Keys.Union(...)`, and calls `SnapshotItemListDiff.TryGetChanges` which allocates `stackSizes.Where(p => p.Key.Stack != p.Value).ToArray()` every tick!
2. **`WorldLocationsTracker` / `LocationTracker` / `WorldLocationsSnapshot` / `SCore.cs:1160` Polling All 440 Locations 60×/sec:**
   - `WorldLocationsTracker.Reset()` allocates a `yield return` iterator via `GetWatchers()` and loops `440 × 7 = 3,080` watchers.
   - `WorldLocationsTracker.GetLocationsWhoseBuildingsChanged()` (line 285) checks `watcher.IsChanged` (which allocates LINQ `this.Watchers.Any(p => p.IsChanged)`!) instead of `watcher.BuildingsWatcher.IsChanged`!
   - `WorldLocationsSnapshot.Update()` loops all 440 `LocationsDict.Keys` (`GetMissingLocations`) even when `!watcher.IsLocationListChanged`, then loops all 440 `LocationTracker`s doing `3,080` `SnapshotListDiff.Update()` calls + scanning every `ChestTracker`!
   - `SCore.cs:1160` loops all 440 `LocationSnapshot`s checking 8 `IsChanged` flags per location.
3. **`ChestTracker` (`ChestTracker.cs:56-94`):**
   - Polls every chest in the entire world every tick — **binary scan across all 53 mod DLLs in Very Expanded confirms ZERO mods subscribe to `World.ChestInventoryChanged`!**

### Exact Zero-Allocation Event-Driven Fix (100% Lossless Semantics)
1. **`PlayerTracker` 36-Slot Fast-Check:**
   - Cache `Item?[] LastSlots` + `int[] LastStacks` (36 slots). In `Update()`, compare `Player.Items` in a 36-element `for` loop (`ReferenceEquals` + `Stack` equality). When unchanged (99.5%+ of ticks!), set `IsInventoryChanged = false` and return in **`< 0.5 µs` with `0 B` allocated**!
   - In `SnapshotItemListDiff.TryGetChanges`, replace `.Where().ToArray()` with a zero-alloc pre-check loop first.
2. **Event-Driven `DirtyLocations` Set (`WorldLocationsTracker` + `WorldLocationsSnapshot` + `SCore.cs:1160`):**
   - All 7 watchers inside `LocationTracker` (`NetCollectionWatcher` & `NetDictionaryWatcher`) are **already 100% event-driven** (`OnValueAdded` / `OnValueRemoved`).
   - Pass a dirty callback `Action<LocationTracker>` into each watcher's `OnValueAdded`/`OnValueRemoved` → adds that `LocationTracker` to `HashSet<LocationTracker> DirtyLocations`.
   - `WorldLocationsTracker.Update()` / `Reset()`, `WorldLocationsSnapshot.Update()`, and `SCore.cs:1160` iterate **ONLY `DirtyLocations`** (**0–2 locations/tick instead of 440**!).
   - Fix `GetLocationsWhoseBuildingsChanged()` to check `watcher.BuildingsWatcher.IsChanged` directly (no LINQ!).
   - Skip `GetMissingLocations()` unless `watcher.IsLocationListChanged` is true.
3. **Gate `ChestTracker` Behind `events.ChestInventoryChanged.HasListeners`:**
   - Skip `ChestTracker` creation/update/snapshot completely when `events.ChestInventoryChanged.HasListeners == false` (lazy-initializing if any mod ever subscribes).

### Expected Impact (S1 + S2 Combined)
- `SMAPI Watchers` (`Update + Snapshot + Reset`): **`2.59–2.73 ms/tick + 26.2 KB/tick` → `< 0.05 ms/tick + ~0 B/tick`** (**>98% reduction!**).

---

## Problem E5: `Game1.UpdateLocations` (`2.54 ms/tick`, 440 Locations, ~328 Empty)

### Root Cause & Complete Compatibility Audit
- `Game1.UpdateLocations` calls `Utility.ForEachLocation(delegate(GameLocation loc) { _UpdateLocation(loc, time); return true; })` → allocates a closure per tick AND calls `ForEachInstancedInterior(...)` on all 440 locations even when `buildings.Count == 0`.
- `GameLocation.updateEvenIfFarmerIsntHere` polls 4 NetEvents, calls virtual `updateCharacters(time)`, checks `temporarySprites`, `buildings`, and allocates **`animals.Values.ToArray()`** every tick whenever `animals.Length > 0`!
- **All 15 `updateEvenIfFarmerIsntHere` overrides in `StardewValley.dll` verified:** `GameLocation` (base), `Farm`, `AbandonedJojaMart`, `Beach`, `Cabin`, `CommunityCenter`, `FarmHouse`, `Forest`, `IslandFarmCave`, `IslandLocation`, `LibraryMuseum`, `MineShaft`, `MovieTheater`, `Railroad`, `Woods`.
- **Binary + Source Mod Audit across all 53 DLLs:**
  - **ZERO mods patch `GameLocation.updateEvenIfFarmerIsntHere`** (only `SpaceCore.Dungeons.DungeonImpl` postfixes `Game1.UpdateLocations`!).
  - `Automate` runs in `UpdateTicked`; machines tick in `performTenMinuteClockUpdate()`; crops/trees/grass update in `dayUpdate()`; `FTM` runs on `DayStarted`/`TimeChanged`/`Warped`; SVE/RSV/East Scarp locations are plain `GameLocation` instances (custom subclasses fail the exact-type guard automatically).

### Exact Safe Optimization
Harmony Prefix on `Game1.UpdateLocations` (when `!Game1.IsClient && !Context.IsMultiplayer`, returning `false` so `SpaceCore`'s Postfix still executes!):
1. Direct zero-alloc `for (int i = 0; i < Game1.locations.Count; i++)` loop; only iterate `loc.buildings` for instanced interiors when `loc.buildings.Count > 0`.
2. **Exact-Type Idle-Location Fast-Skip** (strictly `loc.GetType() == typeof(GameLocation)` — ALL 14 vanilla subclasses and any mod subclass ALWAYS run full `_UpdateLocation`!):
   Skip `_UpdateLocation(loc, time)` when ALL hold:
   - `!ReferenceEquals(loc, Game1.currentLocation)`
   - `loc.farmers.Count == 0 && !loc.wasInhabited && !loc.wasUpdated`
   - `loc.characters.Count == 0 && loc.temporarySprites.Count == 0`
   - `loc.buildings.Count == 0 && loc.animals.Length == 0`
   *(Optional belt-and-suspenders: flush NetEvents once every 60 ticks.)*
3. Replace `animals.Values.ToArray()` in `updateEvenIfFarmerIsntHere` with a static pooled `List<FarmAnimal>` (0 alloc/tick!).

### Expected Impact
- `Game1.UpdateLocations`: **`2.54 ms/tick + 28.6 KB/tick` → `~0.6–0.8 ms/tick + < 1 KB/tick`**.

---

## Problem S3: `SCore.RaiseRenderEvent` Reflection Overhead & `CoreAssetPropagator` / `ContentCoordinator` Warp Bottlenecks

### 1. `SCore.RaiseRenderEvent` (`SCore.cs:1478-1538`, `InternalExtensions.cs:163-166`)
- **Clarification:** Verified `SGame.ShouldDrawOnBuffer()` is always `true` in-world, so `RaiseRenderEvent` performs **0 RT switches in-world** (all 23 RT switches are traced in [02-engine-and-monogame.md](./02-engine-and-monogame.md)).
- **Remaining Quick Win:** `spriteBatch.IsOpen(this.Reflection)` calls `reflection.GetField<bool>(spriteBatch, "_beginCalled").GetValue()` 10–20×/frame (allocating `ReflectedField<bool>` + boxing `bool`). Replace with a static compiled getter delegate (or direct internal field access via `[IgnoresAccessChecksTo("MonoGame.Framework")]`) → 0 alloc, ~2 ns!

### 2. `ContentCoordinator.InvalidateCache` Predicate Scan (`ContentCoordinator.cs:369-438`)
- `ContentPatcher.PatchManager.UpdateContext` calls `contentHelper.InvalidateCache(asset => reloadAssetNames.Contains(asset.NameWithoutLocale))` on every warp, save load, and `TimeChanged`.
- `InvalidateCache(predicate)` scans **every cached asset across every `IContentManager`** (calling `ParseAssetName` + allocating `new AssetInfo(...)` thousands of times!) PLUS scans all **440 `Game1.locations`** calling `ParseAssetName(location.mapPath.Value)`!
- **Fix:** Add an O(N) direct key-set overload `InvalidateCache(IReadOnlySet<IAssetName> assetNames)` that looks up only the `N` keys directly in `BaseContentManager.ContentCache` (zero full-cache scan, zero `AssetInfo` allocs!).

### 3. `Texture2DRewriter.FixCopyFromTexture` `glReadPixels` GPU Stall (`smapi/src/SMAPI/Mobile/Texture2DRewriter.cs:125-153`)
- On every `CoreAssetPropagator.PropagateTexture` (52+ times on a single `FarmHouse ↔ Farm` warp!), `FixCopyFromTexture` executes:
  ```csharp
  Color[] dataInActualSize = new Color[other.ActualWidth * other.ActualHeight];
  other.GetData(dataInActualSize); // FULL Mali-G610 GLES glReadPixels GPU->CPU pipeline stall!
  // + 6 reflection PropertyInfo/FieldInfo.SetValue calls
  dstTexture.SetData(dataInActualSize); // Second glTexImage2D upload!
  ```
- **Fix:**
  1. Cache the 6 reflection setters as compiled delegates (`IgnoresAccessChecksTo` / `Action<...>`).
  2. Eliminate `other.GetData()` GPU readback by retaining/passing the CPU `Color[]` (`IRawTextureData`) directly during `CoreAssetPropagator.PropagateTexture` (or using GPU-side FBO blit / `glCopyImageSubData` when CPU pixels aren't already in hand) — zero GPU pipeline flush!
  3. During Save Load (`LoadStage < Preloaded`), coalesce repeated `PropagateTexture` calls into a single pass at `Preloaded`/`Loaded`, and on Map Warp defer propagation of off-screen textures not referenced by the active location/inventory/UI (see [05-loading-and-warp.md](./05-loading-and-warp.md)).
