# Engine, MonoGame GLES, xTile & Frame Loop Deep Audit (`.NET 11.0.0` CoreCLR + Mali-G610 MC4)

> **Scope:** `StardewValley.dll` (1.6.15.3 Android), `MonoGame.Framework.dll` (Android OpenGL ES 3.2), `xTile.dll`  
> **Runtime:** `.NET 11.0.0` CoreCLR RyuJIT ARM64 (`TieredCompilation=false`, CoreCLR Workstation GC) — *Mono Mini-JIT LLVM-AOT & SGen nursery workarounds from the pre-.NET-11 draft are retired!*  
> **Status:** Complete line-by-line decompilation + `.NET 11` real-phone baseline verified (`RWYL8D8LLB7T8LNF`).

---

## Problem E1: Exact 23 → 3 RenderTarget Switch Reduction, `RenderTargetUsage` Double-Clear & Pinch-Zoom FBO Thrashing

### 1. Crucial Correction & Exact Trace of All 23 RT Switches/Frame
- Decompilation of `SGame.ShouldDrawOnBuffer()` (`smapi/src/SMAPI/Framework/SGame.cs:223-235`) confirms it **ALWAYS returns `true` whenever `Context.IsWorldReady`**, regardless of `options.zoomLevel`. Therefore `GraphicsDevice.RenderTargetCount == 1` in-world and `SCore.RaiseRenderEvent` performs **0 RT switches in-world**!
- Meanwhile, `Options.baseUIScale` (`StardewValley.Options:849`) defaults to `Game1.DefaultMenuButtonScale`, so `Game1.IsRenderingNonNativeUIScale()` (`options.uiScale != options.zoomLevel`) is **always `true`**.
- Every single one of the **23** measured `GraphicsDevice._graphicsMetrics._targetCount` transitions/frame (`GraphicsDevice.SetRenderTargets:1446-1461` early-returns on duplicate binds, so all 23 are real GLES FBO switches!) is accounted for below:

| # | Transition (`prev → next`) | Exact Symbol / Call Site | Optimization Action |
|---:|---|---|---|
| **1** | `null → uiScreen` | `Game1.Draw:19101` (`SetRenderTarget(uiScreen); Clear(Transparent)`) | **Defer** until first UI pass |
| **2** | `uiScreen → screen` | `Game1.Draw:19103` (`SetRenderTarget(renderTarget2D)`) | **Eliminated** when #1 is deferred |
| *(+2 opt)* | `screen → lightmap → screen` | `Game1.DrawLighting:19925,19972` (only when `drawLighting == true`) | Move **before** first `screen` `Clear(bgColor)` so `screen` isn't cleared twice (`_draw:19192` + `DrawWorld:19472`) |
| **3–4** | `screen → mirrorsLayerRT → screen` | `DynamicReflections.LayerPatch.DrawNormalPrefix` → `RenderMirrorsLayer()` + `StopRendering()` | **Skip** when no `"Mirrors"` layer / `mirrors.Count == 0`! |
| **5–6** | `screen → playerWaterReflectionRT → screen` | `LayerPatch.DrawNormalPrefix` → `RenderWaterReflectionPlayerSprite()` + `StopRendering()` | **Skip** when 0 visible water tiles in viewport! |
| **7–8** | `screen → puddlesRT → screen` | `LayerPatch.DrawNormalPrefix` → `RenderPuddles()` + `StopRendering()` | **Skip** on dry/sunny days (`0` puddles)! |
| **9–10** | `screen → playerPuddleReflectionRT → screen` | `LayerPatch.DrawNormalPrefix` → `RenderPuddleReflectionPlayerSprite()` + `StopRendering()` | **Skip** on dry/sunny days (`0` puddles)! |
| **11–12** | `screen → uiScreen → screen` | `Game1._draw:19281,19305` (HUD `PushUIMode` / `PopUIMode`) | Keep `Push` (+ single `Clear(Transparent)`), **omit `Pop`**! |
| **13–14** | `screen → uiScreen → screen` | `Game1._draw:19311,19325` (`DialogueBox` `PushUIMode` / `PopUIMode`) | **Skip** when `!dialogueUp` (and stay on `uiScreen` if true!) |
| **15–16** | `screen → uiScreen → screen` | `Game1.DrawScreenOverlaySprites:19381,19396` (`uiOverlayTempSprites`) | **Skip** when `Count == 0` (stay on `uiScreen` if non-empty!) |
| **17–18** | `screen → uiScreen → screen` | `Game1.DrawMenu:19357,19374` (`activeClickableMenu`) | **Skip** when `activeClickableMenu == null` (stay on `uiScreen` if open!) |
| **19** | `screen → uiScreen` | `Game1.DrawOverlays:19022` (`PushUIMode`) | Already on `uiScreen` — **0 switch!** |
| **20–21** | `uiScreen → screen → uiScreen` | `Game1.drawMouseCursor:20471–20519` (`PopUIMode; SetRenderTarget(screen); ... PushUIMode; SetRenderTarget(uiScreen);`) | **100% REDUNDANT!** On Android, **ZERO draw calls** occur between these two switches (only CPU hover checks `Utility.canGrabSomethingFromHere` + `animals.Pairs` pet check)! |
| **22** | `uiScreen → screen` | `Game1.DrawOverlays:19076` (`PopUIMode`) | **Eliminate** (go straight `uiScreen → null` in `renderScreenBuffer`, unless a `RenderedStep(FullScene)`/`Display.Rendered` listener explicitly draws to `screen`!) |
| **23** | `screen → null` | `Game1.renderScreenBuffer:20065` (`SetRenderTarget(null)`) | Required (composite `screen` + `uiScreen` to backbuffer) |

**Result:** **`23 → 3` RT switches/frame** (`screen → uiScreen → null`) on sunny daytime frames, or **`5`** when night lighting or water reflections are active!

### 2. Hidden `GetRenderTargets()` Allocation Bug & `RenderTargetUsage` Trap
- **`PushUIMode` / `PopUIMode` (`Game1:16897-16966`):** `PushUIMode()` calls `GraphicsDevice.GetRenderTargets()` (1× `RenderTargetBinding[]` alloc) and `PopUIMode()` calls it **TWICE** (`GetRenderTargets().Length != 0 && GetRenderTargets()[0].RenderTarget == game1.uiScreen`) — **3 array allocations per UI phase!** Replace with direct tracking of `GraphicsDevice._currentRenderTargetBindings[0]` via cached field / `[IgnoresAccessChecksTo("MonoGame.Framework")]` (0 alloc!).
- **`RenderTargetUsage` Invariant (`MonoGame.Framework.dll:1473-1503`):**
  - `if (rt.RenderTargetUsage == RenderTargetUsage.DiscardContents) Clear(DiscardColor);` wipes to solid magenta on **every bind**!
  - `Game1.screen`, `Game1.uiScreen`, and `Game1._lightmap` use `RenderTargetUsage.PreserveContents` — **NEVER change them to `DiscardContents`**! Because we clear `screen` immediately on bind #1 and `uiScreen` immediately on bind #2, Mali-G610 TBDR automatically skips tile-RAM load (zero external DRAM read bandwidth) while keeping mod compatibility 100% intact.
  - **Hidden `DynamicReflections` Double-Clear Bug (`DynamicReflections.dll:1588`):** `RegenerateRenderer` calls the 6-arg `new RenderTarget2D(...)` defaulting to **`DiscardContents`** → MonoGame GPU-clears to magenta, then DR GPU-clears to `Color.Transparent` on the very next line, AND `StopRendering()` calls `Clear(Game1.bgColor)` on `screen` **4× per frame**!

### 3. Pinch-Zoom FBO Thrashing (`S4_Farm_PinchZoom = 4.9 FPS`, `max = 670 ms`)
- `PinchZoom.cs:201-208` calls `Game1.game1.refreshWindowSettings()` **every single frame** fingers move (80 calls in 4s!), destroying & reallocating `screen`, `uiScreen`, `_lightmap` + firing `Display.WindowResized` (triggering `DR.LoadRenderers = 2,017.8 ms` + `NPCMapLocations = 98.7 ms / 677 KB/f`).
- **Fix:**
  1. Never reallocate `uiScreen` when `uiScreen.Width == targetW && uiScreen.Height == targetH` (`uiScreen` depends on `uiScale`, NOT `zoomLevel`!).
  2. While `PinchZoom._isPinching == true`, defer `refreshWindowSettings()` & `WindowResized` until pinch release (using smooth blit-scale transform in `renderScreenBuffer` during active pinch, or only committing on coarse step change without recreating `uiScreen`), and temporarily cap `MaxElapsedTime = TargetElapsedTime` (1 update/frame).

---

## Problem E2: MonoGame Client-Side GLES Arrays & `GCHandle` Churn (`572` Flushes/Frame on Mali-G610)

### Root Cause (`MonoGame.Framework.dll:2621-2645`)
- `SpriteBatcher.DrawBatch` resets `_vertexArray` and calls `FlushVertexArray` → `PlatformDrawUserIndexedPrimitives<T>` on **every texture switch** (`572` flushes/f at `Farm 0.67x`!):
  1. `ApplyState(applyShaders: true)` + `GL.BindBuffer(ArrayBuffer, 0)` + `GL.BindBuffer(ElementArrayBuffer, 0)` + `_indexBufferDirty = true`.
  2. **`2× GCHandle.Alloc(..., Pinned)` + `Free()`** (`1,144` GC handle pin/unpin pairs per frame!).
  3. `vertexDeclaration.Apply(...)` (3× `glVertexAttribPointer` + `_attribsDirty = true`).
  4. `GL.DrawElements(..., clientIdxPtr)` forcing Mali-G610's GLES driver to copy both client-side vertex & index arrays into temporary DMA memory **572 times per frame**!

### Verified Clean Mali-G610 Architecture: 4 MB Streaming Ring-VBO + 1 Persistent Static IBO
*(Verified via `ilspycmd` on `MonoGame.Framework.dll`: **MonoGame Android GLES NEVER creates or uses VAOs** — pure default VAO 0, 100% legal for VBO + IBO on Mali-G610 GLES 3.2!)*

Patch `SpriteBatcher.DrawBatch(SpriteSortMode sortMode, Effect effect)` (accessing `MonoGame.OpenGL.GL` internal delegates directly via `[IgnoresAccessChecksTo("MonoGame.Framework")]` on `.NET 11` CoreCLR!):
1. **1 Persistent Static IBO (`GL_STATIC_DRAW`):** Allocated once per `GraphicsDevice` with `5461 * 6 = 32,766` `ushort` indices (`65,532` bytes), uploaded once via `glBufferData(..., StaticDraw)`. Never modified again.
2. **4 MB Streaming Ring-VBO (`GL_STREAM_DRAW`, ~43,690 quads):**
   - **CRITICAL Mali-G610 Rule:** Do **NOT** overwrite offset 0 with `glBufferSubData` every flush (Mali's tiled deferred pipeline keeps buffers in-flight 2–3 frames; overwriting offset 0 triggers a pipeline stall or driver ghost-alloc!).
   - Pack **ALL quads of the current chunk** (up to `5,461` quads, 96 bytes/quad) contiguously into `_vertexArray`, recording `(Texture2D tex, int quadStart, int quadCount)` into a pooled `TextureRun[5461]` array — **NO mid-chunk flushes!**
   - If `writeOffset + byteLen > 4 MB`, orphan the VBO **once** via `GL.BufferData(ArrayBuffer, 4_194_304, IntPtr.Zero, BufferUsageHint.StreamDraw)` and reset `writeOffset = 0`.
   - Upload the ENTIRE chunk in **1 single `GL.BufferSubData(ArrayBuffer, writeOffset, byteLen, (nint)p)`** using C# `fixed (VertexPositionColorTexture* p = _vertexArray)` (**0 `GCHandle` allocations!**).
   - Bind VBO + Static IBO **ONCE**, call `ApplyState(true)` **ONCE**, call `VertexDeclaration.Apply(_vertexShader, (nint)writeOffset, ShaderProgramHash)` **ONCE**!
   - Iterate `TextureRun`s: bind `run.Tex` on slot 0 (syncing `TextureCollection`) and call `GL.DrawElements(Triangles, run.QuadCount * 6, UnsignedShort, (nint)(run.QuadStart * 12))`!
   - Advance `writeOffset += byteLen` (aligned to 24 bytes).
   - For custom `effect != null`: still upload vertices ONCE per chunk, then per `EffectPass` call `pass.Apply()`, `ApplyState(true)`, `VertexDeclaration.Apply(...)`, and iterate `TextureRun`s.
3. **Mandatory State Restoration & EGL Lifecycle Safety:**
   - On exit from `DrawBatch`:
     ```csharp
     GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
     GL.BindBuffer(BufferTarget.ElementArrayBuffer, 0);
     _device._indexBufferDirty = true;
     _device._vertexBuffersDirty = true;
     GraphicsDevice._attribsDirty = true;
     ```
   - Update `_device._graphicsMetrics._drawCount` / `_primitiveCount` for profiler parity.
   - Hook `GraphicsDevice.DeviceResetting` (and guard on device ref change) to zero cached VBO/IBO GL IDs so they cleanly recreate after Android background/resume EGL surface loss!

### Expected Impact
- Eliminates **1,144 `GCHandle` pins/f** and **572 client-side GLES DMA copies/f**.
- Reduces `SpriteBatcher.DrawBatch + FlushVA` (`3.50 ms` CPU + hidden Mali driver stall) by **60–75%**.

---

## Problem E3: `xTile.Layer.DrawNormal` & `XnaDisplayDevice.DrawTile` (`21.05 ms/f` Farm 0.67x, `24.49 ms/f` Town 0.67x)

### Exact Root-Cause Stack (Decompiled Line-by-Line)
1. **`DynamicReflections` quadruples `Back` layer passes** (`7,424 / 8,949` tiles) + does **4 dictionary lookups per tile** (`TileIndexProperties["Water"]` → `m_cache`, `m_indexKeys`, `m_tileSheet.Properties`) — fixed in `M2` ([04-mods-audit.md](./04-mods-audit.md)).
2. **`ContentPatcherAnimations` fires `After_Draw` TWICE per tile (`2.02×`)** — fixed in `M1` ([04-mods-audit.md](./04-mods-audit.md)).
3. **Column-Major 2D Array Cache-Thrashing in `Layer.DrawNormal` (`xTile.dll`):**
   - `m_tiles` (`Tile[,]`) and `_skipMap` (`int[,]`) are indexed `[k, j]` (`X` outer, `Y` inner → `addr = k * LayerHeight + j`), yet `DrawNormal` iterates `for j (Y)` outer, `for k (X)` inner — striding **`LayerHeight × 8` bytes (~1 KB)** on EVERY tile, defeating ARM64 L1/L2 hardware prefetchers!
4. **`AnimatedTile` Recomputes 64-bit `%` and `/` 4–5× Per Draw:**
   - `TileSheet`, `TileIndex`, and `BlendMode` getters each independently run `(Layer.Map.ElapsedTime % m_animationInterval) / m_frameInterval`.
5. **Per-Tile Virtual Dispatch & `SpriteBatch.Draw` Overhead:**
   - `m_tileSheetTextures.TryGetValue(tile.TileSheet)` per tile (>95% of adjacent tiles share the same `TileSheet`), `GetTileImageBounds` `%`/`/` per tile, 4 virtual calls, `SpriteBatch.Draw(float)` → `Draw(Vector2)` → `CheckValid` → `_TuckTextureCoordinates` → rotation/flip branches.
6. **`buildingLayers` Drawn in `SpriteSortMode.Deferred` (`Game1.DrawWorld:19584-19594`):**
   - Multi-tilesheet SVE/RSV/East Scarp `Buildings` layers trigger hundreds of texture-switch draw calls.

### Optimal Design: Direct Row-Major `Layer.DrawNormal` → `SpriteBatchItem` Emitter (Beats Offscreen Chunk RT Cache!)
**Why direct emission beats offscreen chunk RT caching on Mali-G610:**
- Offscreen chunk caches add extra FBO switches + VRAM on TBDR, **cannot** work on `Front` layers (which interleave per-row `layerDepth` with farmers/NPCs/trees inside `World_Sorted`), and complicate invalidation for `AnimatedTile` & `CPA` live `SetData`.
- A direct row-major emitter works on **ALL** layers (`Back`, `Buildings`, `Front`, `AlwaysFront`), uses **0 extra VRAM / 0 FBO switches**, preserves exact `layerDepth` & animations, and runs in **`< 1.0 ms/f`** under `.NET 11` ARM64 RyuJIT!

**Implementation:**
1. Attach a `ConditionalWeakTable<Layer, FastLayerCache>` storing **row-major** `Tile[]` (`j * width + k`) + row-major `short[] skipMap` (lazily synced via `_dirtyRows` / `MarkRowDirty` hooks) and per-`TileSheet` cached `(Texture2D tex, int sheetWidth, float texelW, float texelH, float tuckX, float tuckY, bool[] waterMask)` with a 1-entry `lastTileSheet` cache.
2. Prefix `Layer.DrawNormal`: when `displayDevice is XnaDisplayDevice xna && !DR_SpecialFilterActive`:
   - Fire `BeforeDraw` only if subscribed (reuse `LayerEventArgs`).
   - Pre-reserve `SpriteBatch._batcher` capacity once per layer.
   - Tight inner loop over contiguous row-major `Tile[]`:
     - `StaticTile` (98% of tiles): direct field reads (`m_tileSheet`, `m_tileIndex`), **0 virtual calls**.
     - `AnimatedTile`: compute `frameIndex` **once**, read `m_tileFrames[frameIndex]` fields directly.
     - Emit `SpriteBatchItem` (`Texture`, `SortKey`, 4× `VertexPositionColorTexture`) directly using precomputed `tileSize = pixelZoom * 16f` and `texelW/H` (no `TryGetValue`, no `GetTileImageBounds`, no `SpriteBatch.Draw` / `CheckValid` / flip branches).
     - Notify CPA's fast O(1) tracker once per unique `TileSheet` drawn instead of 9,000×/f!
   - Fire `AfterDraw` only if subscribed.
3. **Collapse `buildingLayers` Draw Calls (`Game1.DrawWorld:19584-19594`):**
   - Tiles within a single `Layer` never overlap on a 2D grid. Close/reopen the `Deferred` batch around `buildingLayers` and draw each `buildingLayers[j]` with `SpriteSortMode.Texture` (matching `backgroundLayers` and `alwaysFrontLayers`), preserving pre-building shadows and post-building `tapToMove.targetNPC`. Collapses SVE/RSV/East Scarp `Buildings` draw calls from **hundreds → 1 per tilesheet**!

---

## Problem E4: Double `terrainFeatures` Scan & `O(W×H)` Dictionary Lookups (`GameLocation.draw = 4.20 ms`, `drawAboveFrontLayer = 2.04 ms`)

### Exact Code Proof (`StardewValley.GameLocation`)
1. **`objects` (`draw:19653-19665`):** `66 × 33 = 2,178` `OverlaidDictionary.TryGetValue(Vector2)` calls/f at `0.67x` — even on Town where `objects.Length == 7`!
2. **`terrainFeatures` (`drawFloorDecorations:19368-19380` AND `drawAboveFrontLayer:19777-19788`):** Scanned **TWICE per frame** with identical `68 × 37 = 2,516` bounds = **`5,032` `NetVector2Dictionary.TryGetValue` calls/f**!
   - **Hidden Bug:** `drawAboveFrontLayer` doesn't even check `if (terrainFeatures.Length > 0)` — it runs all 2,516 lookups even on completely empty indoor maps!
3. **Unculled Secondary Loops:** `furniture` scanned **twice** with zero viewport culling; `buildings` scanned **twice** recomputing `GetAdditionalTilePropertyRadius()` + `getSourceRect()` twice; `animals.Values` unculled; `farmers` disambiguation (`draw:330-353`) allocates/mutates even when `farmers.Count == 1`; `drawWater` indexes column-major `waterTiles[j, i]` and is called **2×/f** due to DR!

### Concrete Solution
1. **Single-Pass `terrainFeatures` Split + Empty Guard:**
   - Guard `drawAboveFrontLayer` with `if (terrainFeatures.Length == 0) return;`.
   - In `drawFloorDecorations`, collect visible non-`Flooring` `TerrainFeature`s into a static pooled `List<TerrainFeature>` (stamped with `frameId + location + viewport`) and draw directly from that list in `drawAboveFrontLayer` (**-50% `terrainFeatures` lookups on every map**!).
2. **Adaptive Sparse `O(K)` vs Dense Row-Major Flat-Grid `O(1)` Indexing:**
   - **Sparse maps** (`dict.Length * 2 < viewportTileCount`, e.g. Town `7` objects vs `2,178` tiles): iterate dictionary directly with `minX <= x < maxX && minY <= y < maxY` bounds check (**7 vs 2,178 ops**).
   - **Dense maps** (Farm `1,993` objects / `621` terrainFeatures): attach a row-major flat grid (`Object[]` / `TerrainFeature[]` sized `width * height`, synced via `OnValueAdded`/`OnValueRemoved`/`OnConflictResolve`, fallback for out-of-bounds keys) → eliminates 100% of `Vector2` hashing & `Dictionary.TryGetValue` in favor of L1-cached linear array loads!
3. **Secondary Cleanup:** Skip `_currentLocationFarmersForDisambiguating` when `farmers.Count <= 1`; viewport-cull `animals`/`furniture`/`TemporarySprites`; cache visible `buildings` from `drawFloorDecorations` for `draw`; hoist `waterColor.Value`/`layerHeight` in `drawWater` and skip when map has no water tiles.

---

## Problem E5: `Game1.UpdateLocations` (`2.54 ms/tick`, 440 Locations, ~328 Empty)

*(Detailed in [03-smapi-and-runtime.md](./03-smapi-and-runtime.md#problem-e5-game1updatelocations-254-mstick-440-locations-328-empty) alongside SMAPI `WatcherCore`.)*

---

## Problem E6: Fixed-Timestep Catch-Up Death Spiral (`IsFixedTimeStep` / `MaxElapsedTime = 500 ms`)

### Exact Code Proof (`Microsoft.Xna.Framework.Game.Tick()`, `MonoGame.Framework.dll:313-320, 860-1005`)
- Defaults: `_isFixedTimeStep = true`, `_targetElapsedTime = 16.6667 ms`, **`_maxElapsedTime = 500 ms` = up to `30` catch-up `DoUpdate()` calls in a SINGLE frame!!**
- Proven in `.NET 11` Baseline C (`S2_Farm_0.67x`): `324` updates across `98` frames (**`3.31` updates/frame**, `13.8 ms` extra update CPU per frame on top of `34.8 ms` Draw!).
- **NEVER set `IsFixedTimeStep = false`:** `Game1.UpdateGameClock`, movement, collisions, fishing bar, and combat i-frames all assume exact `16.6667 ms` fixed steps.

### 1-Line Safe Solution (ZERO Harmony Fragility!)
1. **Set `Game1.game1.MaxElapsedTime = TimeSpan.FromTicks(333335L);` (`33.33 ms` = max 2 catch-up updates/frame):**
   - Preserves **100% exact real-time game clock & physics down to 30 FPS** (`2 × 16.67 ms` updates per `33.33 ms` frame = 60 updates/sec!).
   - Instantly breaks the catch-up death spiral during GC spikes, warps, or heavy zoomed-out scenes (max 2 updates/frame instead of 4–30!).
2. **Active Pinch-Zoom Floor:** While `PinchZoom._isPinching == true`, temporarily set `MaxElapsedTime = TargetElapsedTime` (`16.67 ms` = strictly 1 update/frame), restoring `333335L` when pinching ends.
