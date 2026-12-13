using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Android.App;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Enums;
using StardewModdingAPI.Framework;
using StardewValley;

namespace StardewModdingAPI.Mobile;

internal static class AndroidSaveLoaderManager
{
    public static bool IsSaveParsed => Context.LoadStage is LoadStage.SaveParsed;
    static Monitor monitor;
    static bool saveParsedRaised;

    internal static void StartLoader()
    {
        monitor = SCore.Instance.SMAPIMonitor as Monitor;
        saveParsedRaised = false;
        AndroidModLoaderManager.Progress = 0;
        monitor.Log("Game loader with AndroidSaveLoader currentLoader.MoveNext()", Monitor.ContextLogLevel);
        AndroidGameLoopManager.RegisterOnGameUpdating(OnGameUpdating_AndroidSaveLoader);
    }

    // Run Save.currentLoader.MoveNext() in a time-budgeted loop (up to 100ms/frame) so non-blocking
    // loader steps don't each burn a full 16.67ms VSync frame, while still yielding immediately when
    // waiting on background tasks (so AndroidSModHooks can pump GL calls).
    static bool OnGameUpdating_AndroidSaveLoader(GameTime gameTime)
    {
        var score = SCore.Instance;
        var sw = Stopwatch.StartNew();
        int? prevStep = null;

        while (true)
        {
            Game1.game1.UpdateTitleScreenDuringLoadingMode();

            // raise load stage changed
            int? step = Game1.currentLoader?.Current;
            if (step.HasValue)
                AndroidModLoaderManager.Progress = Math.Clamp(step.Value, 1, 100);
            switch (step)
            {
                case 20 when (!saveParsedRaised && SaveGame.loaded != null):
                    saveParsedRaised = true;
                    score.OnLoadStageChanged(LoadStage.SaveParsed);
                    break;

                case 36:
                    score.OnLoadStageChanged(LoadStage.SaveLoadedBasicInfo);
                    break;

                case 50:
                    score.OnLoadStageChanged(LoadStage.SaveLoadedLocations);
                    break;

                default:
                    if (Game1.gameMode == Game1.playingGameMode)
                        score.OnLoadStageChanged(LoadStage.Preloaded);
                    break;
            }

            if (step is null)
            {
                AndroidModLoaderManager.StopLoadingScreen();
                monitor.Log("Game loader done.", Monitor.ContextLogLevel);
                AndroidGameLoopManager.UnregisterOnGameUpdating(OnGameUpdating_AndroidSaveLoader);
                return false;
            }

            // Yield to AndroidSModHooks if a background task is active, if the loader is spinning on
            // the same step waiting on async work, or if our per-frame budget is reached.
            if (AndroidSModHooks.HasActiveBackgroundTasks || step == prevStep || sw.Elapsed.TotalMilliseconds >= 100.0)
                return true;

            prevStep = step;
        }
    }
}
