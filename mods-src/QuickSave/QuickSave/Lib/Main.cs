using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using Netcode;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Locations;
using StardewValley.Network;
using HarmonyLib;
using static QuickSave.ModEntry;
using Microsoft.Xna.Framework;
using StardewValley.BellsAndWhistles;
using StardewValley.Pathfinding;
using QuickSave.API;
using Microsoft.Xna.Framework.Graphics;
using StardewValley.Extensions;
using StardewValley.Buildings;
using QuickSave.Lib.SaveDataExtras;
using System.IO;
using QuickSave.Compatibility;

namespace QuickSave.Lib
{
    internal class Main
    {
        private static IEnumerator<int>? SaveEnumerator;
        public static bool HasSaveEnumerator { get => SaveEnumerator is not null; }
        private static int Margin = 500;

        private static string? OldSaveName = null;
        private static ulong OldUniqueGameId;
        private static string? PendingTitleLoadSaveName = null;
        private static string? LastSaveFileName = QuickSaveEnumerator.QuicksaveFileName;
        private static bool ShowSavedHudToast = false;
        private static long LastPauseSaveTickMs = 0;
        private static string? LastPauseSaveSignature = null;
        public static bool IsSaving { get; private set; }
        public static bool IsLoading { get; private set; }

        private static int Ticks;
        private static int TicksWithEvents;

        internal static void Initialize()
        {
            Multiplayer.Initialize();
            LoadingScreen.Initialize();
            _FarmerTeam.Initialize();

            Helper.Events.Input.ButtonPressed += Input_ButtonPressed;
            Helper.Events.GameLoop.UpdateTicked += GameLoop_UpdateTicked;
            Helper.Events.GameLoop.ReturnedToTitle += GameLoop_ReturnedToTitle;
            Helper.Events.GameLoop.Saved += GameLoop_Saved;

            var harmony = new Harmony(ModManifest.UniqueID);

            harmony.Patch(
               original: AccessTools.DeclaredMethod(typeof(Game1), nameof(Game1.GetSaveGameName), new[] { typeof(bool) }),
               prefix: new HarmonyMethod(typeof(Main), nameof(Main.GetSaveGameName_Prefix))
            );

            harmony.Patch(
               original: AccessTools.DeclaredMethod(typeof(Game1), nameof(Game1.SetSaveName), new[] { typeof(string) }),
               prefix: new HarmonyMethod(typeof(Main), nameof(Main.SetSaveGameName_Prefix))
            );

            harmony.Patch(
               original: AccessTools.DeclaredMethod(typeof(Stable), nameof(Stable.grabHorse)),
               prefix: new HarmonyMethod(typeof(Main), nameof(Main.grabHorse_Prefix))
            );
        }

        private static void GameLoop_ReturnedToTitle(object? sender, ReturnedToTitleEventArgs e)
        {
            if (Context.ScreenId > 0)
                return;

            IsSaving = false;
            IsLoading = false;
            PendingTitleLoadSaveName = null;
            LoadingScreen.ClearCache();
            Ticks = 0;
        }

        private static void GameLoop_Saved(object? sender, StardewModdingAPI.Events.SavedEventArgs e)
        {
            if (IsSaving || !Context.IsMainPlayer)
                return;

            // Player slept and completed a normal end-of-day save: discard any mid-day backup
            // so the next app launch will not prompt to restore yesterday's backup.
            string saveFolder = SaveGame.FilterFileName(Game1.GetSaveGameName(false)) + "_" + Game1.uniqueIDForThisGame;
            EmergencyMarker.Clear(deleteQuickSaveFile: true, specificSaveFolder: saveFolder);
            LastPauseSaveSignature = null;
        }

        public static bool SetSaveGameName_Prefix()
            => !IsLoading;
        public static bool grabHorse_Prefix()
            => !IsLoading;


        public static bool GetSaveGameName_Prefix(bool set_value, ref string __result)
        {
            if (!IsLoading || !set_value)
                return true;
            //Prevent the savegame name from being changed to "Quicksave" while loading
            __result = !string.IsNullOrEmpty(PendingTitleLoadSaveName)
                ? PendingTitleLoadSaveName
                : Game1.GetSaveGameName(false);
            return false;
        }

        private static void GameLoop_UpdateTicked(object? sender, UpdateTickedEventArgs e)
        {
            if (IsLoading && Game1.gameMode == 3)
                LoadingComplete();

            if (SaveEnumerator is null)
                return;

            LoadingScreen.UpdateSaveText();
            SaveEnumerator.MoveNext();
            if (SaveEnumerator.Current >= 100) {
                Margin -= Game1.currentGameTime.ElapsedGameTime.Milliseconds;
                if (Margin <= 0)
                    SavingComplete();
            }
        }

        private static bool CanSaveOrLoad()
        {
            if (!Context.IsWorldReady)
                return false;

            if (!Context.IsMainPlayer)
                return false;

            if (Game1.isFestival())
                return false;

            if (!Context.IsPlayerFree || Game1.farmEvent is not null || Game1.isWarping)
                return false;

            if (IsLoading || IsSaving)
                return false;

            if (Context.HasRemotePlayers || Context.IsSplitScreen)
                return false;

            return true;
        }

        private static void Input_ButtonPressed(object? sender, ButtonPressedEventArgs e)
        {
            if (e.Button.Equals(Config.SaveButton))
                TrySave(true, QuickSaveEnumerator.QuicksaveFileName);
            else if (e.Button.Equals(Config.LoadButton))
                TryLoad(true, QuickSaveEnumerator.QuicksaveFileName);
        }

        /// <summary>Manual "Save Backup" button from Stardew Mobile OptionsPage.</summary>
        public static bool TrySaveManualBackup()
        {
            Game1.activeClickableMenu = null;
            ShowSavedHudToast = true;
            bool started = TrySave(true, QuickSaveEnumerator.QuicksaveFileName);
            if (!started)
                ShowSavedHudToast = false;
            return started;
        }

        /// <summary>
        /// Silent background auto-backup executed on the game worker thread during Android OnPause.
        /// Keeps the Android UI thread unblocked while writing an atomic FTM/SpaceCore-safe snapshot.
        /// </summary>
        public static bool TrySaveForAndroidPause()
        {
            try
            {
                if (Game1.options is not null && !Game1.options.autoSave)
                    return false;

                if (!CanSaveForPause())
                    return false;

                string signature = $"{Game1.uniqueIDForThisGame}:{Game1.year}:{Game1.currentSeason}:{Game1.dayOfMonth}:{Game1.timeOfDay}:{Game1.currentLocation?.NameOrUniqueName}:{Game1.player.TilePoint.X},{Game1.player.TilePoint.Y}";
                long nowMs = Environment.TickCount64;
                if (signature == LastPauseSaveSignature && (nowMs - LastPauseSaveTickMs) < 10_000)
                    return false;

                string saveName = Game1.GetSaveGameName(false);
                string saveFolder = SaveGame.FilterFileName(saveName) + "_" + Game1.uniqueIDForThisGame;
                string savefileName = QuickSaveEnumerator.QuicksaveFileName;

                IsSaving = true;
                Game1.game1.IsSaving = true;
                TicksWithEvents = Environment.TickCount;

                Multiplayer.BroadcastEventRaised(new API.SavingEventArgs());
                ModAPI.RaiseSaving(new API.SavingEventArgs());

                Ticks = Environment.TickCount;
                QuickSaveEnumerator.SaveSynchronously(savefileName);
                Monitor.Log($"Android pause backup created in {Environment.TickCount - Ticks}ms", LogLevel.Debug);

                ResetSleepingPositions();
                CheckPostSaveQuirks(out var extraData);
                Helper.Data.WriteSaveData<GameStateExtra>(SaveDataExtraManager.QuicksaveExtraName, null);

                IsSaving = false;
                Game1.game1.IsSaving = false;

                Multiplayer.BroadcastEventRaised(new API.SavedEventArgs(extraData));
                ModAPI.RaiseSaved(new API.SavedEventArgs(extraData));

                EmergencyMarker.Write(saveFolder, saveName, Game1.uniqueIDForThisGame, savefileName);
                LastPauseSaveSignature = signature;
                LastPauseSaveTickMs = Environment.TickCount64;

                Monitor.Log($"Android pause backup finished in {Environment.TickCount - TicksWithEvents}ms", LogLevel.Debug);
                return true;
            }
            catch (Exception ex)
            {
                IsSaving = false;
                if (Game1.game1 is not null)
                    Game1.game1.IsSaving = false;
                ResetSleepingPositions();
                Monitor.Log($"Android pause backup failed (non-fatal): {ex}", LogLevel.Warn);
                return false;
            }
        }

        private static bool CanSaveForPause()
        {
            if (!Context.IsWorldReady || !Context.IsMainPlayer)
                return false;
            if (Game1.gameMode != 3)
                return false;
            if (IsLoading || IsSaving || SaveGame.saveInProgress || SaveGame.IsProcessing)
                return false;
            if (Context.HasRemotePlayers || Context.IsSplitScreen)
                return false;
            if (Game1.isFestival() || Game1.eventUp || Game1.CurrentEvent is not null || Game1.farmEvent is not null || Game1.isWarping)
                return false;
            if (Game1.currentLocation is null || Game1.player is null)
                return false;
            if (Game1.player.isInBed.Value || Game1.newDay)
                return false;
            if (new DeepWoodsCompatibility().IsPlayerInDeepWoods())
                return false;

            // Allow saving while in-world or while a harmless pause/inventory/options menu is open,
            // but skip during dialogue, cutscenes, shipping, or save menus.
            if (Game1.activeClickableMenu is not null
                && Game1.activeClickableMenu is not StardewValley.Menus.GameMenu
                && Game1.activeClickableMenu is not StardewValley.Menus.OptionsPage)
                return false;

            return true;
        }

        public static bool HasValidEmergencyBackup()
        {
            return EmergencyMarker.TryReadValid() is not null;
        }

        public static void DiscardEmergencyBackup()
        {
            EmergencyMarker.Clear(deleteQuickSaveFile: false);
        }

        /// <summary>
        /// Loads the last emergency QuickSave directly from TitleMenu when the player confirms
        /// the native Stardew Mobile "Continue where you left off?" dialog.
        /// </summary>
        public static bool TryLoadFromTitle()
        {
            var marker = EmergencyMarker.TryReadValid();
            if (marker is null)
                return false;

            string file = Path.Combine(Program.GetSavesFolder(), marker.SaveFolder, marker.QuickSaveFile);
            if (!File.Exists(file))
            {
                EmergencyMarker.Clear(deleteQuickSaveFile: false);
                return false;
            }

            // Clear marker immediately before load so a corrupt snapshot can never cause a crash loop.
            EmergencyMarker.Clear(deleteQuickSaveFile: false);

            OldSaveName = marker.SaveName;
            OldUniqueGameId = marker.UniqueGameId;
            PendingTitleLoadSaveName = marker.SaveName;

            Monitor.Log($"Restoring emergency backup from TitleMenu: {file} ({marker.Season} {marker.DayOfMonth} Y{marker.Year} {marker.TimeOfDay})", LogLevel.Info);

            IsLoading = true;
            TicksWithEvents = Environment.TickCount;

            ModAPI.RaiseLoading(new LoadingEventArgs());

            Ticks = Environment.TickCount;
            SaveGame.Load(file);
            return true;
        }

        /// <summary>
        /// SMAPI Android doesn't use the API, but instead hooked into this function.
        /// So it still has to exist for that to work, even though QS doesn't use it
        /// </summary>
        [Obsolete("Please use the IQuickSaveAPI instead")]
        private static void TrySave()
        {
            TrySaveManualBackup();
        }
        public static bool TrySave(bool showRedMessage, string savefileName)
        {
            if (!CanSaveOrLoad())
                return false;

            if (!Game1.player.CanMove) {
                if (showRedMessage)
                    Game1.showRedMessage(I18n.SavingDisabled());
                return false;
            } else if (new DeepWoodsCompatibility().IsPlayerInDeepWoods()) {
                if (showRedMessage)
                    Game1.showRedMessage(I18n.SavingDisabled());
                return false;
            }

            LoadingScreen.CreateSaveText();
            Game1.game1.IsSaving = true;
            Margin = 500;
            LastSaveFileName = savefileName;

            string savefileFolder = SaveGame.FilterFileName(Game1.GetSaveGameName(false)) + "_" + Game1.uniqueIDForThisGame;
            var file = Path.Combine(Program.GetSavesFolder(), savefileFolder, savefileName);

            Monitor.Log("Creating Savefile (Expected At): " + file, LogLevel.Debug);

            IsSaving = true;
            TicksWithEvents = Environment.TickCount;

            LoadingScreen.CacheScreenBuffer();
            Multiplayer.BroadcastEventRaised(new API.SavingEventArgs());
            ModAPI.RaiseSaving(new API.SavingEventArgs());

            Ticks = Environment.TickCount;
            SaveEnumerator = QuickSaveEnumerator.Save(savefileName);

            return true;
        }

        /// <summary>
        /// SMAPI Android doesn't use the API, but instead hooked into this function.
        /// So it still has to exist for that to work, even though QS doesn't use it
        /// </summary>
        [Obsolete("Please use the IQuickSaveAPI instead")]
        private static void TryLoad()
        {
            Game1.activeClickableMenu = null;
            TryLoad(true, QuickSaveEnumerator.QuicksaveFileName);
        }
        public static bool TryLoad(bool showRedMessage, string savefileName)
        {
            if (!CanSaveOrLoad())
                return false;

            OldSaveName = Game1.GetSaveGameName(false);
            OldUniqueGameId = Game1.uniqueIDForThisGame;

            string savefileFolder = SaveGame.FilterFileName(OldSaveName) + "_" + Game1.uniqueIDForThisGame;
            var file = Path.Combine(Program.GetSavesFolder(), savefileFolder, savefileName);

            if (!File.Exists(file)) {
                Monitor.Log("No Savefile at: " + file, LogLevel.Debug);
                return false;
            }

            Monitor.Log("Loading Savefile: " + file, LogLevel.Debug);

            IsLoading = true;
            TicksWithEvents = Environment.TickCount;

            LoadingScreen.CacheScreenBuffer();
            Multiplayer.BroadcastEventRaised(new LoadingEventArgs());
            ModAPI.RaiseLoading(new LoadingEventArgs());

            Ticks = Environment.TickCount;
            SaveGame.Load(file);

            return true;
        }

        private static void SavingComplete()
        {
            Monitor.Log("Save created in " + (Environment.TickCount - Ticks) + "ms", DebugLogLevel);

            ResetSleepingPositions();

            if (Game1.IsMasterGame && Game1.newDaySync.hasInstance() && !Game1.newDaySync.hasSaved())
                Game1.newDaySync.flagSaved();

            CheckPostSaveQuirks(out var extraData);
            Helper.Data.WriteSaveData<GameStateExtra>(SaveDataExtraManager.QuicksaveExtraName, null);

            IsSaving = false;
            Game1.game1.IsSaving = false;
            SaveEnumerator = null;
            LoadingScreen.ClearCache();

            Multiplayer.BroadcastEventRaised(new API.SavedEventArgs(extraData));
            ModAPI.RaiseSaved(new API.SavedEventArgs(extraData));

            string saveName = Game1.GetSaveGameName(false);
            string saveFolder = SaveGame.FilterFileName(saveName) + "_" + Game1.uniqueIDForThisGame;
            EmergencyMarker.Write(saveFolder, saveName, Game1.uniqueIDForThisGame, LastSaveFileName ?? QuickSaveEnumerator.QuicksaveFileName);
            LastPauseSaveSignature = $"{Game1.uniqueIDForThisGame}:{Game1.year}:{Game1.currentSeason}:{Game1.dayOfMonth}:{Game1.timeOfDay}:{Game1.currentLocation?.NameOrUniqueName}:{Game1.player.TilePoint.X},{Game1.player.TilePoint.Y}";
            LastPauseSaveTickMs = Environment.TickCount64;

            Monitor.Log("Saving finished in " + (Environment.TickCount - TicksWithEvents) + "ms", DebugLogLevel);

            if (ShowSavedHudToast)
            {
                ShowSavedHudToast = false;
                string savedLabel = Game1.content.LoadString("Strings\\StringsFromCSFiles:SaveGameMenu.cs.11378");
                Game1.addHUDMessage(new HUDMessage(savedLabel, HUDMessage.newQuest_type));
            }

            Game1.playSound("money");
        }

        public static void CheckPostSaveQuirks(out GameStateExtra? extraData)
        {
            extraData = Helper.Data.ReadSaveData<GameStateExtra>(SaveDataExtraManager.QuicksaveExtraName);

            if (extraData is null) {
                Monitor.Log("Quicksave didn't contain essential ExtraData after Saving", LogLevel.Error);
                return;
            }

            foreach (var farmerData in extraData.Farmers) {
                if (Game1.getFarmer(farmerData.Key) is not Farmer farmer)
                    continue;

                SaveDataExtraManager.ApplyFarmerMount(farmer, farmerData.Value.Mount);
            }
        }

        private static void LoadingComplete()
        {
            Monitor.Log("Savefile loaded in " + (Environment.TickCount - Ticks) + "ms", DebugLogLevel);

            Monitor.Log($"SaveName matches old = {Game1.GetSaveGameName(false) == OldSaveName}| Old: {OldSaveName} - New: {Game1.GetSaveGameName(false)}", DebugLogLevel);
            Monitor.Log($"UniqueId matches old = {Game1.uniqueIDForThisGame == OldUniqueGameId}| Old: {OldUniqueGameId} - New: {Game1.uniqueIDForThisGame}", DebugLogLevel);

            SaveDataExtraManager.LoadSaveDataExtras(out var extraData);
            IsLoading = false;
            if (!string.IsNullOrEmpty(PendingTitleLoadSaveName))
            {
                Game1.SetSaveName(PendingTitleLoadSaveName);
                PendingTitleLoadSaveName = null;
            }
            LoadingScreen.ClearCache();

            Multiplayer.BroadcastEventRaised(new LoadedEventArgs(extraData));
            ModAPI.RaiseLoaded(new LoadedEventArgs(extraData));
            Monitor.Log("Loading finished in " + (Environment.TickCount - TicksWithEvents) + "ms", DebugLogLevel);
            Game1.playSound("money");
        }

        #region "Keep Player Position After Save"
        private static Dictionary<long, object[]> PlayerSleepingPositons = new();
        public static void SavePlayerPositions()
        {
            foreach (var farmer in Game1.getOnlineFarmers()) {
                PlayerSleepingPositons[farmer.UniqueMultiplayerID] = new object[] {
                    farmer.lastSleepLocation.Value,
                    farmer.lastSleepPoint.Value,
                    farmer.sleptInTemporaryBed.Value
                };

                farmer.lastSleepLocation.Value = Game1.currentLocation.NameOrUniqueName;
                farmer.lastSleepPoint.Value = Game1.player.TilePoint;
                farmer.sleptInTemporaryBed.Value = true;
            }
        }
        private static void ResetSleepingPositions()
        {
            foreach (var farmer in Game1.getOnlineFarmers()) {
                if (!PlayerSleepingPositons.TryGetValue(farmer.UniqueMultiplayerID, out var data))
                    continue;
                farmer.lastSleepLocation.Value = (string)data[0];
                farmer.lastSleepPoint.Value = (Point)data[1];
                farmer.sleptInTemporaryBed.Value = (bool)data[2];
            }

            PlayerSleepingPositons = new();
        }
        #endregion

    }
}
