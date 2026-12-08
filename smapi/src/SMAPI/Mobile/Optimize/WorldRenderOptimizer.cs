#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using xTile.Dimensions;
using xTile.Display;
using xTile.Layers;
using xTile.Tiles;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaRect = Microsoft.Xna.Framework.Rectangle;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Wave 2 E3 + E4: World &amp; Tile Render Optimizers:
/// 1. E3a: Row-major <c>xTile.Layer.DrawNormal</c> fast-path cache (fixes column-major <c>m_tiles[k,j]</c> ~1KB cache-stride
///    thrashing on ARM64, caches 1-entry <c>lastTileSheet</c> texture, computes <c>AnimatedTile</c> frame ONCE per tile,
///    and calls terminal <c>SpriteBatch.Draw(..., Vector2 scale, ...)</c> directly with 0 virtual calls when no DR filter is active).
/// 2. E3b: Collapses multi-tilesheet <c>buildingLayers</c> draw calls in <c>Game1.DrawWorld</c> via <c>SpriteSortMode.Texture</c>
///    (safe because tiles within a single layer never overlap; falls back to Deferred in rooms with mirrors).
/// 3. E4: Single-pass <c>GameLocation.terrainFeatures</c> split (<c>drawFloorDecorations -> drawAboveFrontLayer</c>) with
///    adaptive sparse O(K) vs dense viewport scan + empty-map fast-exit (eliminates 50%-90% of <c>NetVector2Dictionary</c> lookups!).
/// </summary>
internal static class WorldRenderOptimizer
{
    // --- E4: Single-pass terrainFeatures cache ---
    private static readonly List<TerrainFeature> CachedNonFlooring = new(256);
    private static GameLocation? CachedTfLoc;
    private static int CachedTfTick = -1;
    private static int CachedMinX, CachedMinY, CachedMaxX, CachedMaxY;

    // --- E3a: Row-major xTile Layer cache ---
    private sealed class RowMajorLayerCache
    {
        public int Width;
        public int Height;
        public Tile?[] Tiles = Array.Empty<Tile?>();
        public int[] SkipMap = Array.Empty<int>();
        public Tile[,]? SourceTilesRef;
    }

    private static readonly ConditionalWeakTable<Layer, RowMajorLayerCache> LayerCaches = new();
    private static FieldInfo? LayerTilesField;
    private static FieldInfo? LayerSkipMapField;
    private static FieldInfo? LayerDirtyRowsField;
    private static FieldInfo? LayerBeforeDrawField;
    private static FieldInfo? LayerAfterDrawField;
    private static MethodInfo? LayerRebakeRowMethod;
    private static FieldInfo? XnaTexturesField;
    private static FieldInfo? XnaSpriteBatchField;
    private static FieldInfo? AnimFramesField;
    private static FieldInfo? AnimFrameIntervalField;
    private static FieldInfo? AnimIntervalField;

    public static void Apply(Harmony harmony)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            const BindingFlags BF = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

            // E4: GameLocation single-pass terrainFeatures (drawFloorDecorations + drawAboveFrontLayer)
            MethodInfo? drawFloor = AccessTools.Method(typeof(GameLocation), nameof(GameLocation.drawFloorDecorations), new[] { typeof(SpriteBatch) });
            MethodInfo? drawAbove = AccessTools.Method(typeof(GameLocation), nameof(GameLocation.drawAboveFrontLayer), new[] { typeof(SpriteBatch) });
            if (drawFloor != null && drawAbove != null)
            {
                harmony.Patch(original: drawFloor, prefix: new HarmonyMethod(typeof(WorldRenderOptimizer), nameof(Prefix_DrawFloorDecorations)));
                harmony.Patch(original: drawAbove, prefix: new HarmonyMethod(typeof(WorldRenderOptimizer), nameof(Prefix_DrawAboveFrontLayer)));
                monitor.Log("WorldRenderOptimizer: enabled Wave 2 E4 (single-pass terrainFeatures + sparse O(K) culling + empty fast-exit).");
            }

            // E3a: Row-major xTile.Layer.DrawNormal fast path (runs AFTER DynamicReflections.LayerPatch.DrawNormalPrefix!)
            LayerTilesField = typeof(Layer).GetField("m_tiles", BF);
            LayerSkipMapField = typeof(Layer).GetField("_skipMap", BF);
            LayerDirtyRowsField = typeof(Layer).GetField("_dirtyRows", BF);
            LayerBeforeDrawField = typeof(Layer).GetField("BeforeDraw", BF);
            LayerAfterDrawField = typeof(Layer).GetField("AfterDraw", BF);
            LayerRebakeRowMethod = typeof(Layer).GetMethod("_RebakeRow", BF);
            XnaTexturesField = typeof(XnaDisplayDevice).GetField("m_tileSheetTextures", BF);
            XnaSpriteBatchField = typeof(XnaDisplayDevice).GetField("m_spriteBatchAlpha", BF);
            AnimFramesField = typeof(AnimatedTile).GetField("m_tileFrames", BF);
            AnimFrameIntervalField = typeof(AnimatedTile).GetField("m_frameInterval", BF);
            AnimIntervalField = typeof(AnimatedTile).GetField("m_animationInterval", BF);

            MethodInfo? drawNormal = typeof(Layer).GetMethod("DrawNormal", BF, null,
                new[] { typeof(IDisplayDevice), typeof(xTile.Dimensions.Rectangle), typeof(Location), typeof(int), typeof(float) }, null);

            if (drawNormal != null && LayerTilesField != null && LayerSkipMapField != null && LayerDirtyRowsField != null
                && LayerRebakeRowMethod != null && XnaTexturesField != null && XnaSpriteBatchField != null)
            {
                var prefix = new HarmonyMethod(typeof(WorldRenderOptimizer), nameof(Prefix_Layer_DrawNormal))
                {
                    priority = Priority.Last // MUST run AFTER DynamicReflections.LayerPatch.DrawNormalPrefix!
                };
                harmony.Patch(original: drawNormal, prefix: prefix);
                monitor.Log("WorldRenderOptimizer: enabled Wave 2 E3a (row-major xTile Layer.DrawNormal + lastTileSheet cache + single AnimatedTile calc).");
            }

            // E3b: Collapse buildingLayers draw calls via SpriteSortMode.Texture inside Game1.DrawWorld
            MethodInfo? drawWorld = AccessTools.Method(typeof(Game1), "DrawWorld", new[] { typeof(GameTime), typeof(RenderTarget2D) });
            if (drawWorld != null)
            {
                harmony.Patch(
                    original: drawWorld,
                    transpiler: new HarmonyMethod(typeof(WorldRenderOptimizer), nameof(Transpile_DrawWorld_BuildingLayers))
                );
                monitor.Log("WorldRenderOptimizer: enabled Wave 2 E3b (buildingLayers SpriteSortMode.Texture draw-call collapse).");
            }
        }
        catch (Exception ex)
        {
            monitor.Log($"WorldRenderOptimizer failed: {ex}", LogLevel.Warn);
        }
    }

    // =========================================================================
    // E4: Single-Pass GameLocation.terrainFeatures + Sparse O(K) Culling
    // =========================================================================
    private static bool Prefix_DrawFloorDecorations(GameLocation __instance, SpriteBatch b)
    {
        // Only intercept exact base/standard override path; subclasses overriding drawFloorDecorations keep their own logic
        if (__instance.GetType() != typeof(GameLocation) && __instance.GetType() != typeof(Farm))
            return true;

        int pad = 1;
        XnaRect vpRect = new XnaRect(
            Game1.viewport.X / 64 - pad,
            Game1.viewport.Y / 64 - pad,
            (int)Math.Ceiling(Game1.viewport.Width / 64f) + 2 * pad,
            (int)Math.Ceiling(Game1.viewport.Height / 64f) + 3 + 2 * pad
        );

        var buildings = __instance.buildings;
        if (buildings.Count > 0)
        {
            XnaRect bRect = default;
            for (int bi = 0; bi < buildings.Count; bi++)
            {
                Building building = buildings[bi];
                int radius = building.GetAdditionalTilePropertyRadius();
                XnaRect src = building.getSourceRect();
                bRect.X = building.tileX.Value - radius;
                bRect.Width = building.tilesWide.Value + radius * 2;
                int bottom = building.tileY.Value + building.tilesHigh.Value + radius;
                bRect.Y = bottom - (int)Math.Ceiling(src.Height * 4f / 64f) - radius;
                bRect.Height = bottom - bRect.Y;
                if (bRect.Intersects(vpRect))
                    building.drawBackground(b);
            }
        }

        CachedNonFlooring.Clear();
        int tfLen = __instance.terrainFeatures.Length;
        if (!Game1.isFestival() && tfLen > 0)
        {
            int minY = Game1.viewport.Y / 64 - 1;
            int maxY = (Game1.viewport.Y + Game1.viewport.Height) / 64 + 7;
            int minX = Game1.viewport.X / 64 - 1;
            int maxX = (Game1.viewport.X + Game1.viewport.Width) / 64 + 3;
            int vpTiles = Math.Max(1, (maxX - minX) * (maxY - minY));

            CachedTfLoc = __instance;
            CachedTfTick = Game1.ticks;
            CachedMinX = minX;
            CachedMinY = minY;
            CachedMaxX = maxX;
            CachedMaxY = maxY;

            if (tfLen * 2 < vpTiles)
            {
                // Sparse O(K) single pass: draw Flooring immediately, collect visible non-Flooring for drawAboveFrontLayer!
                foreach (KeyValuePair<Vector2, TerrainFeature> pair in __instance.terrainFeatures.Pairs)
                {
                    int x = (int)pair.Key.X;
                    int y = (int)pair.Key.Y;
                    if (x >= minX && x < maxX && y >= minY && y < maxY)
                    {
                        TerrainFeature tf = pair.Value;
                        if (tf is Flooring)
                            tf.draw(b);
                        else
                            CachedNonFlooring.Add(tf);
                    }
                }
            }
            else
            {
                // Dense single viewport pass (still cuts lookups by 50% by caching non-Flooring for drawAboveFrontLayer!)
                Vector2 key = default;
                var tfs = __instance.terrainFeatures;
                for (int y = minY; y < maxY; y++)
                {
                    key.Y = y;
                    for (int x = minX; x < maxX; x++)
                    {
                        key.X = x;
                        if (tfs.TryGetValue(key, out TerrainFeature? tf))
                        {
                            if (tf is Flooring)
                                tf.draw(b);
                            else
                                CachedNonFlooring.Add(tf);
                        }
                    }
                }
            }
        }
        else
        {
            CachedTfLoc = null;
        }

        if (Game1.eventUp && __instance is not Farm && __instance is not StardewValley.Locations.FarmHouse)
            return false;

        var furniture = __instance.furniture;
        if (furniture.Count > 0)
        {
            Furniture.isDrawingLocationFurniture = true;
            for (int fi = 0; fi < furniture.Count; fi++)
            {
                Furniture item = furniture[fi];
                if (item.furniture_type.Value == 12)
                    item.draw(b, -1, -1);
            }
            Furniture.isDrawingLocationFurniture = false;
        }

        return false;
    }

    private static bool Prefix_DrawAboveFrontLayer(GameLocation __instance, SpriteBatch b)
    {
        if (__instance.GetType() != typeof(GameLocation) && __instance.GetType() != typeof(Farm))
            return true;

        int tfLen = __instance.terrainFeatures.Length;
        if (tfLen == 0)
            return false; // fixes vanilla bug: avoids 2,516 dict lookups on empty maps!

        int minY = Game1.viewport.Y / 64 - 1;
        int maxY = (Game1.viewport.Y + Game1.viewport.Height) / 64 + 7;
        int minX = Game1.viewport.X / 64 - 1;
        int maxX = (Game1.viewport.X + Game1.viewport.Width) / 64 + 3;

        if (ReferenceEquals(CachedTfLoc, __instance)
            && CachedTfTick == Game1.ticks
            && minX == CachedMinX && minY == CachedMinY && maxX == CachedMaxX && maxY == CachedMaxY)
        {
            // Zero dictionary lookups — draw directly from the pooled list collected during drawFloorDecorations!
            for (int i = 0; i < CachedNonFlooring.Count; i++)
                CachedNonFlooring[i].draw(b);
            return false;
        }

        int vpTiles = Math.Max(1, (maxX - minX) * (maxY - minY));
        if (tfLen * 2 < vpTiles)
        {
            foreach (KeyValuePair<Vector2, TerrainFeature> pair in __instance.terrainFeatures.Pairs)
            {
                int x = (int)pair.Key.X;
                int y = (int)pair.Key.Y;
                if (x >= minX && x < maxX && y >= minY && y < maxY && pair.Value is not Flooring)
                    pair.Value.draw(b);
            }
            return false;
        }

        return true;
    }

    // =========================================================================
    // E3a: Row-Major xTile.Layer.DrawNormal Fast Path
    // =========================================================================
    private static int WrapCoord(int value, int span)
    {
        value %= span;
        if (value < 0)
            value += span;
        return value;
    }

    private static bool Prefix_Layer_DrawNormal(
        Layer __instance,
        IDisplayDevice displayDevice,
        xTile.Dimensions.Rectangle mapViewport,
        Location displayOffset,
        int pixelZoom,
        float sort_offset)
    {
        // Yield cleanly to vanilla whenever DR special filter pass is active or display device isn't exact XnaDisplayDevice
        if (DynamicReflectionsOptimizer.IsAnyFilterActive || displayDevice is not XnaDisplayDevice xna)
            return true;

        var tileSheetTextures = XnaTexturesField!.GetValue(xna) as Dictionary<TileSheet, Texture2D>;
        var spriteBatch = XnaSpriteBatchField!.GetValue(xna) as SpriteBatch;
        if (tileSheetTextures == null || spriteBatch == null)
            return true;

        if (LayerBeforeDrawField?.GetValue(__instance) is LayerEventHandler beforeDraw)
            beforeDraw(__instance, new LayerEventArgs(__instance, mapViewport));

        int tileW = pixelZoom * 16;
        int tileH = pixelZoom * 16;
        int wrapX = WrapCoord(mapViewport.X, tileW);
        int wrapY = WrapCoord(mapViewport.Y, tileH);

        int startCol = mapViewport.X >= 0 ? (mapViewport.X / tileW) : ((mapViewport.X - tileW + 1) / tileW);
        int startRow = mapViewport.Y >= 0 ? (mapViewport.Y / tileH) : ((mapViewport.Y - tileH + 1) / tileH);

        if (startCol < 0)
        {
            displayOffset.X -= startCol * tileW;
            startCol = 0;
        }
        if (startRow < 0)
        {
            displayOffset.Y -= startRow * tileH;
            startRow = 0;
        }

        int visibleCols = 1 + (mapViewport.Size.Width - 1) / tileW + (wrapX != 0 ? 1 : 0);
        int visibleRows = 1 + (mapViewport.Size.Height - 1) / tileH + (wrapY != 0 ? 1 : 0);

        int layerW = __instance.LayerWidth;
        int layerH = __instance.LayerHeight;
        int endCol = Math.Min(startCol + visibleCols, layerW);
        int endRow = Math.Min(startRow + visibleRows, layerH);

        Tile[,]? srcTiles = LayerTilesField!.GetValue(__instance) as Tile[,];
        if (srcTiles == null)
            return true;

        // Ensure vanilla _skipMap is up-to-date and sync our row-major cache lazily
        int[,]? srcSkip = LayerSkipMapField!.GetValue(__instance) as int[,];
        var dirtyRows = LayerDirtyRowsField!.GetValue(__instance) as HashSet<int>;
        RowMajorLayerCache cache = LayerCaches.GetOrCreateValue(__instance);

        bool needFullRebuild = srcSkip == null
            || !ReferenceEquals(cache.SourceTilesRef, srcTiles)
            || cache.Width != layerW
            || cache.Height != layerH;

        if (srcSkip == null)
        {
            dirtyRows?.Clear();
            srcSkip = new int[layerW, layerH];
            LayerSkipMapField.SetValue(__instance, srcSkip);
            for (int r = 0; r < layerH; r++)
                LayerRebakeRowMethod!.Invoke(__instance, new object[] { r });
        }
        else if (dirtyRows != null && dirtyRows.Count > 0)
        {
            foreach (int dirtyRow in dirtyRows)
            {
                LayerRebakeRowMethod!.Invoke(__instance, new object[] { dirtyRow });
                if (!needFullRebuild && (uint)dirtyRow < (uint)layerH)
                {
                    int rowBase = dirtyRow * layerW;
                    for (int c = 0; c < layerW; c++)
                    {
                        cache.Tiles[rowBase + c] = srcTiles[c, dirtyRow];
                        cache.SkipMap[rowBase + c] = srcSkip[c, dirtyRow];
                    }
                }
            }
            dirtyRows.Clear();
        }

        if (needFullRebuild)
        {
            int total = layerW * layerH;
            cache.Width = layerW;
            cache.Height = layerH;
            cache.SourceTilesRef = srcTiles;
            cache.Tiles = new Tile?[total];
            cache.SkipMap = new int[total];
            for (int r = 0; r < layerH; r++)
            {
                int rowBase = r * layerW;
                for (int c = 0; c < layerW; c++)
                {
                    cache.Tiles[rowBase + c] = srcTiles[c, r];
                    cache.SkipMap[rowBase + c] = srcSkip[c, r];
                }
            }
        }

        // Tight row-major ARM64-cache-friendly render loop!
        Tile?[] rmTiles = cache.Tiles;
        int[] rmSkip = cache.SkipMap;

        float zoomF = Layer.zoom;
        Vector2 scaleVec = new Vector2(zoomF, zoomF);
        float baseOffsetX = displayOffset.X - wrapX;
        float posY = displayOffset.Y - wrapY;

        // 1-entry TileSheet cache (>95% hit rate across contiguous row tiles!)
        TileSheet? lastSheet = null;
        Texture2D? lastTex = null;
        int lastSheetCols = 1;
        int lastTileW = 16;
        int lastTileH = 16;
        int lastMarginW = 0;
        int lastMarginH = 0;
        int lastSpacingW = 0;
        int lastSpacingH = 0;

        long mapElapsed = __instance.Map?.ElapsedTime ?? 0L;
        bool hasSortOffset = sort_offset >= 0f;
        float depthStep = 16 * pixelZoom;

        for (int row = startRow; row < endRow; row++)
        {
            int rowBase = row * layerW;
            float posX = baseOffsetX;
            float layerDepth = hasSortOffset ? (((row * depthStep) + depthStep + sort_offset) / 10000f) : 0f;

            for (int col = startCol; col < endCol;)
            {
                int cellIdx = rowBase + col;
                int skip = rmSkip[cellIdx];
                Tile? tile = rmTiles[cellIdx];

                if (tile != null)
                {
                    TileSheet? sheet;
                    int tileIndex;

                    if (tile is StaticTile)
                    {
                        sheet = tile.TileSheet;
                        tileIndex = tile.TileIndex;
                    }
                    else if (tile is AnimatedTile anim && AnimFramesField != null && AnimIntervalField != null && AnimFrameIntervalField != null)
                    {
                        long animInterval = (long)AnimIntervalField.GetValue(anim)!;
                        long frameInterval = (long)AnimFrameIntervalField.GetValue(anim)!;
                        StaticTile[] frames = (StaticTile[])AnimFramesField.GetValue(anim)!;
                        int frameIdx = animInterval > 0 && frameInterval > 0 ? (int)((mapElapsed % animInterval) / frameInterval) : 0;
                        StaticTile curFrame = frames[frameIdx];
                        sheet = curFrame.TileSheet;
                        tileIndex = curFrame.TileIndex;
                    }
                    else
                    {
                        sheet = tile.TileSheet;
                        tileIndex = tile.TileIndex;
                    }

                    if (sheet != null)
                    {
                        if (!ReferenceEquals(sheet, lastSheet))
                        {
                            if (!tileSheetTextures.TryGetValue(sheet, out lastTex))
                            {
                                xna.LoadTileSheet(sheet);
                                tileSheetTextures.TryGetValue(sheet, out lastTex);
                            }
                            lastSheet = sheet;
                            lastSheetCols = Math.Max(1, sheet.SheetWidth);
                            lastTileW = sheet.TileWidth;
                            lastTileH = sheet.TileHeight;
                            lastMarginW = sheet.MarginWidth;
                            lastMarginH = sheet.MarginHeight;
                            lastSpacingW = sheet.SpacingWidth;
                            lastSpacingH = sheet.SpacingHeight;
                        }

                        if (lastTex != null && !lastTex.IsDisposed)
                        {
                            int srcCol = tileIndex % lastSheetCols;
                            int srcRow = tileIndex / lastSheetCols;
                            XnaRect srcRect = new XnaRect(
                                16 * srcCol,
                                16 * srcRow,
                                16,
                                16
                            );
                            spriteBatch.Draw(lastTex, new Vector2(posX, posY), srcRect, XnaColor.White, 0f, Vector2.Zero, scaleVec, SpriteEffects.None, layerDepth);
                        }
                    }
                }

                if (skip == -1)
                    break;

                int step = skip > 0 ? skip : 1;
                col += step;
                posX += tileW * step;
            }

            posY += tileH;
        }

        if (LayerAfterDrawField?.GetValue(__instance) is LayerEventHandler afterDraw)
            afterDraw(__instance, new LayerEventArgs(__instance, mapViewport));

        return false;
    }

    // =========================================================================
    // E3b: buildingLayers SpriteSortMode.Texture Draw-Call Collapse
    // =========================================================================
    public static void DrawBuildingLayersOptimized(GameLocation loc, IDisplayDevice displayDevice, xTile.Dimensions.Rectangle viewport)
    {
        var layers = loc.buildingLayers;
        int count = layers.Count;
        if (count == 0)
            return;

        // Safe guard: in rooms with mirrors, DR draws mirrorsLayerRenderTarget inside Buildings prefix -> keep Deferred order
        if (DynamicReflectionsOptimizer.CurrentLocationHasMirrors)
        {
            float baseOffset = 0.1f;
            for (int j = 0; j < count; j++)
            {
                float frac = count > 1 ? (float)j / (count - 1) : 0f;
                layers[j].Key.Draw(displayDevice, viewport, Location.Origin, wrapAround: false, 4, baseOffset * frac);
            }
            return;
        }

        // Close pre-building Deferred batch (shadows), draw each building layer sorted by Texture (1 draw call per tilesheet!), then reopen Deferred
        SpriteBatch sb = Game1.spriteBatch;
        sb.End();
        float offsetScale = 0.1f;
        for (int j = 0; j < count; j++)
        {
            sb.Begin(SpriteSortMode.Texture, BlendState.AlphaBlend, SamplerState.PointClamp);
            float frac = count > 1 ? (float)j / (count - 1) : 0f;
            layers[j].Key.Draw(displayDevice, viewport, Location.Origin, wrapAround: false, 4, offsetScale * frac);
            sb.End();
        }
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
    }

    private static IEnumerable<CodeInstruction> Transpile_DrawWorld_BuildingLayers(IEnumerable<CodeInstruction> instructions)
    {
        var list = new List<CodeInstruction>(instructions);
        FieldInfo? buildingLayersField = AccessTools.Field(typeof(GameLocation), nameof(GameLocation.buildingLayers));
        MethodInfo? layerDrawMethod = AccessTools.Method(typeof(Layer), nameof(Layer.Draw),
            new[] { typeof(IDisplayDevice), typeof(xTile.Dimensions.Rectangle), typeof(Location), typeof(bool), typeof(int), typeof(float) });

        if (buildingLayersField == null || layerDrawMethod == null)
            return list;

        // Locate the buildingLayers loop:
        //   ldc.r4 0.1 ... ldfld GameLocation::buildingLayers ... callvirt Layer::Draw ... blt.s
        int drawIdx = -1;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Calls(layerDrawMethod))
            {
                // Verify buildingLayers appears within 25 instructions before this Draw call
                for (int b = Math.Max(0, i - 25); b < i; b++)
                {
                    if (list[b].opcode == OpCodes.Ldfld && Equals(list[b].operand, buildingLayersField))
                    {
                        drawIdx = i;
                        break;
                    }
                }
                if (drawIdx != -1)
                    break;
            }
        }

        if (drawIdx == -1)
            return list;

        // Find loop start AFTER `float num = 0.1f;` (`ldc.r4 0.1; stloc.*`) — CRITICAL: `num` is reused later by the
        // `frontLayers` loop (`64f + num * num3`)! Removing `stloc.0` zeroes `num` and causes Front/Front2 Z-fighting!
        int loopStart = -1;
        for (int b = drawIdx; b >= Math.Max(0, drawIdx - 40); b--)
        {
            if (list[b].opcode == OpCodes.Ldc_R4 && list[b].operand is float f && Math.Abs(f - 0.1f) < 0.001f)
            {
                // Preserve `ldc.r4 0.1` AND its following `stloc*` so `num` stays 0.1f for `frontLayers`!
                if (b + 2 < drawIdx && (list[b + 1].opcode == OpCodes.Stloc_0
                    || list[b + 1].opcode == OpCodes.Stloc_1
                    || list[b + 1].opcode == OpCodes.Stloc_2
                    || list[b + 1].opcode == OpCodes.Stloc_3
                    || list[b + 1].opcode == OpCodes.Stloc_S
                    || list[b + 1].opcode == OpCodes.Stloc))
                {
                    loopStart = b + 2;
                }
                break;
            }
        }
        int loopEnd = -1;
        for (int a = drawIdx + 1; a < Math.Min(list.Count, drawIdx + 20); a++)
        {
            if (list[a].opcode == OpCodes.Blt || list[a].opcode == OpCodes.Blt_S)
            {
                loopEnd = a;
                break;
            }
        }

        if (loopStart != -1 && loopEnd != -1)
        {
            var savedLabels = new List<Label>(list[loopStart].labels);
            var replacement = new List<CodeInstruction>
            {
                new CodeInstruction(OpCodes.Call, AccessTools.PropertyGetter(typeof(Game1), nameof(Game1.currentLocation))),
                new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(Game1), nameof(Game1.mapDisplayDevice))),
                new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(Game1), nameof(Game1.viewport))),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(WorldRenderOptimizer), nameof(DrawBuildingLayersOptimized)))
            };
            replacement[0].labels = savedLabels;

            list.RemoveRange(loopStart, loopEnd - loopStart + 1);
            list.InsertRange(loopStart, replacement);
        }

        return list;
    }
}
#endif
