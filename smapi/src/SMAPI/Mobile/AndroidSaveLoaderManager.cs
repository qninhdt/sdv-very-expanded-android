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
    static bool passedSaveParsed;
    static bool passedLoadForNewGame;
    static bool passedBasicInfo;
    static bool waitingForDayStartedHide;
    static long phaseStartTimestamp;
    static int lastPhaseId;

    internal static bool IsWaitingForDayStartedHide => waitingForDayStartedHide;

    internal static void OnSaveFullyReady()
    {
        if (!waitingForDayStartedHide)
            return;
        waitingForDayStartedHide = false;
        AndroidModLoaderManager.AdvanceProgress(100);
        AndroidModLoaderManager.StopLoadingScreen();
    }

    internal static void StartLoader()
    {
        // Flush any remaining deferred in-game/save-load optimizers (LazyTilesheetOptimizer,
        // PathfindingOptimizer, SaveLoadModsOptimizer, etc.) BEFORE Load_ReadSave / Load_LoadForNewGame begins!
        AndroidModFixManager.Instance?.EnsureDeferredInGameOptimizersApplied();

        // Restore normal GC compaction during save loading (SustainedLowLatency re-enabled after DayStarted).
        try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.Interactive; } catch { }
        StardewModdingAPI.Metadata.CoreAssetPropagator.ClearDeferredMapReloads();

        monitor = SCore.Instance.SMAPIMonitor as Monitor;
        saveParsedRaised = false;
        passedSaveParsed = false;
        passedLoadForNewGame = false;
        passedBasicInfo = false;
        waitingForDayStartedHide = false;
        lastPhaseId = 0;
        phaseStartTimestamp = Stopwatch.GetTimestamp();

        AndroidModLoaderManager.StartSaveLoadingScreen();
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

            // Map SaveGame.getLoadEnumerator's NON-MONOTONIC raw yield integers (which yield `1` during
            // both Load_Farmer and Load_Locations!) to a strictly monotonic, live-tracked 2..95% curve.
            int? step = Game1.currentLoader?.Current;
            if (step.HasValue)
                UpdateSaveProgressMonotonic(step.Value);

            switch (step)
            {
                case 20 when (!saveParsedRaised && SaveGame.loaded != null):
                    saveParsedRaised = true;
                    passedSaveParsed = true;
                    score.OnLoadStageChanged(LoadStage.SaveParsed);
                    AndroidModLoaderManager.AdvanceProgress(35);
                    break;

                case 36:
                    passedBasicInfo = true;
                    score.OnLoadStageChanged(LoadStage.SaveLoadedBasicInfo);
                    AndroidModLoaderManager.AdvanceProgress(78);
                    break;

                case 50:
                    score.OnLoadStageChanged(LoadStage.SaveLoadedLocations);
                    AndroidModLoaderManager.AdvanceProgress(90);
                    break;

                default:
                    if (Game1.gameMode == Game1.playingGameMode)
                        score.OnLoadStageChanged(LoadStage.Preloaded);
                    break;
            }

            if (step is null)
            {
                // Do NOT hide the overlay yet if entering gameplay: SCore still needs to run
                // Game1.OnDayStarted, LoadStage.Ready, SaveLoaded, and DayStarted (0.6-3.6s!).
                if (Game1.gameMode == Game1.playingGameMode)
                {
                    waitingForDayStartedHide = true;
                    AndroidModLoaderManager.AdvanceProgress(95);
                }
                else
                {
                    // Load failed or returned to title -> hide overlay immediately.
                    AndroidModLoaderManager.StopLoadingScreen();
                }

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

    private static void UpdateSaveProgressMonotonic(int rawStep)
    {
        // Determine real monotonic stage (handling SaveGame's raw `yield return 1` inside Load_Farmer & Load_Locations!)
        int phaseId;
        int pct;

        if (!passedSaveParsed && rawStep < 19)
        {
            // Phase 0: Load_ReadSave (XML deserialization, ~25-35% of save load) -> 2..28%
            phaseId = 1;
            double sec = GetPhaseElapsedSeconds(phaseId);
            pct = 2 + (int)(26.0 * (1.0 - Math.Exp(-sec / 2.5)));
        }
        else if (rawStep is 19 or 20)
        {
            // Phase 1: SaveParsed + AudioChanges -> 28..35%
            passedSaveParsed = true;
            phaseId = 2;
            pct = rawStep == 19 ? 29 : 31;
        }
        else if (rawStep == 24)
        {
            // Phase 2: Load_LoadForNewGame (creating ~440 locations, ~35-55% of save load) -> 35..72%
            // Use LIVE Game1.locations.Count vs Game1.locationData.Count for accurate real-time progress!
            passedSaveParsed = true;
            passedLoadForNewGame = true;
            phaseId = 3;
            int created = Game1.locations?.Count ?? 0;
            int expected = Math.Max(created, Game1.locationData?.Count ?? 440);
            double ratio = expected > 0 ? Math.Clamp((double)created / expected, 0.0, 1.0) : 0.0;
            pct = 35 + (int)(ratio * 37.0);
        }
        else if (rawStep is 25 or 26 || (passedLoadForNewGame && !passedBasicInfo && rawStep == 1))
        {
            // Phase 3: Post-NewGame + Load_Farmer (rawStep == 1!) -> 73..75%
            phaseId = 4;
            pct = rawStep == 1 ? 74 : 73;
        }
        else if (rawStep == 36)
        {
            // Phase 4: SaveLoadedBasicInfo -> 76..78%
            passedBasicInfo = true;
            phaseId = 5;
            pct = 76;
        }
        else if (passedBasicInfo && rawStep == 1)
        {
            // Phase 5: Load_Locations (440 location transfers + 150 NPC schedules; rawStep == 1!) -> 78..89%
            phaseId = 6;
            double sec = GetPhaseElapsedSeconds(phaseId);
            pct = 78 + (int)(11.0 * (1.0 - Math.Exp(-sec / 1.5)));
        }
        else if (rawStep >= 50)
        {
            // Phase 6: Tail (setGraphicsForSeason, Preloaded, AddNPCs, resetForPlayerEntry) -> 90..95%
            phaseId = 7;
            pct = 90 + Math.Clamp((rawStep - 50) * 5 / 50, 0, 5);
        }
        else
        {
            // New Game (Utility.generateNewFarm) or other loader: smooth progress without jumping backwards
            phaseId = 8;
            int created = Game1.locations?.Count ?? 0;
            int expected = Math.Max(1, Game1.locationData?.Count ?? 440);
            pct = 10 + (int)(Math.Clamp((double)created / expected, 0.0, 1.0) * 80.0);
        }

        AndroidModLoaderManager.AdvanceProgress(pct);
    }

    private static double GetPhaseElapsedSeconds(int phaseId)
    {
        long now = Stopwatch.GetTimestamp();
        if (phaseId != lastPhaseId)
        {
            lastPhaseId = phaseId;
            phaseStartTimestamp = now;
            return 0.0;
        }
        return Stopwatch.GetElapsedTime(phaseStartTimestamp, now).TotalSeconds;
    }
}
