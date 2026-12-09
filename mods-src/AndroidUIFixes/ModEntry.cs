using AndroidUIFixes.Patches;
using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;

namespace AndroidUIFixes;

public class ModEntry : Mod
{
    internal static IMonitor SMonitor = null!;
    internal static IModHelper SHelper = null!;
    private Harmony _harmony = null!;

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
    }
}
