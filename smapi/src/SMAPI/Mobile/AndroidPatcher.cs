using System;
using HarmonyLib;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal;
using StardewModdingAPI.Mobile.Facade;
using StardewModdingAPI.Mobile.Mods;
using StardewModdingAPI.Mobile.Vectors;
using StardewValley;
using StardewValley.Menus;
using StardewValley.SaveSerialization;

namespace StardewModdingAPI.Mobile;

[HarmonyPatch]
internal static class AndroidPatcher
{
    public static Harmony? harmony { get; private set; }
    internal static void Setup()
    {
        AndroidLogger.Log("===========================");
        AndroidLogger.Log("===========================");
        AndroidLogger.Log("On AndroidPatcher.Setup()");

        try
        {
            //setup
            Log.enabled = true;
            harmony = new Harmony(nameof(AndroidPatcher));

            TitleMenuSplashFix.Init();

            // Android: let the ADB shell push SMAPI console commands into the running game.
            Adb.SmapiAdbBridge.Initialize();
        }
        catch (Exception ex)
        {
            Console.WriteLine("Error on AndroidPatcher.Setup()");
            AndroidLogger.Log(ex);
            throw;
        }
    }
    static void ApplyHarmonyPatchAll()
    {
        var monitor = SCore.Instance.SMAPIMonitor;
        monitor.Log("On ApplyHarmonyPatchAll()..");
        try
        {
            // Patch explicit SMAPI boot-critical Harmony classes directly instead of calling harmony.PatchAll().
            // Purely in-game/save-load classes are deferred past Title Screen (and flushed before SaveGame.Load / newGame).
            Type[] bootPatchTypes =
            [
                typeof(AndroidPatcher),
                typeof(AndroidGameLoopManager),
                typeof(AndroidGameOptions),
                typeof(Audio.CustomAudioCueModificationManager),
                typeof(MobileFarmChooserPatcher),
                typeof(Optimizer.FastMenuTransitionOptimizer),
                typeof(Texture2DRewriter)
            ];
            foreach (Type patchType in bootPatchTypes)
                harmony!.CreateClassProcessor(patchType).Patch();
            Optimizer.FastMapCache.EnableLazyTileProperties(harmony!);

            monitor.Log($"Done explicit boot Harmony patches ({bootPatchTypes.Length} classes).");
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            monitor.Log(ex.GetLogSummary(), LogLevel.Error);
            throw;
        }
    }
    static void SetupModFix()
    {
        //Register mod fix here
        var modFix = AndroidModFixManager.Init();
        AndroidGameOptions.Init(modFix);
        //list mods
        FarmTypeManagerFix.Init(modFix);
        SpaceCoreFix.Init(modFix);
        SveFix.Init(modFix);
        GenericConfigMenuModFix.Init(modFix);
        UnlockableBundlesModFix.Init(modFix);
        FashionSenseModFix.Init(modFix);
        DisableSaveBackup.Init(modFix);
        ModQuickSaveOptionPage.Init(modFix);
        BETASFix.Init(modFix);
        Optimizer.ContentPatcherAnimationsOptimizer.Init(modFix);
        Optimizer.DynamicReflectionsOptimizer.Init(modFix);
        Optimizer.HotModsOptimizer.Init(modFix);
        Optimizer.SaveLoadModsOptimizer.Init(modFix);
    }
    internal static void OnBeforeSCoreRun()
    {
        var saveBackupZip = new SaveBackupZip();
        saveBackupZip.Start();

        SetupModFix();
        ApplyHarmonyPatchAll();
        VectorTypeConverterFix.ApplyPatch(harmony);
        MobileFarmChooserPatcher.Patch(harmony);
        Optimizer.DeferredHarmonyBootManager.InstallAndBeginDeferral(harmony!);

        // Defer purely in-game / save-load Harmony patches past Title Screen (flushed automatically
        // before SaveGame.Load / loadForNewGame so save-load & gameplay always get every optimizer!).
        var modFix = AndroidModFixManager.Instance;
        modFix.RegisterDeferredCoreAction(() => harmony!.CreateClassProcessor(typeof(Optimizer.LazyTilesheetOptimizer)).Patch());
        modFix.RegisterDeferredCoreAction(() => harmony!.CreateClassProcessor(typeof(Optimizer.PathfindingOptimizer)).Patch());
        modFix.RegisterDeferredCoreAction(() => Optimizer.UpdateLocationsOptimizer.Apply(harmony!));
        modFix.RegisterDeferredCoreAction(() => Optimizer.RenderTargetOptimizer.Apply(harmony!));
        modFix.RegisterDeferredCoreAction(() => Optimizer.WorldRenderOptimizer.Apply(harmony!));
        modFix.RegisterDeferredCoreAction(() => harmony!.CreateClassProcessor(typeof(LetterViewerMenuRewriter)).Patch());
        modFix.RegisterDeferredCoreAction(() => LetterViewerMenuRewriter.ApplyPatch(harmony));
        modFix.RegisterDeferredCoreAction(() => harmony!.CreateClassProcessor(typeof(MenuWithInventoryPatcher)).Patch());
        modFix.RegisterDeferredCoreAction(() => harmony!.CreateClassProcessor(typeof(OptionsPageFacade)).Patch());
        modFix.RegisterDeferredCoreAction(() =>
        {
            if (Game1.otherFarmers != null && Game1.otherFarmers.Serializer == null)
                Game1.otherFarmers.Serializer = SaveSerializer.GetSerializer(typeof(Farmer));
        });
    }

    // Defer building the giant XmlSerializer(typeof(Farmer)) for otherFarmers past Title Screen:
    // Android is single-player at boot, and StartupPreferences.serializer is the only serializer
    // needed by AfterLoadContent() -> loadPreferences(). otherFarmers.Serializer is populated right
    // after Title Screen (and synchronously before any save load / new game).
    [HarmonyPatch(typeof(Game1), "InitializeSerializers")]
    [HarmonyPrefix]
    static bool Prefix_InitializeSerializers()
    {
        if (StartupPreferences.serializer == null)
            StartupPreferences.serializer = SaveSerializer.GetSerializer(typeof(StartupPreferences));
        AndroidContentLoaderManager.FinishedFirstInitSerializers = true;
        return false;
    }


    static WeakReference<ConfirmationDialog>? _pendingEmergencyDialog;
    static string? _pendingEmergencyPrompt;
    static int _lastEmergencyDialogLayoutW;
    static int _lastEmergencyDialogLayoutH;

    // Route native Stardew Mobile TitleMenu emergency restore dialog to QuickSave backup engine
    [HarmonyPatch(typeof(TitleMenu), nameof(TitleMenu.checkForAndLoadEmergencySave))]
    [HarmonyPrefix]
    static bool Disable_checkForAndLoadEmergencySave(ref bool __result)
    {
        if (TitleMenu.PromptedEmergencySave)
        {
            __result = false;
            return false;
        }

        TitleMenu.PromptedEmergencySave = true;

        if (ModQuickSaveOptionPage.HasValidEmergencyBackup())
        {
            string prompt = Game1.content.LoadString("Strings\\UI:question_restore_backup");
            var dialog = new ConfirmationDialog(
                prompt,
                onConfirm: _ =>
                {
                    TitleMenu.subMenu = null;
                    _pendingEmergencyDialog = null;
                    if (ModQuickSaveOptionPage.TryLoadFromTitle())
                        Game1.exitActiveMenu();
                },
                onCancel: _ =>
                {
                    TitleMenu.subMenu = null;
                    _pendingEmergencyDialog = null;
                    ModQuickSaveOptionPage.DiscardEmergencyBackup();
                }
            );

            _pendingEmergencyDialog = new WeakReference<ConfirmationDialog>(dialog);
            _pendingEmergencyPrompt = prompt;
            _lastEmergencyDialogLayoutW = 0;
            _lastEmergencyDialogLayoutH = 0;

            TitleMenu.subMenu = dialog;
            TitleMenu.SkipSplashScreens = true;
            __result = true;
            return false;
        }

        __result = false;
        return false;
    }

    // Center the TitleMenu emergency restore ConfirmationDialog using the actual GraphicsDevice
    // viewport bound during draw() (works on any Android DPI/uiScale where TitleMenu.update
    // constructed the dialog before uiScreen/uiViewport scaling took effect).
    [HarmonyPatch(typeof(ConfirmationDialog), nameof(ConfirmationDialog.draw))]
    [HarmonyPrefix]
    static void Prefix_ConfirmationDialog_Draw(ConfirmationDialog __instance, Microsoft.Xna.Framework.Graphics.SpriteBatch b)
    {
        if (_pendingEmergencyDialog is null || !_pendingEmergencyDialog.TryGetTarget(out var target) || !ReferenceEquals(target, __instance))
            return;

        var vp = b.GraphicsDevice.Viewport;
        int viewW = vp.Width;
        int viewH = vp.Height;
        if (viewW <= 0 || viewH <= 0 || (viewW == _lastEmergencyDialogLayoutW && viewH == _lastEmergencyDialogLayoutH))
            return;

        _lastEmergencyDialogLayoutW = viewW;
        _lastEmergencyDialogLayoutH = viewH;

        int marginX = Math.Max(Game1.xEdge + 32, 64);
        int boxW = Math.Max(480, Math.Min(viewW - marginX * 2, 1100));
        int boxH = 260;
        var centeredBox = new Microsoft.Xna.Framework.Rectangle(
            (viewW - boxW) / 2,
            (viewH - boxH) / 2,
            boxW,
            boxH
        );

        AccessTools.Field(typeof(ConfirmationDialog), "box")?.SetValue(__instance, centeredBox);
        if (!string.IsNullOrEmpty(_pendingEmergencyPrompt))
        {
            AccessTools.Field(typeof(ConfirmationDialog), "message")?.SetValue(
                __instance,
                Game1.parseText(_pendingEmergencyPrompt, Game1.dialogueFont, boxW - 64)
            );
        }
        __instance.width = viewW;
        __instance.height = viewH;
        __instance.xPositionOnScreen = 0;
        __instance.yPositionOnScreen = 0;

        if (__instance.okButton is not null)
        {
            __instance.okButton.bounds = new Microsoft.Xna.Framework.Rectangle(
                centeredBox.X + centeredBox.Width / 2 + 24,
                centeredBox.Y + centeredBox.Height - 28 - 80,
                80,
                80
            );
        }
        if (__instance.cancelButton is not null)
        {
            __instance.cancelButton.bounds = new Microsoft.Xna.Framework.Rectangle(
                centeredBox.X + centeredBox.Width / 2 - 24 - 80,
                centeredBox.Y + centeredBox.Height - 28 - 80,
                80,
                80
            );
        }
    }
}
