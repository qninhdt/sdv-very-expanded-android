using GenericModConfigMenu;
using QuickSave.Compatibility;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static QuickSave.ModEntry;


namespace QuickSave.API.GMCM
{
    public class GenericModConfigMenuHandler
    {

        public static void Initialize()
        {
            Helper.Events.GameLoop.GameLaunched += gameLaunched;
        }

        private static void gameLaunched(object? sender, GameLaunchedEventArgs e)
        {
            var configMenu = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
            if (configMenu is null)
                return;

            configMenu.Register(
                mod: ModManifest,
                reset: () => Config = new ModConfig(),
                save: () => {
                    Helper.WriteConfig(Config);
                    //DebugLogLevel = Config.DebugLogging ? LogLevel.Debug : LogLevel.Trace;
                }
            );

            configMenu.AddKeybind(
                mod: ModManifest,
                name: () => I18n.SaveButton(),
                getValue: () => Config.SaveButton,
                setValue: value => Config.SaveButton = value
             );

            configMenu.AddKeybind(
                mod: ModManifest,
                name: () => I18n.LoadButton(),
                getValue: () => Config.LoadButton,
                setValue: value => Config.LoadButton = value
             );

            configMenu.AddSectionTitle(ModManifest, () => "Compatibility Patches");

            if(new FishingTrawlerCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Fishing Trawler",
                getValue: () => Config.FishingTrawlerCompatibilityEnabled,
                setValue: value => Config.FishingTrawlerCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Fishing Trawler"
             );

            if (new CustomCompanionsCompatibility().IsModLoaded() && !CustomCompanionsCompatibility.IsFixInstalled())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Custom Companions",
                getValue: () => Config.CustomCompanionsCompatibilityEnabled,
                setValue: value => Config.CustomCompanionsCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Custom Companions"
             );

            if (new PersonalCombatDroneCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Personal Combat Drone",
                getValue: () => Config.CombatDroneCompatibilityEnabled,
                setValue: value => Config.CombatDroneCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Personal Combat Drone"
             );

            if (new DeepWoodsCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "DeepWoods",
                getValue: () => Config.DeepWoodsCompatibilityEnabled,
                setValue: value => Config.DeepWoodsCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for DeepWoods"
             );

            if (new SpaceCoreCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "SpaceCore",
                getValue: () => Config.SpaceCoreCompatibilityEnabled,
                setValue: value => Config.SpaceCoreCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for SpaceCore"
             );

            if (new StardioCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Stardio",
                getValue: () => Config.StardioCompatibilityEnabled,
                setValue: value => Config.StardioCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Stardio"
             );

            if (new LittleNpcsCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "LittleNpcs",
                getValue: () => Config.LittleNpcsCompatibilityEnabled,
                setValue: value => Config.LittleNpcsCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for LittleNpcs"
             );

            if (new LoveOfCookingCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "LoveOfCooking",
                getValue: () => Config.LoveOfCookingCompatibilityEnabled,
                setValue: value => Config.LoveOfCookingCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for LoveOfCooking"
             );

            if (new JunimaticCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Junimatic",
                getValue: () => Config.JunimaticCompatibilityEnabled,
                setValue: value => Config.JunimaticCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Junimatic"
             );

            if (new CustomSpousePatioCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Custom Spouse Patio",
                getValue: () => Config.CustomSpousePatioCompatibilityEnabled,
                setValue: value => Config.CustomSpousePatioCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Custom Spouse Patio"
             );

            if (new DeluxeJournalCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Deluxe Journal",
                getValue: () => Config.DeluxeJournalCompatibilityEnabled,
                setValue: value => Config.DeluxeJournalCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Deluxe Journal"
             );

            if (new WeaponsOnDisplayCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Weapons On Display",
                getValue: () => Config.WeaponsOnDisplayCompatibilityEnabled,
                setValue: value => Config.WeaponsOnDisplayCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Weapons on Display"
             );

            if (new StarControlCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Star Control",
                getValue: () => Config.StarControlCompatibilityEnabled,
                setValue: value => Config.StarControlCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Star Control"
             );

            if (new BeePathsCompatibility().IsModLoaded())
                configMenu.AddBoolOption(
                mod: ModManifest,
                name: () => "Bee Paths",
                getValue: () => Config.BeePathsCompatibilityEnabled,
                setValue: value => Config.BeePathsCompatibilityEnabled = value,
                tooltip: () => "Whether to enable the QS compatibility patches for Bee Paths"
             );
        }
    }
}
