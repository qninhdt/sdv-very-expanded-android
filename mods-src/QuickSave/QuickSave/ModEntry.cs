using System;
using StardewModdingAPI;
using StardewValley;
using QuickSave.API;

namespace QuickSave
{

    public class ModEntry : Mod
    {
        public static ModConfig Config;

        public static Mod ModInstance;
        public static new IMonitor Monitor;
        public static new IModHelper Helper;
        public static new IManifest ModManifest;
        public static QuickSaveAPI ModAPI;

        public static LogLevel DebugLogLevel = LogLevel.Trace;

        public override void Entry(IModHelper helper)
        {
            I18n.Init(helper.Translation);
            Config = helper.ReadConfig<ModConfig>();

            ModInstance = this;
            Monitor = ModInstance.Monitor;
            Helper = ModInstance.Helper;
            ModManifest = ModInstance.ModManifest;

            Lib.Main.Initialize();
            API.GMCM.GenericModConfigMenuHandler.Initialize();
            Compatibility.CompatibilityHandler.Initialize();

#if DEBUG
            DebugLogLevel = LogLevel.Debug;
#endif
            //DebugLogLevel = Config.DebugLogging ? LogLevel.Debug : LogLevel.Trace;
        }

        public override object GetApi()
        {
            ModAPI ??= new QuickSaveAPI();
            return ModAPI;
        }
    }
}
