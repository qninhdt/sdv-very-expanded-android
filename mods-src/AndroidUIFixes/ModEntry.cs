using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AndroidUIFixes.Patches;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData;
using StardewValley.Menus;

namespace AndroidUIFixes;

public class ModEntry : Mod
{
    internal static IMonitor SMonitor = null!;
    internal static IModHelper SHelper = null!;
    private Harmony _harmony = null!;
    private bool _earlyVietnameseApplied;

    public override void Entry(IModHelper helper)
    {
        SMonitor = this.Monitor;
        SHelper = helper;
        _harmony = new Harmony(this.ModManifest.UniqueID);

        if (Constants.TargetPlatform != GamePlatform.Android)
        {
            SMonitor.Log("Not running on Android; AndroidUIFixes patches skipped.", LogLevel.Trace);
            return;
        }

        GameMenuTabPatch.Apply(_harmony);
        CalendarBooksellerPatch.Apply(_harmony);
        MapPagePatch.ApplyCore(_harmony);
        _harmony.CreateClassProcessor(typeof(LanguageMenuPatch)).Patch();
        _harmony.CreateClassProcessor(typeof(VietnameseClockPatch)).Patch();

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.GameLoop.UpdateTicked += RestoreTitleLanguage;
        helper.Events.Content.AssetsInvalidated += OnAssetsInvalidated;
    }

    private void OnAssetsInvalidated(object? sender, AssetsInvalidatedEventArgs e)
    {
        if (!_earlyVietnameseApplied)
            return;

        if (Game1.activeClickableMenu is TitleMenu title
            && e.NamesWithoutLocale.Any(name => name.IsEquivalentTo("Minigames/TitleButtons")))
        {
            title.titleButtonsTexture = title.menuContent.Load<Texture2D>("Minigames\\TitleButtons");
            title.setUpIcons();
        }
    }

    private void RestoreTitleLanguage(object? sender, UpdateTickedEventArgs e)
    {
        if (TitleMenu.ticksUntilLanguageLoad >= 0)
            return;

        this.Helper.Events.GameLoop.UpdateTicked -= RestoreTitleLanguage;
        if (Game1.activeClickableMenu is TitleMenu title
            && title.startupPreferences.languageCode == LanguageMenuPatch.VietnameseLanguageId
            && LocalizedContentManager.CurrentModLanguage?.Id != LanguageMenuPatch.VietnameseLanguageId
            && LanguageMenuPatch.GetVietnameseLanguage() is { } language)
        {
            LocalizedContentManager.SetModLanguage(language);
        }
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        MapPagePatch.ApplyModPatches(_harmony);
        TryApplyVietnameseBeforeFirstTick();
    }

    /// <summary>
    /// Activate the saved Vietnamese custom language during <c>GameLaunched</c> (before Content Patcher Tick 1)
    /// so Content Patcher, SMAPI i18n, and FontSmasher all initialize directly in <c>vi</c> on the first pass,
    /// eliminating the 3.3s <c>en -&gt; vi</c> double-reload on Tick 2.
    /// </summary>
    private void TryApplyVietnameseBeforeFirstTick()
    {
        try
        {
            if (LocalizedContentManager.CurrentModLanguage?.Id == LanguageMenuPatch.VietnameseLanguageId)
                return;
            if (!this.Helper.ModRegistry.IsLoaded(LanguageMenuPatch.VietnameseLanguageId))
                return;

            string? savedLang = (Game1.activeClickableMenu as TitleMenu)?.startupPreferences?.languageCode;
            if (!string.Equals(savedLang, LanguageMenuPatch.VietnameseLanguageId, StringComparison.Ordinal))
                return;

            bool use24h = false;
            try
            {
                string? modsDir = Path.GetDirectoryName(this.Helper.DirectoryPath);
                if (!string.IsNullOrEmpty(modsDir))
                {
                    string viConfigPath = Path.Combine(modsDir, "[CP] Stardew Valley Vietnamese", "config.json");
                    if (File.Exists(viConfigPath))
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(viConfigPath));
                        if (doc.RootElement.TryGetProperty("TimeFormat", out var tf)
                            && string.Equals(tf.GetString(), "24", StringComparison.Ordinal))
                            use24h = true;
                    }
                }
            }
            catch { }

            var earlyLanguage = new ModLanguage
            {
                Id = LanguageMenuPatch.VietnameseLanguageId,
                LanguageCode = "vi",
                ButtonTexture = "Mods/ILoveFish.VietnameseTranslation/Button",
                UseLatinFont = true,
                FontFile = null,
                FontPixelZoom = 1.0f,
                FontApplyYOffset = false,
                UseGenderedCharacterTranslations = true,
                NumberComma = ",",
                ClockDateFormat = "[DAY_OF_WEEK]. [DAY_OF_MONTH]",
                ClockTimeFormat = use24h ? "[HOURS_24]:[MINUTES]" : "[HOURS_12]:[MINUTES] [AM_PM]",
                TimeFormat = use24h ? "[HOURS_24]:[MINUTES] " : "[HOURS_12]:[MINUTES] [AM_PM]"
            };

            LocalizedContentManager.SetModLanguage(earlyLanguage);
            _earlyVietnameseApplied = true;
        }
        catch (Exception ex)
        {
            SMonitor.Log($"Early Vietnamese language pre-activation skipped: {ex.Message}", LogLevel.Trace);
        }
    }
}
