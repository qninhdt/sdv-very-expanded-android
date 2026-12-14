#if SMAPI_FOR_ANDROID
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework;
using StardewValley;
using xTile;
using xTile.Dimensions;
using xTile.Display;
using xTile.Layers;
using xTile.ObjectModel;
using xTile.Tiles;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Full Mobile-Lite Optimizer for <c>DynamicReflections</c> (Enabled by default; opt-out via Launcher Settings -> Dynamic Reflections -> Off):
/// 1. Lazy RT Allocation: Replaces eager 14-RT allocation (~420 MB VRAM incl. unused cloudRenderTarget) with on-demand
///    allocation of ONLY active RTs (1 RT near water = ~15-30 MB, 0 RTs indoors/away from water), using <c>RenderTargetUsage.PreserveContents</c>.
/// 2. Debounced Pinch-Zoom Resize: Never reallocates FBOs during active pinch-zoom; disposes &amp; marks dirty after 18 idle ticks.
/// 3. Viewport-Aware Early Exit: Skips Mirrors (0 mirrors on 99% of maps), Puddles (0 puddles on sunny days — kills 2 full Back passes + 4 RT switches!),
///    and Water/Sky reflections whenever 0 water tiles are inside the current camera viewport!
/// 4. O(1) Per-TileSheet <c>bool[]</c> Water Mask: Replaces DR's 4-dictionary <c>TileIndexProperties.TryGetValue("Water")</c> lookup per tile.
/// 5. Fast Warp: Short-circuits sunny-day <c>PuddleManager.GenerateByPercentage</c> when <c>percent &lt;= 0</c> and caches <c>TileManager.LoadMapPreset</c> per <see cref="Map"/>.
/// </summary>
internal static class DynamicReflectionsOptimizer
{
    private const string OptOutMarkerFile = "disable-dynamic-reflections";
    private const int ResizeDebounceTicks = 18;

    private static bool IsDisabledByUser;

    // DR static fields
    private static FieldInfo? DrApiField;
    private static FieldInfo? DrMonitorField;
    private static FieldInfo? DrHelperField;
    private static FieldInfo? DrConfigField;
    private static Type? DrApiType;
    private static Type? DrModConfigType;

    private static FieldInfo? IsDrawingPuddlesField;
    private static FieldInfo? IsDrawingWaterField;
    private static FieldInfo? IsDrawingMirrorField;
    private static FieldInfo? IsFilteringWaterField;
    private static FieldInfo? IsFilteringSkyField;
    private static FieldInfo? IsFilteringStarField;
    private static FieldInfo? IsFilteringPuddlesField;
    private static FieldInfo? IsFilteringMirrorField;
    private static Func<bool>? GetIsDrawingWater;
    private static Func<bool>? GetIsFilteringWater;
    private static Func<bool>? GetIsFilteringPuddles;
    private static Func<bool>? GetIsFilteringSky;
    private static Func<bool>? GetIsFilteringStar;
    private static Action<bool>? SetIsDrawingPuddles;
    private static Action<bool>? SetIsDrawingWater;
    private static Action<bool>? SetIsDrawingMirror;
    private static bool GmcmRegisteredOnce;
    private static FieldInfo? ShouldSkipWaterOverlayField;
    private static FieldInfo? ShouldDrawMirrorField;
    private static FieldInfo? ShouldDrawNightSkyField;
    private static FieldInfo? ShouldDrawPuddlesField;
    private static FieldInfo? WaterAlphaField;
    private static FieldInfo? MirrorsDictField;
    private static FieldInfo? PuddleManagerField;
    private static FieldInfo? CurrentWaterSettingsField;
    private static FieldInfo? CurrentPuddleSettingsField;
    private static PropertyInfo? ModConfigWaterEnabledProp;
    private static PropertyInfo? ModConfigSkyEnabledProp;
    private static PropertyInfo? WaterSettingsWavyProp;
    private static PropertyInfo? WaterSettingsEnabledProp;
    private static PropertyInfo? PuddleSettingsShouldGenProp;

    // RT fields on DynamicReflections
    private static FieldInfo? NightSkyRtField;
    private static FieldInfo? CloudRtField;
    private static FieldInfo? PlayerWaterRtField;
    private static FieldInfo? PlayerPuddleRtField;
    private static FieldInfo? PuddlesRtField;
    private static FieldInfo? MirrorsLayerRtField;
    private static FieldInfo? MirrorsFurnitureRtField;
    private static FieldInfo? InBetweenRtField;
    private static FieldInfo? MaskedMirrorRtsField;
    private static FieldInfo? ComposedMirrorRtsField;
    private static FieldInfo? RasterizerField;

    // Toolkit & Patch methods (cached delegates — zero reflection/object[] alloc per frame!)
    private static Action<SpriteBatch, bool>? CacheSpriteBatchDel;
    private static Func<SpriteBatch, bool>? ResumeSpriteBatchDel;
    private static Action? RenderMirrorsLayerDel;
    private static Action? RenderMirrorPlayerDel;
    private static Action? RenderWaterPlayerDel;
    private static Action? RenderWaterNightSkyDel;
    private static Action? RenderPuddlesDel;
    private static Action? RenderPuddlePlayerDel;
    private static Action? HandleBgDrawDel;
    private static Action? DrawNightSkyDel;
    private static Action<bool>? DrawRenderedCharsDel;
    private static Action<Texture2D>? DrawMirrorReflectionDel;
    private static Action<Layer, IDisplayDevice, xTile.Dimensions.Rectangle, Location, int, float>? DrawNormalReversePatchDel;
    private static FieldInfo? LayerPatchWaterColorField;
    private static FieldInfo? LocationToPuddleTilesField;
    private static FieldInfo? PuddleTileIndexField;
    private static FieldInfo? TileManagerObjectsField;
    private static MethodInfo? ActualDrawTilePrefixMethod;

    // Cached state
    private static bool ResizePending;
    private static int ResizeRequestedTick;
    private static int ActiveRtWidth;
    private static int ActiveRtHeight;

    // Viewport visible-water cache (recomputed only when camera tile bounds or location change)
    private static GameLocation? LastWaterCheckLoc;
    private static int LastMinTx = int.MinValue, LastMinTy, LastMaxTx, LastMaxTy;
    private static bool CachedHasVisibleWater;

    // Location puddle cache (invalidated when locationToPuddleTiles mutates or day starts)
    private static GameLocation? LastPuddleCheckLoc;
    private static int LastPuddleCheckTick = -1;
    private static bool CachedHasPuddles;

    // Per-Map preset cache & per-TileSheet O(1) water tile mask
    private static readonly ConditionalWeakTable<Map, object> CachedMapPresets = new();
    private static readonly ConditionalWeakTable<TileSheet, bool[]> TileSheetWaterMasks = new();

    internal static bool IsAnyFilterActive =>
        !IsDisabledByUser
        && GetIsDrawingWater != null
        && (GetIsDrawingWater()
            || GetIsFilteringWater!()
            || GetIsFilteringPuddles!()
            || GetIsFilteringSky!()
            || GetIsFilteringStar!());

    internal static bool CurrentLocationHasMirrors =>
        !IsDisabledByUser
        && Game1.currentLocation != null
        && HasMirrorsInLocation(Game1.currentLocation);

    public static void Init(AndroidModFixManager modFix)
    {
        string optOutPath = Path.Combine(EarlyConstants.ExternalFilesDir, OptOutMarkerFile);
        IsDisabledByUser = File.Exists(optOutPath);
        modFix.RegisterOnModLoaded("DynamicReflections.dll", OnModLoaded);
        if (!IsDisabledByUser)
            modFix.RegisterOnModLoadedDeferred("DynamicReflections.dll", OnModLoadedDeferred);
    }

    private static void OnModLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? drType = asm.GetType("DynamicReflections.DynamicReflections");
            if (drType == null)
                return;

            if (IsDisabledByUser)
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
                    monitor.Log("DynamicReflectionsOptimizer: disabled by user setting (Launcher Settings -> Dynamic Reflections -> Off).");
                }
                return;
            }

            // Eager boot hook: only patch LoadRenderers so DR does not allocate 14 full-res GL FBOs at boot.
            // The remaining 6 in-game Harmony patches + 13 delegates are deferred until after Title Screen appears.
            const BindingFlags SF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
            const BindingFlags IF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

            NightSkyRtField = drType.GetField("nightSkyRenderTarget", SF);
            CloudRtField = drType.GetField("cloudRenderTarget", SF);
            PlayerWaterRtField = drType.GetField("playerWaterReflectionRender", SF);
            PlayerPuddleRtField = drType.GetField("playerPuddleReflectionRender", SF);
            PuddlesRtField = drType.GetField("puddlesRenderTarget", SF);
            MirrorsLayerRtField = drType.GetField("mirrorsLayerRenderTarget", SF);
            MirrorsFurnitureRtField = drType.GetField("mirrorsFurnitureRenderTarget", SF);
            InBetweenRtField = drType.GetField("inBetweenRenderTarget", SF);
            MaskedMirrorRtsField = drType.GetField("maskedPlayerMirrorReflectionRenders", SF);
            ComposedMirrorRtsField = drType.GetField("composedPlayerMirrorReflectionRenders", SF);
            RasterizerField = drType.GetField("rasterizer", SF);

            MethodInfo? loadRenderers = drType.GetMethod("LoadRenderers", IF);
            if (loadRenderers != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: loadRenderers,
                    prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_LoadRenderers_Lazy))
                );
            }
        }
        catch (Exception ex)
        {
            monitor.Log($"DynamicReflectionsOptimizer eager init failed: {ex}", LogLevel.Warn);
        }
    }

    private static void OnModLoadedDeferred(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? drType = asm.GetType("DynamicReflections.DynamicReflections");
            if (drType == null || IsDisabledByUser)
                return;

            // Mobile-Lite mode (DEFAULT ON) — in-game hooks applied after Title Screen appears
            const BindingFlags SF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
            const BindingFlags IF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

            DrConfigField = drType.GetField("modConfig", SF);
            IsDrawingPuddlesField = drType.GetField("isDrawingPuddles", SF);
            IsDrawingWaterField = drType.GetField("isDrawingWaterReflection", SF);
            IsDrawingMirrorField = drType.GetField("isDrawingMirrorReflection", SF);
            IsFilteringWaterField = drType.GetField("isFilteringWater", SF);
            IsFilteringSkyField = drType.GetField("isFilteringSky", SF);
            IsFilteringStarField = drType.GetField("isFilteringStar", SF);
            IsFilteringPuddlesField = drType.GetField("isFilteringPuddles", SF);
            IsFilteringMirrorField = drType.GetField("isFilteringMirror", SF);
            ShouldSkipWaterOverlayField = drType.GetField("shouldSkipWaterOverlay", SF);
            ShouldDrawMirrorField = drType.GetField("shouldDrawMirrorReflection", SF);
            ShouldDrawNightSkyField = drType.GetField("shouldDrawNightSky", SF);
            ShouldDrawPuddlesField = drType.GetField("shouldDrawPuddlesReflection", SF);
            WaterAlphaField = drType.GetField("waterAlpha", SF);
            MirrorsDictField = drType.GetField("mirrors", SF);
            PuddleManagerField = drType.GetField("puddleManager", SF);
            CurrentWaterSettingsField = drType.GetField("currentWaterSettings", SF);
            CurrentPuddleSettingsField = drType.GetField("currentPuddleSettings", SF);

            ModConfigWaterEnabledProp = DrConfigField?.FieldType.GetProperty("AreWaterReflectionsEnabled", IF);
            ModConfigSkyEnabledProp = DrConfigField?.FieldType.GetProperty("AreSkyReflectionsEnabled", IF);
            WaterSettingsWavyProp = CurrentWaterSettingsField?.FieldType.GetProperty("IsReflectionWavy", IF);
            WaterSettingsEnabledProp = CurrentWaterSettingsField?.FieldType.GetProperty("AreReflectionsEnabled", IF);
            PuddleSettingsShouldGenProp = CurrentPuddleSettingsField?.FieldType.GetProperty("ShouldGeneratePuddles", IF);

            Type? layerPatchType = asm.GetType("DynamicReflections.Framework.Patches.Tiles.LayerPatch");
            Type? displayDevicePatchType = asm.GetType("DynamicReflections.Framework.Patches.SMAPI.DisplayDevicePatch");
            Type? puddleMgrType = asm.GetType("DynamicReflections.Framework.Managers.PuddleManager");
            Type? tileMgrType = asm.GetType("DynamicReflections.Framework.Managers.TileManager");
            Type? sbToolkitType = asm.GetType("DynamicReflections.Framework.Utilities.SpriteBatchToolkit");

            CacheSpriteBatchDel = CreateStaticDel<Action<SpriteBatch, bool>>(sbToolkitType?.GetMethod("CacheSpriteBatchSettings", SF));
            ResumeSpriteBatchDel = CreateStaticDel<Func<SpriteBatch, bool>>(sbToolkitType?.GetMethod("ResumeCachedSpriteBatch", SF));
            RenderMirrorsLayerDel = CreateStaticDel<Action>(sbToolkitType?.GetMethod("RenderMirrorsLayer", SF));
            RenderMirrorPlayerDel = CreateStaticDel<Action>(sbToolkitType?.GetMethod("RenderMirrorReflectionPlayerSprite", SF));
            RenderWaterPlayerDel = CreateStaticDel<Action>(sbToolkitType?.GetMethod("RenderWaterReflectionPlayerSprite", SF));
            RenderWaterNightSkyDel = CreateStaticDel<Action>(sbToolkitType?.GetMethod("RenderWaterReflectionNightSky", SF));
            RenderPuddlesDel = CreateStaticDel<Action>(sbToolkitType?.GetMethod("RenderPuddles", SF));
            RenderPuddlePlayerDel = CreateStaticDel<Action>(sbToolkitType?.GetMethod("RenderPuddleReflectionPlayerSprite", SF));
            HandleBgDrawDel = CreateStaticDel<Action>(sbToolkitType?.GetMethod("HandleBackgroundDraw", SF));
            DrawNightSkyDel = CreateStaticDel<Action>(sbToolkitType?.GetMethod("DrawNightSky", SF));
            DrawRenderedCharsDel = CreateStaticDel<Action<bool>>(sbToolkitType?.GetMethod("DrawRenderedCharacters", SF));
            DrawMirrorReflectionDel = CreateStaticDel<Action<Texture2D>>(sbToolkitType?.GetMethod("DrawMirrorReflection", SF));

            DrawNormalReversePatchDel = CreateStaticDel<Action<Layer, IDisplayDevice, xTile.Dimensions.Rectangle, Location, int, float>>(
                layerPatchType?.GetMethod("DrawNormalReversePatch", SF)
            );
            LayerPatchWaterColorField = layerPatchType?.GetField("_waterColor", SF);

            // 1. Debounced OnWindowResized (LoadRenderers was already patched eagerly at assembly load)
            SetIsDrawingPuddles = CreateStaticBoolSetter(IsDrawingPuddlesField);
            SetIsDrawingWater = CreateStaticBoolSetter(IsDrawingWaterField);
            SetIsDrawingMirror = CreateStaticBoolSetter(IsDrawingMirrorField);

            // Skip redundant 440-location GMCMHelper.Register re-registrations on every DayStarted
            Type? gmcmHelperType = asm.GetType("DynamicReflections.Framework.Utilities.GMCMHelper");
            MethodInfo? gmcmRegister = gmcmHelperType?.GetMethod("Register", IF | SF);
            if (gmcmRegister != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: gmcmRegister,
                    prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_GmcmHelper_Register))
                );
            }

            MethodInfo? onWindowResized = drType.GetMethod("OnWindowResized", IF);
            MethodInfo? onUpdateTicked = drType.GetMethod("OnUpdateTicked", IF);

            if (onWindowResized != null && onUpdateTicked != null)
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

            // 2. Viewport-aware + Lazy-RT LayerPatch.DrawNormalPrefix
            MethodInfo? drawNormalPrefix = layerPatchType?.GetMethod("DrawNormalPrefix", SF);
            if (drawNormalPrefix != null && CacheSpriteBatchDel != null && ResumeSpriteBatchDel != null
                && DrawNormalReversePatchDel != null && RenderWaterPlayerDel != null && HandleBgDrawDel != null
                && DrawRenderedCharsDel != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: drawNormalPrefix,
                    prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_LayerPatch_DrawNormalPrefix))
                );
            }
            else
            {
                monitor.Log("DynamicReflectionsOptimizer: skipped DrawNormalPrefix patch (missing expected DR methods).", LogLevel.Warn);
            }

            // 3. O(1) bool[] water tile mask replacing 4-dict lookup in DisplayDevicePatch.ActualDrawTilePrefix
            ActualDrawTilePrefixMethod = displayDevicePatchType?.GetMethod("ActualDrawTilePrefix", SF);
            if (ActualDrawTilePrefixMethod != null && IsDrawingWaterField != null && IsFilteringWaterField != null
                && IsFilteringPuddlesField != null && IsFilteringSkyField != null && IsFilteringStarField != null)
            {
                GetIsDrawingWater = BuildStaticBoolGetter(IsDrawingWaterField);
                GetIsFilteringWater = BuildStaticBoolGetter(IsFilteringWaterField);
                GetIsFilteringPuddles = BuildStaticBoolGetter(IsFilteringPuddlesField);
                GetIsFilteringSky = BuildStaticBoolGetter(IsFilteringSkyField);
                GetIsFilteringStar = BuildStaticBoolGetter(IsFilteringStarField);

                AndroidPatcher.harmony!.Patch(
                    original: ActualDrawTilePrefixMethod,
                    prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_ActualDrawTilePrefix))
                );
            }

            // 4. Sunny-day PuddleManager short-circuit
            if (puddleMgrType != null)
            {
                LocationToPuddleTilesField = puddleMgrType.GetField("locationToPuddleTiles", IF);
                Type? puddleTileType = asm.GetType("DynamicReflections.Framework.Models.PuddleTile");
                PuddleTileIndexField = puddleTileType?.GetField("PuddleIndex", IF);
                MethodInfo? genByPct = puddleMgrType.GetMethod("GenerateByPercentage", IF);
                if (genByPct != null)
                {
                    AndroidPatcher.harmony!.Patch(
                        original: genByPct,
                        prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_GenerateByPercentage))
                    );
                }
            }

            // 5. Cached TileManager.LoadMapPreset per Map
            if (tileMgrType != null)
            {
                TileManagerObjectsField = tileMgrType.GetField("_refectableMapObjects", IF);
                MethodInfo? loadMapPreset = tileMgrType.GetMethod("LoadMapPreset", IF);
                if (loadMapPreset != null && TileManagerObjectsField != null)
                {
                    AndroidPatcher.harmony!.Patch(
                        original: loadMapPreset,
                        prefix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Prefix_LoadMapPreset)),
                        postfix: new HarmonyMethod(typeof(DynamicReflectionsOptimizer), nameof(Postfix_LoadMapPreset))
                    );
                }
            }

            monitor.Log("DynamicReflectionsOptimizer: enabled Full Mobile-Lite mode (lazy PreserveContents RTs, viewport early-exit, O(1) water mask, debounced pinch-zoom, sunny puddle skip, cached map presets).");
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
        catch { }
        return false;
    }

    // =========================================================================
    // 1. Lazy RT Management & Debounced Resize
    // =========================================================================
    private static (int w, int h) GetTargetRtDimensions()
    {
        var gd = Game1.graphics?.GraphicsDevice;
        if (gd == null)
            return (1, 1);

        if (Game1.options.zoomLevel != 1f && Game1.game1?.screen != null)
            return (Math.Max(1, Game1.game1.screen.Width), Math.Max(1, Game1.game1.screen.Height));

        return (Math.Max(1, gd.PresentationParameters.BackBufferWidth), Math.Max(1, gd.PresentationParameters.BackBufferHeight));
    }

    private static RenderTarget2D EnsureRt(FieldInfo? field, int w, int h)
    {
        RenderTarget2D? existing = field?.GetValue(null) as RenderTarget2D;
        if (existing != null && !existing.IsDisposed && existing.Width == w && existing.Height == h)
            return existing;

        existing?.Dispose();
        var gd = Game1.graphics.GraphicsDevice;
        var rt = new RenderTarget2D(
            gd, w, h,
            mipMap: false,
            gd.PresentationParameters.BackBufferFormat,
            DepthFormat.None,
            preferredMultiSampleCount: 0,
            RenderTargetUsage.PreserveContents
        );
        field?.SetValue(null, rt);
        return rt;
    }

    private static void EnsureMirrorRts(int w, int h)
    {
        EnsureRt(MirrorsLayerRtField, w, h);
        EnsureRt(MirrorsFurnitureRtField, w, h);
        EnsureRt(InBetweenRtField, w, h);

        EnsureRtArray(MaskedMirrorRtsField, w, h);
        EnsureRtArray(ComposedMirrorRtsField, w, h);
    }

    private static void EnsureRtArray(FieldInfo? field, int w, int h)
    {
        RenderTarget2D[]? arr = field?.GetValue(null) as RenderTarget2D[];
        if (arr == null || arr.Length < 3)
        {
            arr = new RenderTarget2D[3];
            field?.SetValue(null, arr);
        }

        var gd = Game1.graphics.GraphicsDevice;
        for (int i = 0; i < 3; i++)
        {
            if (arr[i] != null && !arr[i].IsDisposed && arr[i].Width == w && arr[i].Height == h)
                continue;
            arr[i]?.Dispose();
            arr[i] = new RenderTarget2D(
                gd, w, h,
                mipMap: false,
                gd.PresentationParameters.BackBufferFormat,
                DepthFormat.None,
                preferredMultiSampleCount: 0,
                RenderTargetUsage.PreserveContents
            );
        }
    }

    private static void DisposeFieldRt(FieldInfo? field)
    {
        if (field?.GetValue(null) is RenderTarget2D rt)
        {
            if (!rt.IsDisposed)
                rt.Dispose();
            field.SetValue(null, null);
        }
    }

    private static void DisposeArrayRt(FieldInfo? field)
    {
        if (field?.GetValue(null) is RenderTarget2D[] arr)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] != null && !arr[i].IsDisposed)
                    arr[i].Dispose();
                arr[i] = null!;
            }
        }
    }

    /// <summary>
    /// Replaces DR's eager 14-RT allocation with pure lazy disposal + rasterizer setup.
    /// RTs are allocated on-demand only for the features actually visible in the viewport!
    /// </summary>
    private static bool Prefix_LoadRenderers_Lazy()
    {
        DisposeFieldRt(NightSkyRtField);
        DisposeFieldRt(CloudRtField);
        DisposeFieldRt(PlayerWaterRtField);
        DisposeFieldRt(PlayerPuddleRtField);
        DisposeFieldRt(PuddlesRtField);
        DisposeFieldRt(MirrorsLayerRtField);
        DisposeFieldRt(MirrorsFurnitureRtField);
        DisposeFieldRt(InBetweenRtField);
        DisposeArrayRt(MaskedMirrorRtsField);
        DisposeArrayRt(ComposedMirrorRtsField);

        if (RasterizerField != null)
        {
            if (RasterizerField.GetValue(null) is RasterizerState oldRast && !oldRast.IsDisposed)
                oldRast.Dispose();
            RasterizerField.SetValue(null, new RasterizerState { CullMode = CullMode.CullClockwiseFace });
        }

        (ActiveRtWidth, ActiveRtHeight) = GetTargetRtDimensions();
        return false;
    }

    private static bool Prefix_OnWindowResized()
    {
        ResizePending = true;
        ResizeRequestedTick = Game1.ticks;
        return false; // NEVER destroy/recreate FBOs during active pinch-zoom!
    }

    private static void Postfix_OnUpdateTicked()
    {
        if (ResizePending && Game1.ticks - ResizeRequestedTick >= ResizeDebounceTicks)
        {
            ResizePending = false;
            var (targetW, targetH) = GetTargetRtDimensions();
            if (targetW != ActiveRtWidth || targetH != ActiveRtHeight)
                Prefix_LoadRenderers_Lazy();
        }
    }

    // =========================================================================
    // 2. Viewport-Aware Early-Exit LayerPatch.DrawNormalPrefix
    // =========================================================================
    private static bool HasVisibleWaterInViewport(GameLocation loc, xTile.Dimensions.Rectangle mapViewport)
    {
        var wt = loc.waterTiles;
        if (wt?.waterTiles == null)
            return false;

        int tileSize = 64;
        int minTx = Math.Max(0, (mapViewport.X / tileSize) - 1);
        int minTy = Math.Max(0, (mapViewport.Y / tileSize) - 1);
        int maxTx = Math.Min(wt.waterTiles.GetLength(0) - 1, ((mapViewport.X + mapViewport.Width) / tileSize) + 1);
        int maxTy = Math.Min(wt.waterTiles.GetLength(1) - 1, ((mapViewport.Y + mapViewport.Height) / tileSize) + 1);

        if (ReferenceEquals(loc, LastWaterCheckLoc)
            && minTx == LastMinTx && minTy == LastMinTy && maxTx == LastMaxTx && maxTy == LastMaxTy)
        {
            return CachedHasVisibleWater;
        }

        LastWaterCheckLoc = loc;
        LastMinTx = minTx;
        LastMinTy = minTy;
        LastMaxTx = maxTx;
        LastMaxTy = maxTy;

        bool found = false;
        var grid = wt.waterTiles;
        for (int x = minTx; x <= maxTx && !found; x++)
        {
            for (int y = minTy; y <= maxTy; y++)
            {
                if (grid[x, y].isWater)
                {
                    found = true;
                    break;
                }
            }
        }

        CachedHasVisibleWater = found;
        return found;
    }

    private static bool HasPuddlesInLocation(GameLocation loc)
    {
        if (ReferenceEquals(loc, LastPuddleCheckLoc) && Game1.ticks - LastPuddleCheckTick < 60)
            return CachedHasPuddles;

        LastPuddleCheckLoc = loc;
        LastPuddleCheckTick = Game1.ticks;
        CachedHasPuddles = false;

        object? pm = PuddleManagerField?.GetValue(null);
        if (pm != null && LocationToPuddleTilesField?.GetValue(pm) is IDictionary dict && dict.Contains(loc))
        {
            if (dict[loc] is Array arr)
            {
                int w = arr.GetLength(0);
                int h = arr.GetLength(1);
                for (int x = 0; x < w; x++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        object? cell = arr.GetValue(x, y);
                        if (cell == null)
                            continue;
                        if (PuddleTileIndexField == null || (int)PuddleTileIndexField.GetValue(cell)! != -1)
                        {
                            CachedHasPuddles = true;
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }

    private static bool HasMirrorsInLocation(GameLocation loc)
    {
        if (MirrorsDictField?.GetValue(null) is IDictionary mirrors && mirrors.Count > 0)
            return true;
        return loc.Map?.GetLayer("Mirrors") != null;
    }

    /// <summary>
    /// Replaces DR's <c>LayerPatch.DrawNormalPrefix</c> with a viewport-aware, lazy-RT version:
    /// skips ALL empty passes (Mirrors, sunny-day Puddles, off-screen Water/Sky, active pinch-zoom).
    /// NOTE: <c>LayerPatch.DrawNormalPrefix</c> is a STATIC method whose parameter 0 is named <c>__instance</c>,
    /// so we MUST bind it via <c>[HarmonyArgument(0)] Layer layer</c> (otherwise Harmony injects <c>null</c>!).
    /// </summary>
    private static bool Prefix_LayerPatch_DrawNormalPrefix(
        [HarmonyArgument(0)] Layer? layer,
        IDisplayDevice displayDevice,
        xTile.Dimensions.Rectangle mapViewport,
        Location displayOffset,
        int pixelZoom,
        float sort_offset,
        ref bool __result)
    {
        __result = true;

        if (layer == null || string.IsNullOrEmpty(layer.Id))
            return false;

        GameLocation? loc = Game1.currentLocation;
        if (loc == null)
            return false;

        if (SetIsDrawingPuddles != null)
        {
            SetIsDrawingPuddles(false);
            SetIsDrawingWater!(false);
            SetIsDrawingMirror!(false);
        }
        else
        {
            IsDrawingPuddlesField!.SetValue(null, false);
            IsDrawingWaterField!.SetValue(null, false);
            IsDrawingMirrorField!.SetValue(null, false);
        }

        // During active pinch-zoom resizing, skip reflections cleanly (0 FBO stalls!)
        if (ResizePending)
            return false;

        Layer? lowestBg = loc.backgroundLayers.Count > 0 ? loc.backgroundLayers[0].Key : null;
        if (ReferenceEquals(layer, lowestBg) || layer.Equals(lowestBg))
        {
            object? cfg = DrConfigField?.GetValue(null);
            bool cfgWater = cfg != null && ModConfigWaterEnabledProp != null && (bool)ModConfigWaterEnabledProp.GetValue(cfg)!;
            object? waterSettings = CurrentWaterSettingsField?.GetValue(null);
            bool locWaterEnabled = waterSettings == null || WaterSettingsEnabledProp == null || (bool)WaterSettingsEnabledProp.GetValue(waterSettings)!;
            bool cfgSky = cfg != null && ModConfigSkyEnabledProp != null && (bool)ModConfigSkyEnabledProp.GetValue(cfg)!;
            bool shouldDrawNightSky = (bool)ShouldDrawNightSkyField!.GetValue(null)!;
            bool shouldDrawMirror = (bool)ShouldDrawMirrorField!.GetValue(null)!;
            object? puddleSettings = CurrentPuddleSettingsField?.GetValue(null);
            bool puddleGenEnabled = puddleSettings != null && PuddleSettingsShouldGenProp != null && (bool)PuddleSettingsShouldGenProp.GetValue(puddleSettings)!;

            bool hasMirrors = HasMirrorsInLocation(loc);
            bool wantWater = cfgWater && locWaterEnabled;
            bool wantSky = cfgSky && shouldDrawNightSky;
            bool hasVisibleWater = (wantWater || wantSky) && HasVisibleWaterInViewport(loc, mapViewport);
            bool hasPuddles = puddleGenEnabled && HasPuddlesInLocation(loc);

            // FAST PATH: Nothing reflective visible in viewport -> 0 RT switches, 0 extra passes!
            if (!hasMirrors && !hasVisibleWater && !hasPuddles)
                return false;

            var (rtW, rtH) = GetTargetRtDimensions();
            if (RasterizerField?.GetValue(null) == null)
                RasterizerField?.SetValue(null, new RasterizerState { CullMode = CullMode.CullClockwiseFace });

            CacheSpriteBatchDel!(Game1.spriteBatch, true);

            if (hasMirrors)
            {
                EnsureMirrorRts(rtW, rtH);
                RenderMirrorsLayerDel?.Invoke();
                if (shouldDrawMirror)
                {
                    IsFilteringMirrorField!.SetValue(null, true);
                    RenderMirrorPlayerDel?.Invoke();
                    IsFilteringMirrorField!.SetValue(null, false);
                }
            }

            bool filteringWater = false;
            bool filteringSky = false;

            if (hasVisibleWater && wantWater)
            {
                EnsureRt(PlayerWaterRtField, rtW, rtH);
                IsFilteringWaterField!.SetValue(null, true);
                filteringWater = true;
                RenderWaterPlayerDel!();
            }

            LayerPatchWaterColorField!.SetValue(null, loc.waterColor.Value);

            // The puddle pass samples the night sky even on maps without water tiles.
            if (wantSky && (hasVisibleWater || hasPuddles))
            {
                EnsureRt(NightSkyRtField, rtW, rtH);
                filteringSky = hasVisibleWater;
                if (filteringSky)
                {
                    float waterAlpha = (float)WaterAlphaField!.GetValue(null)!;
                    loc.waterColor.Value = new XnaColor(60, 240, 255) * waterAlpha;
                }

                RenderWaterNightSkyDel?.Invoke();
            }

            if (hasPuddles)
            {
                EnsureRt(PuddlesRtField, rtW, rtH);
                IsFilteringPuddlesField!.SetValue(null, true);
                RenderPuddlesDel?.Invoke();
                IsFilteringPuddlesField!.SetValue(null, false);
                IsDrawingPuddlesField!.SetValue(null, true);

                if ((bool)ShouldDrawPuddlesField!.GetValue(null)!)
                {
                    EnsureRt(PlayerPuddleRtField, rtW, rtH);
                    IsFilteringPuddlesField!.SetValue(null, true);
                    RenderPuddlePlayerDel?.Invoke();
                    IsFilteringPuddlesField!.SetValue(null, false);
                }
            }

            Game1.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, null);
            HandleBgDrawDel!();
            Game1.spriteBatch.End();
            ResumeSpriteBatchDel!(Game1.spriteBatch);

            if (!filteringWater && !filteringSky)
                return false;

            DrawNormalReversePatchDel!(layer, displayDevice, mapViewport, displayOffset, pixelZoom, 0f);
            ShouldSkipWaterOverlayField!.SetValue(null, true);
            loc.drawWater(Game1.spriteBatch);
            ShouldSkipWaterOverlayField!.SetValue(null, false);

            if (shouldDrawNightSky && filteringSky)
            {
                CacheSpriteBatchDel!(Game1.spriteBatch, true);
                DrawNightSkyDel?.Invoke();
                if (filteringWater)
                {
                    IsFilteringWaterField!.SetValue(null, false);
                    IsDrawingWaterField!.SetValue(null, true);
                }
                ResumeSpriteBatchDel!(Game1.spriteBatch);
            }
            else if (filteringWater)
            {
                CacheSpriteBatchDel!(Game1.spriteBatch, true);
                bool isWavy = waterSettings != null && WaterSettingsWavyProp != null && (bool)WaterSettingsWavyProp.GetValue(waterSettings)!;
                DrawRenderedCharsDel!(isWavy);
                IsFilteringWaterField!.SetValue(null, false);
                IsDrawingWaterField!.SetValue(null, true);
                ResumeSpriteBatchDel!(Game1.spriteBatch);
            }

            return false;
        }
        else if (layer.Id.Equals("Buildings", StringComparison.OrdinalIgnoreCase))
        {
            if (LayerPatchWaterColorField?.GetValue(null) is XnaColor savedWaterColor && savedWaterColor.A != 0)
                loc.waterColor.Value = savedWaterColor;

            // Only draw mirrorsLayerRenderTarget if this location actually has mirrors and the RT exists!
            if (HasMirrorsInLocation(loc) && MirrorsLayerRtField?.GetValue(null) is RenderTarget2D mirrorsRt && !mirrorsRt.IsDisposed)
            {
                Game1.spriteBatch.Draw(mirrorsRt, Vector2.Zero, XnaColor.White);
                if ((bool)ShouldDrawMirrorField!.GetValue(null)!)
                {
                    CacheSpriteBatchDel!(Game1.spriteBatch, true);
                    DrawMirrorReflectionDel?.Invoke(mirrorsRt);
                    ResumeSpriteBatchDel!(Game1.spriteBatch);
                }
            }
            return false;
        }

        return false;
    }

    private static T? CreateStaticDel<T>(MethodInfo? method) where T : Delegate
    {
        if (method == null)
            return null;
        try
        {
            return (T)Delegate.CreateDelegate(typeof(T), method);
        }
        catch
        {
            return null;
        }
    }

    // =========================================================================
    // 3. O(1) Per-TileSheet Water Mask (Replaces 4 Dict Lookups Per Tile)
    // =========================================================================
    private static bool[] GetWaterMask(TileSheet sheet)
    {
        if (TileSheetWaterMasks.TryGetValue(sheet, out bool[]? mask))
            return mask;

        int tileCount = Math.Max(1, sheet.TileCount);
        mask = new bool[tileCount];

        // Scan sheet.Properties once for "@TileIndex@<N>@Water"
        foreach (KeyValuePair<string, PropertyValue> kvp in sheet.Properties)
        {
            string key = kvp.Key;
            if (key.StartsWith("@TileIndex@", StringComparison.Ordinal) && key.EndsWith("@Water", StringComparison.Ordinal))
            {
                // Format: "@TileIndex@<num>@Water"
                int start = 11;
                int len = key.Length - 11 - 6;
                if (len > 0 && int.TryParse(key.AsSpan(start, len), out int idx) && (uint)idx < (uint)tileCount)
                    mask[idx] = true;
            }
        }

        TileSheetWaterMasks.AddOrUpdate(sheet, mask);
        return mask;
    }

    private static Func<bool> BuildStaticBoolGetter(FieldInfo field)
    {
        var dm = new System.Reflection.Emit.DynamicMethod(
            "DR_Get_" + field.Name,
            typeof(bool),
            Type.EmptyTypes,
            field.DeclaringType!,
            skipVisibility: true
        );
        var il = dm.GetILGenerator();
        il.Emit(System.Reflection.Emit.OpCodes.Ldsfld, field);
        il.Emit(System.Reflection.Emit.OpCodes.Ret);
        return dm.CreateDelegate<Func<bool>>();
    }

    private static bool Prefix_ActualDrawTilePrefix(Tile? tile, ref bool __result)
    {
        // Fast zero-alloc check: if none of the special DR filter modes are active, skip immediately!
        bool drawingWater = GetIsDrawingWater!();
        bool filteringWater = GetIsFilteringWater!();
        bool filteringPuddles = GetIsFilteringPuddles!();
        bool filteringSky = GetIsFilteringSky!();
        bool filteringStar = GetIsFilteringStar!();

        if (!drawingWater && !filteringWater && !filteringPuddles && !filteringSky && !filteringStar)
        {
            __result = true;
            return false;
        }

        // Let original handle puddles/sky/star drawing
        if (filteringPuddles || filteringSky || filteringStar)
            return true;

        // O(1) water mask check (eliminates 4 Dictionary lookups per tile!)
        if (tile?.TileSheet == null)
        {
            __result = true;
            return false;
        }

        bool[] mask = GetWaterMask(tile.TileSheet);
        int tileIdx = tile.TileIndex;
        bool isWater = (uint)tileIdx < (uint)mask.Length && mask[tileIdx];

        if (drawingWater && isWater)
        {
            __result = false;
            return false;
        }
        if (filteringWater && !isWater)
        {
            __result = false;
            return false;
        }

        __result = true;
        return false;
    }

    // =========================================================================
    // 4 & 5. Fast Warp: Sunny Puddle Skip + Cached Map Presets
    // =========================================================================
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

    private static bool Prefix_GmcmHelper_Register(bool loadLocationNames = false)
    {
        // Skip redundant 440-location GMCM re-registration on every DayStarted after initial registration.
        if (loadLocationNames && GmcmRegisteredOnce)
            return false;
        if (!loadLocationNames)
            GmcmRegisteredOnce = true;
        return true;
    }

    private static Action<bool>? CreateStaticBoolSetter(FieldInfo? field)
    {
        if (field == null)
            return null;
        var dm = new System.Reflection.Emit.DynamicMethod(
            "DR_Set_" + field.Name,
            typeof(void),
            new[] { typeof(bool) },
            field.DeclaringType ?? typeof(DynamicReflectionsOptimizer),
            skipVisibility: true
        );
        var il = dm.GetILGenerator();
        il.Emit(System.Reflection.Emit.OpCodes.Ldarg_0);
        il.Emit(System.Reflection.Emit.OpCodes.Stsfld, field);
        il.Emit(System.Reflection.Emit.OpCodes.Ret);
        return dm.CreateDelegate<Action<bool>>();
    }
}
#endif
