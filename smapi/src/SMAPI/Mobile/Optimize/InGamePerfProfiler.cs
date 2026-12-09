#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Internal;
using StardewValley;
using StardewValley.Mobile;
using StardewValley.TerrainFeatures;
using xTile.Display;
using xTile.Layers;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Opt-in, zero-overhead-when-inactive in-game frame, render, GC, and per-mod micro-profiler.
/// Activated solely via console/ADB command (<c>perf_profile &lt;seconds&gt; [label]</c>).
/// Dynamically attaches Harmony timing probes on start and unpatches all probes immediately on finish.
/// </summary>
internal static class InGamePerfProfiler
{
    private const string HarmonyId = "SMAPI.InGamePerfProfiler";
    private const int MaxSamples = 4096;

    public static volatile bool IsActive;

    private static Harmony? _harmony;
    private static IMonitor? _monitor;
    private static string _label = "default";
    private static long _startWallTicks;
    private static long _endWallTicks;
    private static long _lastFrameTicks;

    // GC baseline
    private static int _gc0Start, _gc1Start, _gc2Start;
    private static long _allocStart;
    private static TimeSpan _gcPauseStart;

    // Per-frame arrays (pre-allocated, 0 alloc during profiling)
    private static int _frameCount;
    private static int _updateCount;
    private static int _drawCount;
    private static readonly double[] _frameMs = new double[MaxSamples];
    private static readonly double[] _updateMs = new double[MaxSamples];
    private static readonly double[] _drawMs = new double[MaxSamples];
    private static readonly double[] _swapMs = new double[MaxSamples];
    private static readonly long[] _frameAllocBytes = new long[MaxSamples];

    // Hardware GraphicsMetrics sums
    private static long _sumDrawCalls, _sumSprites, _sumPrimitives, _sumTargets, _sumTextures;
    private static long _maxDrawCalls, _maxSprites, _maxTargets;

    // Frame-level accumulators (ticks & counts)
    private static long _watchersUpdateTicks, _watchersUpdateAlloc;
    private static long _watchersSnapTicks, _watchersSnapAlloc;
    private static long _watchersResetTicks, _watchersResetAlloc;

    private static long _updateLocationsTicks, _updateLocationsCalls, _updateLocationsAlloc;
    private static long _drawLightingTicks, _drawLightingCalls;
    private static long _drawWaterTicks, _drawWaterCalls;
    private static long _drawFloorTicks, _drawFloorCalls;
    private static long _drawLocTicks, _drawLocCalls;
    private static long _drawAboveFrontTicks, _drawAboveFrontCalls;
    private static long _renderScreenBufTicks, _renderScreenBufCalls;
    private static long _refreshWindowCalls, _refreshWindowTicks;

    private static long _layerDrawNormalTicks, _layerDrawNormalCalls;
    private static long _drawTileTicks, _drawTileCalls;
    private static long _drawBatchTicks, _drawBatchCalls, _drawBatchMaxItems;
    private static long _flushVertexTicks, _flushVertexCalls;
    private static long _swapBuffersTicks, _swapBuffersCalls;

    // Targeted mod hot-patch probes
    private static long _cpaAfterDrawTicks, _cpaAfterDrawCalls, _cpaAfterDrawAlloc;
    private static long _drLoadRenderersTicks, _drLoadRenderersCalls;
    private static long _drDrawTileTicks, _drDrawTileCalls;
    private static long _drDrawNormalTicks, _drDrawNormalCalls;
    private static long _drDrawWaterTicks, _drDrawWaterCalls;
    private static long _uiisHideTreeTicks, _uiisHideTreeCalls;
    private static long _mistyWaterTileTicks, _mistyWaterTileCalls;
    private static long _questHelperNpcTicks, _questHelperNpcCalls;

    // Current frame scratch
    private static long _curUpdateT0, _curUpdateA0;
    private static long _curDrawT0, _curDrawA0;
    private static double _curFrameSwapMs;
    private static GraphicsMetrics _drawMetricsBefore;

    // ThreadStatic nested timers for Harmony probes
    [ThreadStatic] private static long _tUpdateLoc, _aUpdateLoc;
    [ThreadStatic] private static long _tLighting, _tWater, _tFloor, _tLocDraw, _tAboveFront, _tRenderBuf, _tRefreshWin;
    [ThreadStatic] private static long _tLayerDraw, _tDrawTile, _tDrawBatch, _tFlushVert, _tSwap;
    [ThreadStatic] private static long _tCpa, _aCpa;
    [ThreadStatic] private static long _tDrLoad, _tDrTile, _tDrLayer, _tDrWater;
    [ThreadStatic] private static long _tUiisTree, _tMistyWater, _tQuestNpc;

    private static FieldInfo? _batchItemCountField;

    // Pinch-zoom stress test state
    private static bool _pinchSimActive;
    private static long _pinchSimEndTicks;
    private static float _pinchSimDir = 1f;
    private static float _pinchSimZoom = 0.72f;

    // Per-mod event handler stats
    private sealed class HandlerStat
    {
        public long Calls;
        public long Ticks;
        public long MaxTicks;
        public long AllocBytes;
    }

    private static readonly Dictionary<string, HandlerStat> _eventStats = new(256, StringComparer.Ordinal);
    private static readonly Dictionary<string, Dictionary<string, HandlerStat>> _eventStatBuckets = new(32, StringComparer.Ordinal);

    private static double TicksToMs(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    private static double TicksToUs(long ticks) => ticks * 1_000_000.0 / Stopwatch.Frequency;

    public static void Start(double durationSeconds, string label, IMonitor monitor, bool simulatePinch = false)
    {
        if (IsActive)
        {
            monitor.Log("InGamePerfProfiler: already running.", LogLevel.Warn);
            return;
        }

        _monitor = monitor;
        _label = string.IsNullOrWhiteSpace(label) ? "profile" : label;
        ResetCounters();

        _harmony ??= new Harmony(HarmonyId);
        AttachProbes(_harmony, monitor);

        _gc0Start = GC.CollectionCount(0);
        _gc1Start = GC.CollectionCount(1);
        _gc2Start = GC.CollectionCount(2);
        _gcPauseStart = GC.GetTotalPauseDuration();
        _allocStart = GC.GetAllocatedBytesForCurrentThread();

        long now = Stopwatch.GetTimestamp();
        _startWallTicks = now;
        _lastFrameTicks = now;
        _endWallTicks = now + (long)(durationSeconds * Stopwatch.Frequency);

        if (simulatePinch)
        {
            _pinchSimActive = true;
            _pinchSimEndTicks = _endWallTicks;
            _pinchSimZoom = Math.Max(PinchZoom.Instance.MinZoom + 0.02f, 0.72f);
            _pinchSimDir = 1f;
        }
        else
        {
            _pinchSimActive = false;
        }

        IsActive = true;
        monitor.Log($"[PerfProfiler] Started '{_label}' for {durationSeconds:F1}s (pinchSim={simulatePinch})...", LogLevel.Info);
    }

    public static void RecordWatchers(long updateTicks, long updateAlloc, long snapTicks, long snapAlloc, long resetTicks, long resetAlloc)
    {
        if (!IsActive) return;
        _watchersUpdateTicks += updateTicks;
        _watchersUpdateAlloc += updateAlloc;
        _watchersSnapTicks += snapTicks;
        _watchersSnapAlloc += snapAlloc;
        _watchersResetTicks += resetTicks;
        _watchersResetAlloc += resetAlloc;
    }

    public static void RecordEventHandler(string eventName, string modName, long ticks, long allocBytes)
    {
        if (!IsActive) return;
        if (!_eventStatBuckets.TryGetValue(eventName, out var byMod))
            _eventStatBuckets[eventName] = byMod = new Dictionary<string, HandlerStat>(64, StringComparer.Ordinal);
        if (!byMod.TryGetValue(modName, out var stat))
        {
            stat = new HandlerStat();
            byMod[modName] = stat;
            _eventStats[$"{eventName}::{modName}"] = stat;
        }
        stat.Calls++;
        stat.Ticks += ticks;
        if (ticks > stat.MaxTicks) stat.MaxTicks = ticks;
        if (allocBytes > 0) stat.AllocBytes += allocBytes;
    }

    private static void ResetCounters()
    {
        _frameCount = _updateCount = _drawCount = 0;
        _sumDrawCalls = _sumSprites = _sumPrimitives = _sumTargets = _sumTextures = 0;
        _maxDrawCalls = _maxSprites = _maxTargets = 0;
        _watchersUpdateTicks = _watchersUpdateAlloc = 0;
        _watchersSnapTicks = _watchersSnapAlloc = 0;
        _watchersResetTicks = _watchersResetAlloc = 0;
        _updateLocationsTicks = _updateLocationsCalls = _updateLocationsAlloc = 0;
        _drawLightingTicks = _drawLightingCalls = 0;
        _drawWaterTicks = _drawWaterCalls = 0;
        _drawFloorTicks = _drawFloorCalls = 0;
        _drawLocTicks = _drawLocCalls = 0;
        _drawAboveFrontTicks = _drawAboveFrontCalls = 0;
        _renderScreenBufTicks = _renderScreenBufCalls = 0;
        _refreshWindowCalls = _refreshWindowTicks = 0;
        _layerDrawNormalTicks = _layerDrawNormalCalls = 0;
        _drawTileTicks = _drawTileCalls = 0;
        _drawBatchTicks = _drawBatchCalls = _drawBatchMaxItems = 0;
        _flushVertexTicks = _flushVertexCalls = 0;
        _swapBuffersTicks = _swapBuffersCalls = 0;
        _cpaAfterDrawTicks = _cpaAfterDrawCalls = _cpaAfterDrawAlloc = 0;
        _drLoadRenderersTicks = _drLoadRenderersCalls = 0;
        _drDrawTileTicks = _drDrawTileCalls = 0;
        _drDrawNormalTicks = _drDrawNormalCalls = 0;
        _drDrawWaterTicks = _drDrawWaterCalls = 0;
        _uiisHideTreeTicks = _uiisHideTreeCalls = 0;
        _mistyWaterTileTicks = _mistyWaterTileCalls = 0;
        _questHelperNpcTicks = _questHelperNpcCalls = 0;
        _curFrameSwapMs = 0;
        _eventStats.Clear();
        _eventStatBuckets.Clear();
    }

    private static void TryPatch(Harmony h, MethodBase? target, string? prefix, string? postfix, IMonitor monitor, string tag)
    {
        if (target == null) return;
        try
        {
            var pre = prefix != null ? new HarmonyMethod(typeof(InGamePerfProfiler), prefix) { priority = Priority.First } : null;
            var post = postfix != null ? new HarmonyMethod(typeof(InGamePerfProfiler), postfix) { priority = Priority.Last } : null;
            h.Patch(target, prefix: pre, postfix: post);
        }
        catch (Exception ex)
        {
            monitor.Log($"[PerfProfiler] Skip probe {tag}: {ex.Message}", LogLevel.Trace);
        }
    }

    private static Type? FindLoadedType(string fullOrSuffixName)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type? t = asm.GetType(fullOrSuffixName, false);
                if (t != null) return t;
            }
            catch { }
        }
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                foreach (var t in asm.GetTypes())
                {
                    if (t.FullName != null && t.FullName.EndsWith(fullOrSuffixName, StringComparison.Ordinal))
                        return t;
                }
            }
            catch { }
        }
        return null;
    }

    private static void AttachProbes(Harmony h, IMonitor monitor)
    {
        // Core Game1 Update & Draw
        TryPatch(h, AccessTools.Method(typeof(Game1), "Update", new[] { typeof(GameTime) }), nameof(Pre_Game1_Update), nameof(Post_Game1_Update), monitor, "Game1.Update");
        TryPatch(h, AccessTools.Method(typeof(Game1), "Draw", new[] { typeof(GameTime) }), nameof(Pre_Game1_Draw), nameof(Post_Game1_Draw), monitor, "Game1.Draw");
        TryPatch(h, AccessTools.Method(typeof(Game1), "UpdateLocations", new[] { typeof(GameTime) }), nameof(Pre_UpdateLocations), nameof(Post_UpdateLocations), monitor, "Game1.UpdateLocations");
        TryPatch(h, AccessTools.Method(typeof(Game1), "DrawLighting", new[] { typeof(GameTime), typeof(RenderTarget2D) }), nameof(Pre_DrawLighting), nameof(Post_DrawLighting), monitor, "Game1.DrawLighting");
        TryPatch(h, AccessTools.Method(typeof(Game1), "renderScreenBuffer", new[] { typeof(RenderTarget2D) }), nameof(Pre_RenderScreenBuffer), nameof(Post_RenderScreenBuffer), monitor, "Game1.renderScreenBuffer");
        TryPatch(h, AccessTools.Method(typeof(Game1), "refreshWindowSettings"), nameof(Pre_RefreshWindowSettings), nameof(Post_RefreshWindowSettings), monitor, "Game1.refreshWindowSettings");

        // GameLocation draw phases
        TryPatch(h, AccessTools.Method(typeof(GameLocation), nameof(GameLocation.drawWater), new[] { typeof(SpriteBatch) }), nameof(Pre_DrawWater), nameof(Post_DrawWater), monitor, "GameLocation.drawWater");
        TryPatch(h, AccessTools.Method(typeof(GameLocation), nameof(GameLocation.drawFloorDecorations), new[] { typeof(SpriteBatch) }), nameof(Pre_DrawFloor), nameof(Post_DrawFloor), monitor, "GameLocation.drawFloorDecorations");
        TryPatch(h, AccessTools.Method(typeof(GameLocation), nameof(GameLocation.draw), new[] { typeof(SpriteBatch) }), nameof(Pre_DrawLocation), nameof(Post_DrawLocation), monitor, "GameLocation.draw");
        TryPatch(h, AccessTools.Method(typeof(GameLocation), nameof(GameLocation.drawAboveFrontLayer), new[] { typeof(SpriteBatch) }), nameof(Pre_DrawAboveFront), nameof(Post_DrawAboveFront), monitor, "GameLocation.drawAboveFrontLayer");

        // xTile Layer & DisplayDevice
        TryPatch(h, AccessTools.Method(typeof(Layer), "DrawNormal"), nameof(Pre_LayerDrawNormal), nameof(Post_LayerDrawNormal), monitor, "Layer.DrawNormal");
        TryPatch(h, AccessTools.Method(typeof(XnaDisplayDevice), nameof(XnaDisplayDevice.DrawTile)), nameof(Pre_DrawTile), nameof(Post_DrawTile), monitor, "XnaDisplayDevice.DrawTile");

        // MonoGame SpriteBatcher & SwapBuffers
        Type? sbType = AccessTools.TypeByName("Microsoft.Xna.Framework.Graphics.SpriteBatcher");
        if (sbType != null)
        {
            _batchItemCountField = AccessTools.Field(sbType, "_batchItemCount");
            TryPatch(h, AccessTools.Method(sbType, "DrawBatch"), nameof(Pre_DrawBatch), nameof(Post_DrawBatch), monitor, "SpriteBatcher.DrawBatch");
            TryPatch(h, AccessTools.Method(sbType, "FlushVertexArray"), nameof(Pre_FlushVertexArray), nameof(Post_FlushVertexArray), monitor, "SpriteBatcher.FlushVertexArray");
        }
        Type? viewType = AccessTools.TypeByName("Microsoft.Xna.Framework.MonoGameAndroidGameView");
        if (viewType != null)
            TryPatch(h, AccessTools.Method(viewType, "SwapBuffers"), nameof(Pre_SwapBuffers), nameof(Post_SwapBuffers), monitor, "MonoGameAndroidGameView.SwapBuffers");

        // Targeted Mod Probes
        Type? cpaPatch = FindLoadedType("ContentPatcherAnimations.Patches.SpriteBatchPatcher");
        if (cpaPatch != null)
            TryPatch(h, AccessTools.Method(cpaPatch, "After_Draw"), nameof(Pre_CpaAfterDraw), nameof(Post_CpaAfterDraw), monitor, "CPA.After_Draw");

        Type? drMod = FindLoadedType("DynamicReflections.DynamicReflections");
        if (drMod != null)
            TryPatch(h, AccessTools.Method(drMod, "LoadRenderers"), nameof(Pre_DrLoadRenderers), nameof(Post_DrLoadRenderers), monitor, "DR.LoadRenderers");

        Type? drTile = FindLoadedType("DynamicReflections.Framework.Patches.Tiles.DisplayDevicePatch");
        if (drTile != null)
            TryPatch(h, AccessTools.Method(drTile, "DrawTilePrefix"), nameof(Pre_DrDrawTile), nameof(Post_DrDrawTile), monitor, "DR.DrawTilePrefix");

        Type? drLayer = FindLoadedType("DynamicReflections.Framework.Patches.Tiles.LayerPatch");
        if (drLayer != null)
        {
            TryPatch(h, AccessTools.Method(drLayer, "DrawNormalPrefix"), nameof(Pre_DrDrawNormal), nameof(Post_DrDrawNormal), monitor, "DR.DrawNormalPrefix");
            TryPatch(h, AccessTools.Method(drLayer, "DrawNormalPostfix"), nameof(Pre_DrDrawNormal), nameof(Post_DrDrawNormal), monitor, "DR.DrawNormalPostfix");
        }

        Type? drLoc = FindLoadedType("DynamicReflections.Framework.Patches.Locations.GameLocationPatch");
        if (drLoc != null)
            TryPatch(h, AccessTools.Method(drLoc, "DrawWaterPrefix"), nameof(Pre_DrDrawWater), nameof(Post_DrDrawWater), monitor, "DR.DrawWaterPrefix");

        Type? uiisHide = FindLoadedType(".HideTreesPatch");
        if (uiisHide != null)
        {
            TryPatch(h, AccessTools.Method(uiisHide, "Tree_Draw_Prefix"), nameof(Pre_UiisTree), nameof(Post_UiisTree), monitor, "UIIS.Tree_Draw_Prefix");
            TryPatch(h, AccessTools.Method(uiisHide, "Tree_Draw_Postfix"), nameof(Pre_UiisTree), nameof(Post_UiisTree), monitor, "UIIS.Tree_Draw_Postfix");
            TryPatch(h, AccessTools.Method(uiisHide, "Tree_Draw_Finalizer"), nameof(Pre_UiisTree), nameof(Post_UiisTree), monitor, "UIIS.Tree_Draw_Finalizer");
        }

        Type? mistyLoc = FindLoadedType("MistyCore.Patches.GameLocationPatches") ?? FindLoadedType(".GameLocationPatches");
        if (mistyLoc != null && mistyLoc.Assembly.GetName().Name == "MistyCore")
        {
            TryPatch(h, AccessTools.Method(mistyLoc, "Pre_drawWaterTile"), nameof(Pre_MistyWater), nameof(Post_MistyWater), monitor, "MistyCore.Pre_drawWaterTile");
            TryPatch(h, AccessTools.Method(mistyLoc, "Post_drawWaterTile"), nameof(Pre_MistyWater), nameof(Post_MistyWater), monitor, "MistyCore.Post_drawWaterTile");
        }

        Type? qhNpc = FindLoadedType("QuestHelper.ModEntry+NPC_draw_Patch");
        if (qhNpc != null)
            TryPatch(h, AccessTools.Method(qhNpc, "Postfix"), nameof(Pre_QuestNpc), nameof(Post_QuestNpc), monitor, "QuestHelper.NPC_draw");
    }

    private static void FinishAndReport()
    {
        IsActive = false;
        _pinchSimActive = false;
        long totalWallTicks = Stopwatch.GetTimestamp() - _startWallTicks;
        double wallSec = Math.Max(0.001, totalWallTicks / (double)Stopwatch.Frequency);
        int gc0 = GC.CollectionCount(0) - _gc0Start;
        int gc1 = GC.CollectionCount(1) - _gc1Start;
        int gc2 = GC.CollectionCount(2) - _gc2Start;
        double gcPauseMs = (GC.GetTotalPauseDuration() - _gcPauseStart).TotalMilliseconds;
        long totalAlloc = GC.GetAllocatedBytesForCurrentThread() - _allocStart;

        try { _harmony?.UnpatchAll(HarmonyId); } catch { }

        int nF = Math.Max(1, _frameCount);
        int nU = Math.Max(1, _updateCount);
        int nD = Math.Max(1, _drawCount);

        double fps = _drawCount / wallSec;
        var (fAvg, fP50, fP95, fP99, fMax) = Stats(_frameMs, _frameCount);
        var (uAvg, uP50, uP95, uP99, uMax) = Stats(_updateMs, _updateCount);
        var (dAvg, dP50, dP95, dP99, dMax) = Stats(_drawMs, _drawCount);
        var (sAvg, sP50, sP95, sP99, sMax) = Stats(_swapMs, _drawCount);

        long frameAllocSum = 0, frameAllocMax = 0;
        int framesOver50Ms = 0, framesOver100Ms = 0, framesOver1s = 0;
        for (int i = 0; i < _frameCount; i++)
        {
            frameAllocSum += _frameAllocBytes[i];
            if (_frameAllocBytes[i] > frameAllocMax) frameAllocMax = _frameAllocBytes[i];
            double frameMs = _frameMs[i];
            if (frameMs > 50) framesOver50Ms++;
            if (frameMs > 100) framesOver100Ms++;
            if (frameMs > 1000) framesOver1s++;
        }

        // Snapshot world/render info
        string locName = Game1.currentLocation?.NameOrUniqueName ?? "(none)";
        int totalLocs = Game1.locations?.Count ?? 0;
        int emptyLocs = 0;
        if (Game1.locations != null)
        {
            foreach (var l in Game1.locations)
            {
                if (l != Game1.currentLocation && l.characters.Count == 0 && l.temporarySprites.Count == 0 && l.buildings.Count == 0 && l.animals.Length == 0)
                    emptyLocs++;
            }
        }
        int curObjs = Game1.currentLocation?.objects.Length ?? 0;
        int curTf = Game1.currentLocation?.terrainFeatures.Length ?? 0;
        int curNpcs = Game1.currentLocation?.characters.Count ?? 0;

        var screen = Game1.game1?.screen;
        var uiScreen = Game1.game1?.uiScreen;
        var lightmap = Game1.lightmap;

        var sb = new StringBuilder();
        sb.AppendLine($"================ PERF PROFILE: {_label} ================");
        sb.AppendLine($"Duration: {wallSec:F2}s | Frames: {_drawCount} (Updates: {_updateCount}) | Avg FPS: {fps:F1}");
        sb.AppendLine($"Location: {locName} (objs={curObjs}, tf={curTf}, npcs={curNpcs}) | World Locations: {totalLocs} (empty={emptyLocs})");
        sb.AppendLine($"Display: zoom={Game1.options?.zoomLevel:F3}, uiScale={Game1.options?.uiScale:F3} | screen={screen?.Width}x{screen?.Height}, uiScreen={uiScreen?.Width}x{uiScreen?.Height}, lightmap={lightmap?.Width}x{lightmap?.Height}");
        sb.AppendLine($"Frame Total (ms): avg={fAvg:F2} | p50={fP50:F2} | p95={fP95:F2} | p99={fP99:F2} | max={fMax:F2}");
        sb.AppendLine($"Frame gaps: >50ms={framesOver50Ms} | >100ms={framesOver100Ms} | >1s={framesOver1s}");
        sb.AppendLine($"Game1.Update(ms): avg={uAvg:F2} | p50={uP50:F2} | p95={uP95:F2} | p99={uP99:F2} | max={uMax:F2}");
        sb.AppendLine($"Game1.Draw  (ms): avg={dAvg:F2} | p50={dP50:F2} | p95={dP95:F2} | p99={dP99:F2} | max={dMax:F2}");
        sb.AppendLine($"SwapBuffers (ms): avg={sAvg:F2} | p50={sP50:F2} | p95={sP95:F2} | p99={sP99:F2} | max={sMax:F2}");
        sb.AppendLine($"GC & Alloc: Gen0={gc0}, Gen1={gc1}, Gen2={gc2} | Paused={gcPauseMs:F1}ms total | Heap={GC.GetTotalMemory(false) / (1024.0 * 1024.0):F1}MB | Alloc/frame avg={frameAllocSum / (1024.0 * nF):F1}KB (max={frameAllocMax / 1024.0:F1}KB) | Rate={totalAlloc / (1024.0 * 1024.0 * wallSec):F2} MB/s");
        sb.AppendLine($"GPU Metrics/frame: DrawCalls={_sumDrawCalls / (double)nD:F1} (max={_maxDrawCalls}) | Sprites={_sumSprites / (double)nD:F0} (max={_maxSprites}) | Prims={_sumPrimitives / (double)nD:F0} | RT Switches={_sumTargets / (double)nD:F1} (max={_maxTargets}) | Textures={_sumTextures / (double)nD:F1}");
        if (_refreshWindowCalls > 0)
            sb.AppendLine($"refreshWindowSettings: calls={_refreshWindowCalls}, total={TicksToMs(_refreshWindowTicks):F1}ms (avg={TicksToMs(_refreshWindowTicks) / _refreshWindowCalls:F2}ms/call)");

        sb.AppendLine("--- Update Breakdown (avg ms/update) ---");
        sb.AppendLine($"  SMAPI Watchers.Update:    {TicksToMs(_watchersUpdateTicks) / nU,6:F3}ms  alloc={_watchersUpdateAlloc / (1024.0 * nU),6:F2}KB");
        sb.AppendLine($"  SMAPI WatcherSnapshot:    {TicksToMs(_watchersSnapTicks) / nU,6:F3}ms  alloc={_watchersSnapAlloc / (1024.0 * nU),6:F2}KB");
        sb.AppendLine($"  SMAPI Watchers.Reset:     {TicksToMs(_watchersResetTicks) / nU,6:F3}ms  alloc={_watchersResetAlloc / (1024.0 * nU),6:F2}KB");
        sb.AppendLine($"  Game1.UpdateLocations:    {TicksToMs(_updateLocationsTicks) / nU,6:F3}ms  alloc={_updateLocationsAlloc / (1024.0 * nU),6:F2}KB  (calls={_updateLocationsCalls})");

        sb.AppendLine("--- Draw Breakdown (avg ms/draw) ---");
        sb.AppendLine($"  Game1.DrawLighting:       {TicksToMs(_drawLightingTicks) / nD,6:F3}ms  (calls/f={_drawLightingCalls / (double)nD:F1})");
        sb.AppendLine($"  GameLocation.drawWater:   {TicksToMs(_drawWaterTicks) / nD,6:F3}ms  (calls/f={_drawWaterCalls / (double)nD:F1})");
        sb.AppendLine($"  GameLocation.drawFloor:   {TicksToMs(_drawFloorTicks) / nD,6:F3}ms  (calls/f={_drawFloorCalls / (double)nD:F1})");
        sb.AppendLine($"  GameLocation.draw:        {TicksToMs(_drawLocTicks) / nD,6:F3}ms  (calls/f={_drawLocCalls / (double)nD:F1})");
        sb.AppendLine($"  GameLocation.drawAboveFr: {TicksToMs(_drawAboveFrontTicks) / nD,6:F3}ms  (calls/f={_drawAboveFrontCalls / (double)nD:F1})");
        sb.AppendLine($"  xTile.Layer.DrawNormal:   {TicksToMs(_layerDrawNormalTicks) / nD,6:F3}ms  (calls/f={_layerDrawNormalCalls / (double)nD:F1})");
        sb.AppendLine($"  XnaDisplayDevice.DrawTile:{TicksToMs(_drawTileTicks) / nD,6:F3}ms  (calls/f={_drawTileCalls / (double)nD:F0})");
        sb.AppendLine($"  SpriteBatcher.DrawBatch:  {TicksToMs(_drawBatchTicks) / nD,6:F3}ms  (calls/f={_drawBatchCalls / (double)nD:F1}, maxBatch={_drawBatchMaxItems})");
        sb.AppendLine($"  SpriteBatcher.FlushVA:    {TicksToMs(_flushVertexTicks) / nD,6:F3}ms  (calls/f={_flushVertexCalls / (double)nD:F1})");
        sb.AppendLine($"  Game1.renderScreenBuffer: {TicksToMs(_renderScreenBufTicks) / nD,6:F3}ms  (calls/f={_renderScreenBufCalls / (double)nD:F1})");

        sb.AppendLine("--- Targeted Hot Mod Harmony Probes (avg ms/frame) ---");
        sb.AppendLine($"  CPA.SpriteBatch.AfterDraw:{TicksToMs(_cpaAfterDrawTicks) / nD,6:F3}ms  calls/f={_cpaAfterDrawCalls / (double)nD,7:F0}  alloc/f={_cpaAfterDrawAlloc / (1024.0 * nD),7:F1}KB");
        sb.AppendLine($"  DR.LoadRenderers:         {TicksToMs(_drLoadRenderersTicks),6:F1}ms total  (calls={_drLoadRenderersCalls})");
        sb.AppendLine($"  DR.DrawTilePrefix:        {TicksToMs(_drDrawTileTicks) / nD,6:F3}ms  calls/f={_drDrawTileCalls / (double)nD,7:F0}");
        sb.AppendLine($"  DR.DrawNormalPre+Post:    {TicksToMs(_drDrawNormalTicks) / nD,6:F3}ms  calls/f={_drDrawNormalCalls / (double)nD,7:F1}");
        sb.AppendLine($"  DR.DrawWaterPrefix:       {TicksToMs(_drDrawWaterTicks) / nD,6:F3}ms  calls/f={_drDrawWaterCalls / (double)nD,7:F1}");
        sb.AppendLine($"  UIIS2.HideTreesPatch:     {TicksToMs(_uiisHideTreeTicks) / nD,6:F3}ms  calls/f={_uiisHideTreeCalls / (double)nD,7:F0}");
        sb.AppendLine($"  MistyCore.drawWaterTile:  {TicksToMs(_mistyWaterTileTicks) / nD,6:F3}ms  calls/f={_mistyWaterTileCalls / (double)nD,7:F0}");
        sb.AppendLine($"  QuestHelper.NPC_draw:     {TicksToMs(_questHelperNpcTicks) / nD,6:F3}ms  calls/f={_questHelperNpcCalls / (double)nD,7:F1}");

        sb.AppendLine("--- Top 20 Slowest Mod Event Handlers (sorted by total ms) ---");
        foreach (var kv in _eventStats.OrderByDescending(p => p.Value.Ticks).Take(20))
        {
            var st = kv.Value;
            double avgUsPerFrame = TicksToUs(st.Ticks) / nF;
            double maxMs = TicksToMs(st.MaxTicks);
            double allocKbPerFrame = st.AllocBytes / (1024.0 * nF);
            sb.AppendLine($"  {TicksToMs(st.Ticks),7:F2}ms tot | {avgUsPerFrame,7:F1}us/f | max={maxMs,6:F2}ms | alloc={allocKbPerFrame,6:F2}KB/f | n={st.Calls,4} | {kv.Key}");
        }
        sb.AppendLine($"================ END PERF PROFILE: {_label} ================");

        string report = sb.ToString();
        _monitor?.Log(report, LogLevel.Info);

        try
        {
            string outPath = Path.Combine(EarlyConstants.ExternalFilesDir, "perf-profile.txt");
            File.AppendAllText(outPath, report + Environment.NewLine);
        }
        catch { }
    }

    private static (double avg, double p50, double p95, double p99, double max) Stats(double[] buf, int count)
    {
        if (count <= 0) return (0, 0, 0, 0, 0);
        double[] copy = new double[count];
        Array.Copy(buf, copy, count);
        Array.Sort(copy);
        double sum = 0;
        for (int i = 0; i < count; i++) sum += copy[i];
        return (
            sum / count,
            copy[(int)(count * 0.50)],
            copy[Math.Min(count - 1, (int)(count * 0.95))],
            copy[Math.Min(count - 1, (int)(count * 0.99))],
            copy[count - 1]
        );
    }

    // ---- Harmony Probe Callbacks ----
    private static void Pre_Game1_Update()
    {
        if (!IsActive) return;
        long now = Stopwatch.GetTimestamp();
        if (now >= _endWallTicks || _frameCount >= MaxSamples - 2)
        {
            FinishAndReport();
            return;
        }
        if (_pinchSimActive && now < _pinchSimEndTicks && Game1.options != null)
        {
            _pinchSimZoom += _pinchSimDir * 0.03f;
            float minZ = Math.Max(PinchZoom.Instance.MinZoom + 0.01f, 0.67f);
            if (_pinchSimZoom >= 1.85f) { _pinchSimZoom = 1.85f; _pinchSimDir = -1f; }
            else if (_pinchSimZoom <= minZ) { _pinchSimZoom = minZ; _pinchSimDir = 1f; }
            PinchZoom.Instance.SetZoomLevel(_pinchSimZoom);
            Game1.options.desiredBaseZoomLevel = _pinchSimZoom;
            Game1.game1?.refreshWindowSettings();
        }
        _curUpdateT0 = now;
        _curUpdateA0 = GC.GetAllocatedBytesForCurrentThread();
    }

    private static void Post_Game1_Update()
    {
        if (!IsActive || _curUpdateT0 == 0) return;
        double ms = TicksToMs(Stopwatch.GetTimestamp() - _curUpdateT0);
        if (_updateCount < MaxSamples)
            _updateMs[_updateCount++] = ms;
        _curUpdateT0 = 0;
    }

    private static void Pre_Game1_Draw()
    {
        if (!IsActive) return;
        long now = Stopwatch.GetTimestamp();
        if (_frameCount < MaxSamples)
            _frameMs[_frameCount] = TicksToMs(now - _lastFrameTicks);
        _lastFrameTicks = now;
        _curDrawT0 = now;
        _curDrawA0 = GC.GetAllocatedBytesForCurrentThread();
        _curFrameSwapMs = 0;
        if (Game1.graphics?.GraphicsDevice != null)
            _drawMetricsBefore = Game1.graphics.GraphicsDevice.Metrics;
    }

    private static void Post_Game1_Draw()
    {
        if (!IsActive || _curDrawT0 == 0) return;
        long now = Stopwatch.GetTimestamp();
        double ms = TicksToMs(now - _curDrawT0);
        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - _curDrawA0;
        if (_curUpdateA0 > 0) allocDelta = GC.GetAllocatedBytesForCurrentThread() - _curUpdateA0;

        if (_drawCount < MaxSamples)
        {
            _drawMs[_drawCount] = ms;
            _swapMs[_drawCount] = _curFrameSwapMs;
            _drawCount++;
        }
        if (_frameCount < MaxSamples)
        {
            _frameAllocBytes[_frameCount] = Math.Max(0, allocDelta);
            _frameCount++;
        }

        if (Game1.graphics?.GraphicsDevice != null)
        {
            var m = Game1.graphics.GraphicsDevice.Metrics;
            long dc = Math.Max(0, m.DrawCount - _drawMetricsBefore.DrawCount);
            long sp = Math.Max(0, m.SpriteCount - _drawMetricsBefore.SpriteCount);
            long pr = Math.Max(0, m.PrimitiveCount - _drawMetricsBefore.PrimitiveCount);
            long tg = Math.Max(0, m.TargetCount - _drawMetricsBefore.TargetCount);
            long tx = Math.Max(0, m.TextureCount - _drawMetricsBefore.TextureCount);
            _sumDrawCalls += dc; if (dc > _maxDrawCalls) _maxDrawCalls = dc;
            _sumSprites += sp; if (sp > _maxSprites) _maxSprites = sp;
            _sumPrimitives += pr;
            _sumTargets += tg; if (tg > _maxTargets) _maxTargets = tg;
            _sumTextures += tx;
        }
        _curDrawT0 = 0;
    }

    private static void Pre_UpdateLocations() { if (IsActive) { _tUpdateLoc = Stopwatch.GetTimestamp(); _aUpdateLoc = GC.GetAllocatedBytesForCurrentThread(); } }
    private static void Post_UpdateLocations() { if (IsActive && _tUpdateLoc != 0) { _updateLocationsTicks += Stopwatch.GetTimestamp() - _tUpdateLoc; _updateLocationsAlloc += Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - _aUpdateLoc); _updateLocationsCalls++; _tUpdateLoc = 0; } }

    private static void Pre_DrawLighting() { if (IsActive) _tLighting = Stopwatch.GetTimestamp(); }
    private static void Post_DrawLighting() { if (IsActive && _tLighting != 0) { _drawLightingTicks += Stopwatch.GetTimestamp() - _tLighting; _drawLightingCalls++; _tLighting = 0; } }

    private static void Pre_DrawWater() { if (IsActive) _tWater = Stopwatch.GetTimestamp(); }
    private static void Post_DrawWater() { if (IsActive && _tWater != 0) { _drawWaterTicks += Stopwatch.GetTimestamp() - _tWater; _drawWaterCalls++; _tWater = 0; } }

    private static void Pre_DrawFloor() { if (IsActive) _tFloor = Stopwatch.GetTimestamp(); }
    private static void Post_DrawFloor() { if (IsActive && _tFloor != 0) { _drawFloorTicks += Stopwatch.GetTimestamp() - _tFloor; _drawFloorCalls++; _tFloor = 0; } }

    private static void Pre_DrawLocation() { if (IsActive) _tLocDraw = Stopwatch.GetTimestamp(); }
    private static void Post_DrawLocation() { if (IsActive && _tLocDraw != 0) { _drawLocTicks += Stopwatch.GetTimestamp() - _tLocDraw; _drawLocCalls++; _tLocDraw = 0; } }

    private static void Pre_DrawAboveFront() { if (IsActive) _tAboveFront = Stopwatch.GetTimestamp(); }
    private static void Post_DrawAboveFront() { if (IsActive && _tAboveFront != 0) { _drawAboveFrontTicks += Stopwatch.GetTimestamp() - _tAboveFront; _drawAboveFrontCalls++; _tAboveFront = 0; } }

    private static void Pre_RenderScreenBuffer() { if (IsActive) _tRenderBuf = Stopwatch.GetTimestamp(); }
    private static void Post_RenderScreenBuffer() { if (IsActive && _tRenderBuf != 0) { _renderScreenBufTicks += Stopwatch.GetTimestamp() - _tRenderBuf; _renderScreenBufCalls++; _tRenderBuf = 0; } }

    private static void Pre_RefreshWindowSettings() { if (IsActive) _tRefreshWin = Stopwatch.GetTimestamp(); }
    private static void Post_RefreshWindowSettings() { if (IsActive && _tRefreshWin != 0) { _refreshWindowTicks += Stopwatch.GetTimestamp() - _tRefreshWin; _refreshWindowCalls++; _tRefreshWin = 0; } }

    private static void Pre_LayerDrawNormal() { if (IsActive) _tLayerDraw = Stopwatch.GetTimestamp(); }
    private static void Post_LayerDrawNormal() { if (IsActive && _tLayerDraw != 0) { _layerDrawNormalTicks += Stopwatch.GetTimestamp() - _tLayerDraw; _layerDrawNormalCalls++; _tLayerDraw = 0; } }

    private static void Pre_DrawTile() { if (IsActive) _tDrawTile = Stopwatch.GetTimestamp(); }
    private static void Post_DrawTile() { if (IsActive && _tDrawTile != 0) { _drawTileTicks += Stopwatch.GetTimestamp() - _tDrawTile; _drawTileCalls++; _tDrawTile = 0; } }

    private static void Pre_DrawBatch(object __instance)
    {
        if (!IsActive) return;
        _tDrawBatch = Stopwatch.GetTimestamp();
        if (_batchItemCountField != null)
        {
            int c = (int)_batchItemCountField.GetValue(__instance)!;
            if (c > _drawBatchMaxItems) _drawBatchMaxItems = c;
        }
    }
    private static void Post_DrawBatch() { if (IsActive && _tDrawBatch != 0) { _drawBatchTicks += Stopwatch.GetTimestamp() - _tDrawBatch; _drawBatchCalls++; _tDrawBatch = 0; } }

    private static void Pre_FlushVertexArray() { if (IsActive) _tFlushVert = Stopwatch.GetTimestamp(); }
    private static void Post_FlushVertexArray() { if (IsActive && _tFlushVert != 0) { _flushVertexTicks += Stopwatch.GetTimestamp() - _tFlushVert; _flushVertexCalls++; _tFlushVert = 0; } }

    private static void Pre_SwapBuffers() { if (IsActive) _tSwap = Stopwatch.GetTimestamp(); }
    private static void Post_SwapBuffers()
    {
        if (IsActive && _tSwap != 0)
        {
            long dt = Stopwatch.GetTimestamp() - _tSwap;
            _swapBuffersTicks += dt;
            _swapBuffersCalls++;
            _curFrameSwapMs += TicksToMs(dt);
            _tSwap = 0;
        }
    }

    private static void Pre_CpaAfterDraw() { if (IsActive) { _tCpa = Stopwatch.GetTimestamp(); _aCpa = GC.GetAllocatedBytesForCurrentThread(); } }
    private static void Post_CpaAfterDraw() { if (IsActive && _tCpa != 0) { _cpaAfterDrawTicks += Stopwatch.GetTimestamp() - _tCpa; _cpaAfterDrawAlloc += Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - _aCpa); _cpaAfterDrawCalls++; _tCpa = 0; } }

    private static void Pre_DrLoadRenderers() { if (IsActive) _tDrLoad = Stopwatch.GetTimestamp(); }
    private static void Post_DrLoadRenderers() { if (IsActive && _tDrLoad != 0) { _drLoadRenderersTicks += Stopwatch.GetTimestamp() - _tDrLoad; _drLoadRenderersCalls++; _tDrLoad = 0; } }

    private static void Pre_DrDrawTile() { if (IsActive) _tDrTile = Stopwatch.GetTimestamp(); }
    private static void Post_DrDrawTile() { if (IsActive && _tDrTile != 0) { _drDrawTileTicks += Stopwatch.GetTimestamp() - _tDrTile; _drDrawTileCalls++; _tDrTile = 0; } }

    private static void Pre_DrDrawNormal() { if (IsActive) _tDrLayer = Stopwatch.GetTimestamp(); }
    private static void Post_DrDrawNormal() { if (IsActive && _tDrLayer != 0) { _drDrawNormalTicks += Stopwatch.GetTimestamp() - _tDrLayer; _drDrawNormalCalls++; _tDrLayer = 0; } }

    private static void Pre_DrDrawWater() { if (IsActive) _tDrWater = Stopwatch.GetTimestamp(); }
    private static void Post_DrDrawWater() { if (IsActive && _tDrWater != 0) { _drDrawWaterTicks += Stopwatch.GetTimestamp() - _tDrWater; _drDrawWaterCalls++; _tDrWater = 0; } }

    private static void Pre_UiisTree() { if (IsActive) _tUiisTree = Stopwatch.GetTimestamp(); }
    private static void Post_UiisTree() { if (IsActive && _tUiisTree != 0) { _uiisHideTreeTicks += Stopwatch.GetTimestamp() - _tUiisTree; _uiisHideTreeCalls++; _tUiisTree = 0; } }

    private static void Pre_MistyWater() { if (IsActive) _tMistyWater = Stopwatch.GetTimestamp(); }
    private static void Post_MistyWater() { if (IsActive && _tMistyWater != 0) { _mistyWaterTileTicks += Stopwatch.GetTimestamp() - _tMistyWater; _mistyWaterTileCalls++; _tMistyWater = 0; } }

    private static void Pre_QuestNpc() { if (IsActive) _tQuestNpc = Stopwatch.GetTimestamp(); }
    private static void Post_QuestNpc() { if (IsActive && _tQuestNpc != 0) { _questHelperNpcTicks += Stopwatch.GetTimestamp() - _tQuestNpc; _questHelperNpcCalls++; _tQuestNpc = 0; } }
}
#endif
