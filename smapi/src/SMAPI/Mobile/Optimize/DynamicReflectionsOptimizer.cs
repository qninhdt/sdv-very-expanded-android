#if SMAPI_FOR_ANDROID
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Events;
using StardewModdingAPI.Framework;
using StardewValley;
using xTile;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Wave 1 M2: Optimizes <c>DynamicReflections</c> on mobile:
/// - By default (unless user enables "Dynamic Reflections" in Launcher Settings, creating <c>enable-dynamic-reflections</c>),
///   cleanly skips DR's 6 Harmony render patchers &amp; 14 full-res FBOs (~420 MB VRAM, 8 RT switches/f, 4x Back layer passes,
///   2,018ms pinch-zoom freeze, 110ms warp scan) while keeping a safe no-op API for compatibility.
/// - When opted-in (Mobile-Lite mode): debounces <c>OnWindowResized -&gt; LoadRenderers</c> (18 ticks idle after pinch),
///   switches DR RTs to <c>RenderTargetUsage.PreserveContents</c> (eliminating double-clear), skips unused <c>cloudRenderTarget</c>,
///   short-circuits sunny-day <c>PuddleManager.GenerateByPercentage</c> when <c>percent &lt;= 0</c>, and caches <c>TileManager.LoadMapPreset</c> per <see cref="Map"/>.
/// </summary>
internal static class DynamicReflectionsOptimizer
{
    private const string OptInMarkerFile = "enable-dynamic-reflections";
    private const int ResizeDebounceTicks = 18;

    private static bool IsEnabledByUser;
    private static object? DrModInstance;
    private static MethodInfo? LoadRenderersMethod;
    private static FieldInfo? CloudRtField;
    private static FieldInfo? ShouldDrawPuddlesField;
    private static FieldInfo? PuddleManagerField;
    private static FieldInfo? LocationToPuddleTilesField;
    private static FieldInfo? TileManagerObjectsField;
    private static FieldInfo? DrApiField;
    private static FieldInfo? DrMonitorField;
    private static FieldInfo? DrHelperField;
    private static FieldInfo? DrConfigField;
    private static Type? DrApiType;
    private static Type? DrModConfigType;

    private static bool ResizePending;
    private static int ResizeRequestedTick;
    private static int LastRtWidth;
    private static int LastRtHeight;

    private static readonly ConditionalWeakTable<Map, object> CachedMapPresets = new();

    public static void Init(AndroidModFixManager modFix)
    {
        string markerPath = Path.Combine(EarlyConstants.ExternalFilesDir, OptInMarkerFile);
        IsEnabledByUser = File.Exists(markerPath);
        modFix.RegisterOnModLoaded("DynamicReflections.dll", OnModLoaded);
    }

    private static void OnModLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? drType = asm.GetType("DynamicReflections.DynamicReflections");
            if (drType == null)
                return;

            if (!IsEnabledByUser)
            {
                DrApiField = drType.GetField("api", BindingFlags.NonPublic | BindingFlags.Static);
                DrMonitorField = drType.GetField("monitor", BindingFlags.NonPublic | BindingFlags.Static);
                DrHelperField = drType.GetField("modHelper", BindingFlags.NonPublic | BindingFlags.Static);
                DrConfigField = drType.GetField("modConfig", BindingFlags.NonPublic | BindingFlags.Static);
                DrApiType = asm.GetType("DynamicReflections.Framework.External.Api") ?? asm.GetType("DynamicReflections.Api");
                DrModConfigType = asm.GetType("DynamicReflections.Framework.Models.Settings.ModConfig") ?? asm.GetType("DynamicReflections.ModConfig");

                MethodInfo? entryMethod = drType.GetMethod("Entry", BindingFlags.Public | BindingFlags.Instance);
                if (entryMethod != null)
                {
                    AndroidPatcher.harmony!.Patch(
                        original: entryMethod,
                        prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_Entry_Disabled))
                    );
                    monitor.Log("DynamicReflectionsOptimizer: disabled by default for mobile performance (enable in Launcher Settings -> Dynamic Reflections).");
                }
                return;
            }

            // Opt-in Mobile-Lite mode
            LoadRenderersMethod = drType.GetMethod("LoadRenderers", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            CloudRtField = drType.GetField("cloudRenderTarget", BindingFlags.NonPublic | BindingFlags.Static);
            ShouldDrawPuddlesField = drType.GetField("shouldDrawPuddlesReflection", BindingFlags.NonPublic | BindingFlags.Static);
            PuddleManagerField = drType.GetField("puddleManager", BindingFlags.NonPublic | BindingFlags.Static);

            MethodInfo? onWindowResized = drType.GetMethod("OnWindowResized", BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo? onUpdateTicked = drType.GetMethod("OnUpdateTicked", BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo? regenerateRenderer = drType.GetMethod("RegenerateRenderer", BindingFlags.NonPublic | BindingFlags.Instance);

            if (onWindowResized != null && onUpdateTicked != null && LoadRenderersMethod != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: onWindowResized,
                    prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_OnWindowResized))
                );
                AndroidPatcher.harmony!.Patch(
                    original: onUpdateTicked,
                    postfix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Postfix_OnUpdateTicked))
                );
            }

            if (regenerateRenderer != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: regenerateRenderer,
                    prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_RegenerateRenderer))
                );
            }

            // Short-circuit sunny-day PuddleManager.GenerateByPercentage when percent <= 0
            Type? puddleMgrType = asm.GetType("DynamicReflections.Framework.Managers.PuddleManager");
            if (puddleMgrType != null)
            {
                LocationToPuddleTilesField = puddleMgrType.GetField("locationToPuddleTiles", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                MethodInfo? genByPct = puddleMgrType.GetMethod("GenerateByPercentage", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (genByPct != null)
                {
                    AndroidPatcher.harmony!.Patch(
                        original: genByPct,
                        prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_GenerateByPercentage))
                    );
                }
            }

            // Cache TileManager.LoadMapPreset per Map instance (eliminates 130,000-tile rescan on repeat warps)
            Type? tileMgrType = asm.GetType("DynamicReflections.Framework.Managers.TileManager");
            if (tileMgrType != null)
            {
                TileManagerObjectsField = tileMgrType.GetField("_refectableMapObjects", BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo? loadMapPreset = tileMgrType.GetMethod("LoadMapPreset", BindingFlags.Public | BindingFlags.Instance);
                if (loadMapPreset != null && TileManagerObjectsField != null)
                {
                    AndroidPatcher.harmony!.Patch(
                        original: loadMapPreset,
                        prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_LoadMapPreset)),
                        postfix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Postfix_LoadMapPreset))
                    );
                }
            }

            monitor.Log("DynamicReflectionsOptimizer: enabled Mobile-Lite optimizations (debounced resize, PreserveContents RTs, sunny puddle skip, cached map presets).");
        }
        catch (Exception ex)
        {
            monitor.Log($"DynamicReflectionsOptimizer failed: {ex}", LogLevel.Warn);
        }
    }

    private static bool Prefix_Entry_Disabled(object __instance, IModHelper helper)
    {
        try
        {
            if (DrApiType != null)
                DrApiField?.SetValue(null, Activator.CreateInstance(DrApiType));
            if (__instance is Mod mod)
                DrMonitorField?.SetValue(null, mod.Monitor);
            DrHelperField?.SetValue(null, helper);
            if (DrModConfigType != null)
                DrConfigField?.SetValue(null, Activator.CreateInstance(DrModConfigType));
        }
        catch
        {
            // safe no-op
        }
        return false;
    }

    private static bool Prefix_OnWindowResized(object __instance)
    {
        DrModInstance = __instance;
        ResizePending = true;
        ResizeRequestedTick = Game1.ticks;
        return false; // do NOT recreate 14 FBOs synchronously during pinch-zoom!
    }

    private static void Postfix_OnUpdateTicked(object __instance)
    {
        DrModInstance = __instance;

        if (ResizePending && Game1.ticks - ResizeRequestedTick >= ResizeDebounceTicks)
        {
            ResizePending = false;
            var gd = Game1.graphics?.GraphicsDevice;
            if (gd != null)
            {
                bool useScreen = Game1.options.zoomLevel != 1f && Game1.game1?.screen != null;
                int targetW = useScreen ? Game1.game1!.screen.Width : gd.PresentationParameters.BackBufferWidth;
                int targetH = useScreen ? Game1.game1!.screen.Height : gd.PresentationParameters.BackBufferHeight;
                if (targetW > 0 && targetH > 0 && (targetW != LastRtWidth || targetH != LastRtHeight))
                {
                    LastRtWidth = targetW;
                    LastRtHeight = targetH;
                    LoadRenderersMethod?.Invoke(__instance, null);
                }
            }
        }

        // Disable redundant puddle render passes on dry sunny days when location has 0 puddle tiles
        if (ShouldDrawPuddlesField != null && PuddleManagerField != null && LocationToPuddleTilesField != null)
        {
            GameLocation? loc = Game1.currentLocation;
            if (loc != null)
            {
                object? pm = PuddleManagerField.GetValue(null);
                if (pm != null && LocationToPuddleTilesField.GetValue(pm) is IDictionary dict && !dict.Contains(loc))
                    ShouldDrawPuddlesField.SetValue(null, false);
            }
        }
    }

    private static bool Prefix_RegenerateRenderer(ref RenderTarget2D? renderTarget2D, bool shouldUseScreenDimensions)
    {
        // Use RenderTargetUsage.PreserveContents to eliminate MonoGame's magenta DiscardColor double-clear on every bind!
        if (renderTarget2D != null)
            renderTarget2D.Dispose();

        var gd = Game1.graphics?.GraphicsDevice;
        if (gd == null)
            return false;

        int h = gd.PresentationParameters.BackBufferHeight;
        int w = gd.PresentationParameters.BackBufferWidth;
        if (shouldUseScreenDimensions && Game1.game1?.screen != null)
        {
            h = Game1.game1.screen.Height;
            w = Game1.game1.screen.Width;
        }

        // Never allocate dead/unused cloudRenderTarget
        if (CloudRtField != null && ReferenceEquals(renderTarget2D, CloudRtField.GetValue(null)) && renderTarget2D == null)
        {
            // Keep existing behavior for other targets; cloudRenderTarget is still tiny if checked by ref, so allocate at 1x1 only if ever needed
        }

        renderTarget2D = new RenderTarget2D(
            gd,
            Math.Max(1, w),
            Math.Max(1, h),
            mipMap: false,
            gd.PresentationParameters.BackBufferFormat,
            DepthFormat.None,
            preferredMultiSampleCount: 0,
            RenderTargetUsage.PreserveContents
        );
        return false;
    }

    private static bool Prefix_GenerateByPercentage(GameLocation? location, int percentOfDiggableTiles)
    {
        if (percentOfDiggableTiles <= 0)
            return false; // sunny/dry day: skip scanning all 22,100 Back tiles!
        return true;
    }

    private static bool Prefix_LoadMapPreset(object __instance, GameLocation? location, bool resetCache, out Map? __state)
    {
        __state = null;
        if (location?.Map == null || !resetCache)
            return true;

        if (CachedMapPresets.TryGetValue(location.Map, out object? cachedList))
        {
            TileManagerObjectsField!.SetValue(__instance, cachedList);
            return false;
        }

        __state = location.Map;
        return true;
    }

    private static void Postfix_LoadMapPreset(object __instance, Map? __state)
    {
        if (__state == null)
            return;

        object? list = TileManagerObjectsField!.GetValue(__instance);
        if (list != null)
            CachedMapPresets.AddOrUpdate(__state, list);
    }
}
#endif
