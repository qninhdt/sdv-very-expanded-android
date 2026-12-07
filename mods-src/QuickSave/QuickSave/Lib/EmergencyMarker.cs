using Newtonsoft.Json;
using StardewValley;
using System;
using System.IO;
using static QuickSave.ModEntry;

namespace QuickSave.Lib
{
    internal sealed class EmergencyMarkerData
    {
        public string SaveFolder { get; set; } = string.Empty;
        public string SaveName { get; set; } = string.Empty;
        public ulong UniqueGameId { get; set; }
        public string QuickSaveFile { get; set; } = QuickSaveEnumerator.QuicksaveFileName;
        public DateTime SavedAtUtc { get; set; }
        public int DayOfMonth { get; set; }
        public string Season { get; set; } = string.Empty;
        public int Year { get; set; }
        public int TimeOfDay { get; set; }
        public string LocationName { get; set; } = string.Empty;
    }

    internal static class EmergencyMarker
    {
        private const string MarkerFileName = "QUICKSAVE_EMERGENCY";

        public static string MarkerPath => Path.Combine(Program.GetSavesFolder(), MarkerFileName);

        public static void Write(string saveFolder, string saveName, ulong uniqueGameId, string quickSaveFile)
        {
            try
            {
                var data = new EmergencyMarkerData
                {
                    SaveFolder = saveFolder,
                    SaveName = saveName,
                    UniqueGameId = uniqueGameId,
                    QuickSaveFile = quickSaveFile,
                    SavedAtUtc = DateTime.UtcNow,
                    DayOfMonth = Game1.dayOfMonth,
                    Season = Game1.currentSeason ?? string.Empty,
                    Year = Game1.year,
                    TimeOfDay = Game1.timeOfDay,
                    LocationName = Game1.currentLocation?.NameOrUniqueName ?? string.Empty,
                };

                string markerPath = MarkerPath;
                string tmpPath = markerPath + ".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
                File.WriteAllText(tmpPath, JsonConvert.SerializeObject(data));
                File.Move(tmpPath, markerPath, overwrite: true);
                Monitor.Log($"Emergency backup marker written: {saveFolder} ({data.Season} {data.DayOfMonth} Y{data.Year} {data.TimeOfDay} @ {data.LocationName})", StardewModdingAPI.LogLevel.Trace);
            }
            catch (Exception ex)
            {
                Monitor.Log($"Failed to write emergency backup marker: {ex.Message}", StardewModdingAPI.LogLevel.Warn);
            }
        }

        public static EmergencyMarkerData? TryReadValid()
        {
            try
            {
                string markerPath = MarkerPath;
                if (!File.Exists(markerPath))
                    return null;

                var data = JsonConvert.DeserializeObject<EmergencyMarkerData>(File.ReadAllText(markerPath));
                if (data is null || string.IsNullOrWhiteSpace(data.SaveFolder) || string.IsNullOrWhiteSpace(data.QuickSaveFile))
                    return null;

                string savesRoot = Program.GetSavesFolder();
                string quickSavePath = Path.Combine(savesRoot, data.SaveFolder, data.QuickSaveFile);
                if (!File.Exists(quickSavePath))
                {
                    Monitor.Log($"Emergency marker points to missing file '{quickSavePath}'; clearing.", StardewModdingAPI.LogLevel.Trace);
                    Clear(deleteQuickSaveFile: false);
                    return null;
                }

                // Ensure the quick save is at least as new as the regular morning save so an older
                // backup is never offered after the player already slept through a day normally.
                string regularSavePath = Path.Combine(savesRoot, data.SaveFolder, data.SaveFolder);
                if (File.Exists(regularSavePath))
                {
                    DateTime regularWrite = File.GetLastWriteTimeUtc(regularSavePath);
                    DateTime quickWrite = File.GetLastWriteTimeUtc(quickSavePath);
                    if (regularWrite > quickWrite.AddSeconds(2))
                    {
                        Monitor.Log($"Regular save '{data.SaveFolder}' is newer than quick save; clearing stale emergency marker.", StardewModdingAPI.LogLevel.Trace);
                        Clear(deleteQuickSaveFile: false);
                        return null;
                    }
                }

                return data;
            }
            catch (Exception ex)
            {
                Monitor.Log($"Failed reading emergency backup marker: {ex.Message}", StardewModdingAPI.LogLevel.Warn);
                return null;
            }
        }

        public static void Clear(bool deleteQuickSaveFile = false, string? specificSaveFolder = null)
        {
            try
            {
                string? folderToClean = specificSaveFolder;
                string quickSaveFile = QuickSaveEnumerator.QuicksaveFileName;

                string markerPath = MarkerPath;
                if (File.Exists(markerPath))
                {
                    if (deleteQuickSaveFile && string.IsNullOrWhiteSpace(folderToClean))
                    {
                        try
                        {
                            var data = JsonConvert.DeserializeObject<EmergencyMarkerData>(File.ReadAllText(markerPath));
                            folderToClean = data?.SaveFolder;
                            if (!string.IsNullOrWhiteSpace(data?.QuickSaveFile))
                                quickSaveFile = data.QuickSaveFile;
                        }
                        catch
                        {
                        }
                    }

                    File.Delete(markerPath);
                }

                if (deleteQuickSaveFile && !string.IsNullOrWhiteSpace(folderToClean))
                {
                    string saveDir = Path.Combine(Program.GetSavesFolder(), folderToClean);
                    TryDelete(Path.Combine(saveDir, quickSaveFile));
                    TryDelete(Path.Combine(saveDir, QuickSaveEnumerator.GetSaveInfoName(quickSaveFile)));
                    TryDelete(Path.Combine(saveDir, quickSaveFile + "_old"));
                    TryDelete(Path.Combine(saveDir, QuickSaveEnumerator.GetSaveInfoName(quickSaveFile) + "_old"));
                }
            }
            catch (Exception ex)
            {
                Monitor.Log($"Failed clearing emergency backup marker: {ex.Message}", StardewModdingAPI.LogLevel.Warn);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
            }
        }
    }
}
