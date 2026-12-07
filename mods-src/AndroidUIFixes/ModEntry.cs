using AndroidUIFixes.Patches;
using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;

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

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        MapPagePatch.ApplyModPatches(_harmony);
    }
}
