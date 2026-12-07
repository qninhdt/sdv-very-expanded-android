using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal class CompatibilityHandler
    {
        public static List<CompatibilityBase> Compatibilities = new() {
            new FishingTrawlerCompatibility(),
            new CustomCompanionsCompatibility(),
            new PersonalCombatDroneCompatibility(),
            new DeepWoodsCompatibility(),
            new SpaceCoreCompatibility(),
            new StardioCompatibility(),
            new LittleNpcsCompatibility(),
            new LoveOfCookingCompatibility(),
            new JunimaticCompatibility(),
            new CustomSpousePatioCompatibility(),
            new DeluxeJournalCompatibility(),
            new WeaponsOnDisplayCompatibility(),
            new StarControlCompatibility(),
            new BeePathsCompatibility()
        };
        public static void Initialize()
        {
            Helper.Events.GameLoop.GameLaunched += GameLoop_GameLaunched;
        }

        private static void GameLoop_GameLaunched(object? sender, StardewModdingAPI.Events.GameLaunchedEventArgs e)
        {
            foreach (var mod in Compatibilities)
                try {
                    if (mod.IsModLoaded())
                    mod.Initialize();
                } catch (Exception ex) {
                    Monitor.Log(ex.ToString(), StardewModdingAPI.LogLevel.Error);
                }

            ModAPI.SavingEvent += ModAPI_SavingEvent;
            ModAPI.SavingExtraDataEvent += ModAPI_SavingExtraDataEvent;
            ModAPI.SavedEvent += ModAPI_SavedEvent;
            ModAPI.LoadingEvent += ModAPI_LoadingEvent;
            ModAPI.LoadedEvent += ModAPI_LoadedEvent;
        }
        private static void ModAPI_SavingEvent(object sender, API.ISavingEventArgs e)
        {
            foreach (var mod in Compatibilities)
                try {
                    if (mod.IsModLoaded() && mod.IsConfigActive())
                        mod.ForwardSaving(e);
                } catch (Exception ex) {
                    Monitor.Log(ex.ToString(), StardewModdingAPI.LogLevel.Error);
                }

        }
        private static void ModAPI_SavingExtraDataEvent(object sender, API.ISavingExtraDataEventArgs e)
        {
            foreach (var mod in Compatibilities)
                try {
                    if (mod.IsModLoaded() && mod.IsConfigActive())
                        mod.ForwardSavingExtraData(e);
                } catch (Exception ex) {
                    Monitor.Log(ex.ToString(), StardewModdingAPI.LogLevel.Error);
                }
        }

        private static void ModAPI_SavedEvent(object sender, API.ISavedEventArgs e)
        {
            foreach (var mod in Compatibilities)
                try {
                    if (mod.IsModLoaded() && mod.IsConfigActive())
                        mod.ForwardSaved(e);
                } catch (Exception ex) {
                    Monitor.Log(ex.ToString(), StardewModdingAPI.LogLevel.Error);
                }
        }

        private static void ModAPI_LoadingEvent(object sender, API.ILoadingEventArgs e)
        {
            foreach (var mod in Compatibilities)
                try {
                    if (mod.IsModLoaded() && mod.IsConfigActive())
                        mod.ForwardLoading(e);
                } catch (Exception ex) {
                    Monitor.Log(ex.ToString(), StardewModdingAPI.LogLevel.Error);
                }
        }

        private static void ModAPI_LoadedEvent(object sender, API.ILoadedEventArgs e)
        {
            foreach (var mod in Compatibilities)
                try {
                    if (mod.IsModLoaded() && mod.IsConfigActive())
                        mod.ForwardLoaded(e);
                } catch (Exception ex) {
                    Monitor.Log(ex.ToString(), StardewModdingAPI.LogLevel.Error);
                }
        }
    }
}
