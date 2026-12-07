using Netcode;
using QuickSave.Lib.SaveDataExtras;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Locations;
using StardewValley.Menus;
using StardewValley.Network;
using StardewValley.SaveSerialization;
using StardewValley.Util;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using static QuickSave.ModEntry;

namespace QuickSave.Lib
{
    internal class QuickSaveEnumerator
    {
        public const string QuicksaveFileName = "Quicksave";
        public static string GetSaveInfoName(string saveFileName) => $"{saveFileName}_SaveGameInfo";

        public static void SaveSynchronously(string savefileName)
        {
            SaveGame.IsProcessing = true;
            try
            {
                Main.SavePlayerPositions();
                var extraData = SaveDataExtraManager.CreateSaveDataExtras();
                ModAPI.RaiseSavingExtraData(new API.SavingExtraDataEventArgs(extraData));
                Helper.Data.WriteSaveData(SaveDataExtraManager.QuicksaveExtraName, extraData);

                var prevCulture = Thread.CurrentThread.CurrentCulture;
                try
                {
                    Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                    IEnumerator<int> loader = GetEnumerator(savefileName);
                    while (loader.MoveNext() && loader.Current < 100)
                    {
                    }
                }
                finally
                {
                    Thread.CurrentThread.CurrentCulture = prevCulture;
                }
            }
            finally
            {
                SaveGame.IsProcessing = false;
            }
        }

        public static IEnumerator<int> Save(string savefileName)
        {
            SaveGame.IsProcessing = true;

            Main.SavePlayerPositions();
            var extraData = SaveDataExtraManager.CreateSaveDataExtras();
            ModAPI.RaiseSavingExtraData(new API.SavingExtraDataEventArgs(extraData));
            Helper.Data.WriteSaveData(SaveDataExtraManager.QuicksaveExtraName, extraData);

            if (LocalMultiplayer.IsLocalMultiplayer()) {
                IEnumerator<int> save = GetEnumerator(savefileName);
                while (save.MoveNext()) {
                    yield return save.Current;
                }
                yield return 100;
                yield break;
            }

            yield return 1;

            IEnumerator<int> loader = GetEnumerator(savefileName);
            Task saveTask = new Task(delegate {
                Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                if (loader != null) {
                    while (loader.MoveNext() && loader.Current < 100) {
                    }
                }
            });

            saveTask.Start();
            while (!saveTask.IsCanceled && !saveTask.IsCompleted && !saveTask.IsFaulted) {
                yield return 1;
            }
            SaveGame.IsProcessing = false;
            if (saveTask.IsFaulted) {
                Exception e = saveTask.Exception!.GetBaseException();
                ModEntry.Monitor.Log("saveTask failed with an exception:" + e.Message, LogLevel.Warn);
                if (!(e is TaskCanceledException)) {
                    throw e;
                }
                Game1.ExitToTitle();
            } else {
                ModEntry.Monitor.Log("saveTask completed successfully");
                yield return 100;
            }
        }

        private static IEnumerator<int> GetEnumerator(string savefileName)
        {
            if (SaveGame.CancelToTitle) {
                throw new TaskCanceledException();
            }
            yield return 1;
            //== No point in removing the trinket efffects ==
            //foreach (Farmer allFarmer in Game1.getAllFarmers()) {
            //    allFarmer.UnapplyAllTrinketEffects();
            //}
            Game1.player.gameVersion = Game1.version;
            Game1.player.gameVersionLabel = Game1.versionLabel;
            foreach (GameLocation location in Game1.locations) {
                location.cleanupBeforeSave();
            }
            Game1.player.team.globalInventories.RemoveWhere((KeyValuePair<string, Inventory> p) => !p.Value.HasAny());
            SaveGame saveData = new SaveGame {
                player = Game1.player,
                farmhands = new List<Farmer>(Game1.netWorldState.Value.farmhandData.Values),
                locations = new List<GameLocation>(Game1.locations),
                currentSeason = Game1.currentSeason,
                samBandName = Game1.samBandName,
                broadcastedMail = new HashSet<string>(Game1.player.team.broadcastedMail),
                constructedBuildings = new HashSet<string>(Game1.player.team.constructedBuildings),
                bannedUsers = Game1.bannedUsers.ToSaveableArray(),
                skullCavesDifficulty = Game1.netWorldState.Value.SkullCavesDifficulty,
                minesDifficulty = Game1.netWorldState.Value.MinesDifficulty,
                visitsUntilY1Guarantee = Game1.netWorldState.Value.VisitsUntilY1Guarantee,
                shuffleMineChests = Game1.netWorldState.Value.ShuffleMineChests,
                elliottBookName = Game1.elliottBookName,
                dayOfMonth = Game1.dayOfMonth,
                year = Game1.year,
                dailyLuck = Game1.player.team.sharedDailyLuck.Value,
                isRaining = Game1.isRaining,
                isLightning = Game1.isLightning,
                isSnowing = Game1.isSnowing,
                isDebrisWeather = Game1.isDebrisWeather,
                shouldSpawnMonsters = Game1.spawnMonstersAtNight,
                specialOrders = Game1.player.team.specialOrders.ToList(),
                availableSpecialOrders = Game1.player.team.availableSpecialOrders.ToList(),
                completedSpecialOrders = Game1.player.team.completedSpecialOrders.ToList(),
                collectedNutTracker = Game1.player.team.collectedNutTracker.ToList(),
                acceptedSpecialOrderTypes = Game1.player.team.acceptedSpecialOrderTypes.ToList(),
                returnedDonations = Game1.player.team.returnedDonations.ToList(),
                weddingToday = Game1.weddingToday,
                weddingsToday = Game1.weddingsToday.ToList(),
                shippingBin = Game1.getFarm().getShippingBin(Game1.player).ToArray(),
                globalInventories = DictionarySaver<string, Item[]>.ArrayFrom(Game1.player.team.globalInventories.FieldDict, (NetRef<Inventory> value) => value.Value.ToArray()),
                whichFarm = Game1.GetFarmTypeID(),
                junimoKartLeaderboards = Game1.player.team.junimoKartScores,
                lastAppliedSaveFix = (int)Game1.lastAppliedSaveFix,
                locationWeather = SerializableDictionary<string, LocationWeather>.BuildFrom(Game1.netWorldState.Value.LocationWeather.FieldDict, (NetRef<LocationWeather> value) => value.Value),
                builders = DictionarySaver<string, BuilderData>.ArrayFrom(Game1.netWorldState.Value.Builders.FieldDict, (NetRef<BuilderData> value) => value.Value),
                cellarAssignments = DictionarySaver<int, long>.ArrayFrom(Game1.player.team.cellarAssignments.FieldDict, (NetLong value) => value.Value),
                uniqueIDForThisGame = Game1.uniqueIDForThisGame,
                musicVolume = Game1.options.musicVolumeLevel,
                soundVolume = Game1.options.soundVolumeLevel,
                mine_lowestLevelReached = Game1.netWorldState.Value.LowestMineLevel,
                mine_lowestLevelReachedForOrder = Game1.netWorldState.Value.LowestMineLevelForOrder,
                currentGemBirdIndex = Game1.currentGemBirdIndex,
                mine_permanentMineChanges = MineShaft.permanentMineChanges.ToSaveableArray(),
                dishOfTheDay = Game1.dishOfTheDay,
                latestID = (long)Game1.Multiplayer.latestID,
                highestPlayerLimit = Game1.netWorldState.Value.HighestPlayerLimit,
                options = Game1.options,
                splitscreenOptions = Game1.splitscreenOptions.ToSaveableArray(),
                CustomData = Game1.CustomData,
                worldStateIDs = Game1.worldStateIDs,
                weatherForTomorrow = Game1.weatherForTomorrow,
                goldenWalnuts = Game1.netWorldState.Value.GoldenWalnuts,
                goldenWalnutsFound = Game1.netWorldState.Value.GoldenWalnutsFound,
                miniShippingBinsObtained = Game1.netWorldState.Value.MiniShippingBinsObtained,
                goldenCoconutCracked = Game1.netWorldState.Value.GoldenCoconutCracked,
                parrotPlatformsUnlocked = Game1.netWorldState.Value.ParrotPlatformsUnlocked,
                farmPerfect = Game1.player.team.farmPerfect.Value,
                lostBooksFound = Game1.netWorldState.Value.LostBooksFound,
                foundBuriedNuts = Game1.netWorldState.Value.FoundBuriedNuts.ToList(),
                checkedGarbage = Game1.netWorldState.Value.CheckedGarbage.ToList(),
                mineShrineActivated = Game1.player.team.mineShrineActivated.Value,
                skullShrineActivated = Game1.player.team.skullShrineActivated.Value,
                timesFedRaccoons = Game1.netWorldState.Value.TimesFedRaccoons,
                treasureTotemsUsed = Game1.netWorldState.Value.TreasureTotemsUsed,
                perfectionWaivers = Game1.netWorldState.Value.PerfectionWaivers,
                seasonOfCurrentRaccoonBundle = Game1.netWorldState.Value.SeasonOfCurrentRacconBundle,
                raccoonBundles = Game1.netWorldState.Value.raccoonBundles.ToArray(),
                activatedGoldenParrot = Game1.netWorldState.Value.ActivatedGoldenParrot,
                daysPlayedWhenLastRaccoonBundleWasFinished = Game1.netWorldState.Value.DaysPlayedWhenLastRaccoonBundleWasFinished,
                gameVersion = Game1.version,
                gameVersionLabel = Game1.versionLabel,
                limitedNutDrops = DictionarySaver<string, int>.ArrayFrom(Game1.player.team.limitedNutDrops.FieldDict, (NetInt value) => value.Value),
                bundleData = Game1.netWorldState.Value.BundleData.ToSaveableArray(),
                moveBuildingPermissionMode = (int)Game1.player.team.farmhandsCanMoveBuildings.Value,
                useLegacyRandom = Game1.player.team.useLegacyRandom.Value,

                // == Internal & Irrelevant ==
                allowChatCheats = ChatCommands.AllowCheats,
                //hasDedicatedHost = Game1.player.team.hasDedicatedHost.Value,
                hasApplied1_3_UpdateChanges = true,
                hasApplied1_4_UpdateChanges = true,
                //hasApplied1_3_UpdateChanges = Game1.hasApplied1_3_UpdateChanges,
                //hasApplied1_4_UpdateChanges = Game1.hasApplied1_4_UpdateChanges,

                farmerFriendships = DictionarySaver<FarmerPair, Friendship>.ArrayFrom(Game1.player.team.friendshipData.FieldDict, (NetRef<Friendship> value) => value.Value)
            };

            string finalDataName = SaveGame.FilterFileName(Game1.GetSaveGameName()) + "_" + Game1.uniqueIDForThisGame;
            string saveDirPath = Path.Combine(Program.GetSavesFolder(), finalDataName + Path.DirectorySeparatorChar);

            // == Changed Path to QuickSave ==
            //string finalFarmerPath = Path.Combine(saveDirPath, "SaveGameInfo");
            //string finalDataPath = Path.Combine(saveDirPath, finalDataName);
            string finalFarmerPath = Path.Combine(saveDirPath, GetSaveInfoName(savefileName));
            string finalDataPath = Path.Combine(saveDirPath, savefileName);

            string tempFarmerPath = finalFarmerPath + "_STARDEWVALLEYSAVETMP";
            string tempDataPath = finalDataPath + "_STARDEWVALLEYSAVETMP";

            Directory.CreateDirectory(saveDirPath);
            Stream fstream = null;
            try {
                fstream = File.Open(tempDataPath, FileMode.Create);
            } catch (IOException ex) {
                if (fstream != null) {
                    fstream.Close();
                    fstream.Dispose();
                }
                Game1.gameMode = 9;
                Game1.debugOutput = Game1.parseText(ex.Message);
                yield break;
            }
            MemoryStream mstream1 = new MemoryStream(1024);
            new MemoryStream(1024);
            if (SaveGame.CancelToTitle) {
                throw new TaskCanceledException();
            }
            yield return 2;
            XmlWriterSettings settings = new XmlWriterSettings {
                CloseOutput = false
            };
            //== Internal & Irrelevant ==
            //Game1.log.Verbose("Saving without compression...");
            XmlWriter writer = XmlWriter.Create(mstream1, settings);
            writer.WriteStartDocument();
            SaveSerializer.GetSerializer(typeof(SaveGame)).Serialize(writer, saveData);
            writer.WriteEndDocument();
            writer.Flush();
            writer.Close();
            mstream1.Close();
            byte[] buffer1 = mstream1.ToArray();
            if (SaveGame.CancelToTitle) {
                throw new TaskCanceledException();
            }
            yield return 2;
            fstream.Write(buffer1, 0, buffer1.Length);
            fstream.Close();
            Game1.player.saveTime = (int)(DateTime.UtcNow - new DateTime(2012, 6, 22)).TotalMinutes;
            try {
                fstream = File.Open(tempFarmerPath, FileMode.Create);
            } catch (IOException ex2) {
                fstream?.Close();
                Game1.gameMode = 9;
                Game1.debugOutput = Game1.parseText(ex2.Message);
                yield break;
            }
            Stream stream2 = fstream;
            settings = new XmlWriterSettings {
                CloseOutput = false
            };
            writer = XmlWriter.Create(stream2, settings);
            writer.WriteStartDocument();
            SaveSerializer.GetSerializer(typeof(Farmer)).Serialize(writer, Game1.player);
            writer.WriteEndDocument();
            writer.Flush();
            fstream.Close();
            if (SaveGame.CancelToTitle) {
                throw new TaskCanceledException();
            }
            yield return 2;
            string oldDataPath = finalDataPath + "_old";
            string oldFarmerPath = finalFarmerPath + "_old";
            try {
                //== Using File.Move directly as suggested by MoveFileWithOverwrite docs ==
                File.Move(finalDataPath, oldDataPath, overwrite: true);
                File.Move(finalFarmerPath, oldFarmerPath, overwrite: true);
                //LegacyShims.MoveFileWithOverwrite(finalDataPath, oldDataPath);
                //LegacyShims.MoveFileWithOverwrite(finalFarmerPath, oldFarmerPath);
            } catch {
            }
            File.Move(tempDataPath, finalDataPath, overwrite: true);
            File.Move(tempFarmerPath, finalFarmerPath, overwrite: true);
            //== Using File.Move directly as suggested by MoveFileWithOverwrite docs ==
            //LegacyShims.MoveFileWithOverwrite(tempDataPath, finalDataPath);
            //LegacyShims.MoveFileWithOverwrite(tempFarmerPath, finalFarmerPath);

            //== No point in removing the trinket efffects ==
            //foreach (Farmer allFarmer2 in Game1.getAllFarmers()) {
            //    allFarmer2.resetAllTrinketEffects();
            //}
            Game1.player.sleptInTemporaryBed.Value = false;
            if (SaveGame.CancelToTitle) {
                throw new TaskCanceledException();
            }
            yield return 100;
        }
    }
}
