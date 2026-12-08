#if SMAPI_FOR_ANDROID
using System;
using System.Globalization;
using StardewModdingAPI.Framework.Commands;
using StardewModdingAPI.Mobile.Optimizer;
using StardewValley;
using StardewValley.Mobile;

namespace StardewModdingAPI.Mobile.Commands;

/// <summary>
/// Android diagnostic console command to run opt-in in-game performance profiling and deterministic zoom/warp scenarios.
/// Usage:
///   perf_profile [seconds] [label]          - profile live frames (default 5s)
///   perf_profile pinch [seconds] [label]    - profile while simulating continuous pinch-zoom
///   perf_profile zoom &lt;level&gt;               - set zoom level immediately (e.g., 0.67, 1.0, 2.0)
///   perf_profile warp &lt;location&gt; &lt;x&gt; &lt;y&gt;    - warp farmer to location for profiling
/// </summary>
internal sealed class PerfProfileCommand : IInternalCommand
{
    public string Name { get; } = "perf_profile";

    public string Description { get; } =
        "Runs an opt-in in-game frame/render/GC/mod micro-profiler.\n" +
        "Usage: perf_profile [seconds] [label] | perf_profile pinch [seconds] [label] | perf_profile zoom <level> | perf_profile warp <loc> <x> <y>";

    public void HandleCommand(string[] args, IMonitor monitor)
    {
        if (args.Length >= 2 && args[0].Equals("zoom", StringComparison.OrdinalIgnoreCase))
        {
            if (float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                z = Math.Clamp(z, PinchZoom.Instance.MinZoom, 4.0f);
                PinchZoom.Instance.SetZoomLevel(z);
                if (Game1.options != null)
                {
                    Game1.options.desiredBaseZoomLevel = z;
                    Game1.options.baseZoomLevel = z;
                }
                Game1.game1?.refreshWindowSettings();
                monitor.Log($"[PerfProfiler] Zoom set to {z:F3} (screen={Game1.game1?.screen?.Width}x{Game1.game1?.screen?.Height})", LogLevel.Info);
            }
            return;
        }

        if (args.Length >= 2 && args[0].Equals("load", StringComparison.OrdinalIgnoreCase))
        {
            string saveName = args[1];
            StardewValley.Menus.TitleMenu.subMenu = null;
            SaveGame.Load(saveName);
            Game1.exitActiveMenu();
            monitor.Log($"[PerfProfiler] Loading save '{saveName}'...", LogLevel.Info);
            return;
        }

        if (args.Length >= 4 && args[0].Equals("warp", StringComparison.OrdinalIgnoreCase))
        {
            string loc = args[1];
            if (int.TryParse(args[2], out int tx) && int.TryParse(args[3], out int ty))
            {
                Game1.warpFarmer(loc, tx, ty, false);
                monitor.Log($"[PerfProfiler] Warping to {loc} ({tx},{ty})", LogLevel.Info);
            }
            return;
        }

        bool pinch = false;
        int offset = 0;
        if (args.Length >= 1 && args[0].Equals("pinch", StringComparison.OrdinalIgnoreCase))
        {
            pinch = true;
            offset = 1;
        }

        double seconds = 5.0;
        if (args.Length > offset && double.TryParse(args[offset], NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
        {
            seconds = Math.Clamp(parsed, 1.0, 30.0);
            offset++;
        }

        string label = args.Length > offset ? string.Join("_", args[offset..]) : (pinch ? "pinch_zoom" : "in_game");
        InGamePerfProfiler.Start(seconds, label, monitor, simulatePinch: pinch);
    }
}
#endif
