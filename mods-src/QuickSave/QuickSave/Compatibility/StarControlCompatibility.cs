using QuickSave.API;
using StardewModdingAPI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal class StarControlCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "StarControl";
        protected override string ModId => "focustense.StarControl";

        private IReflectedMethod? _refSaved;
        private IReflectedMethod? _refLoaded;

       public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for StarControl ConfigurationViewModel_Saved");

            _refSaved = Helper.Reflection.GetMethod(mod, "ConfigurationViewModel_Saved");
            _refLoaded = Helper.Reflection.GetMethod(mod, "GameLoop_SaveLoaded");
        }

        public override bool IsConfigActive()
            => Config.StarControlCompatibilityEnabled;

        public override void ForwardSaving(ISavingEventArgs e)
        {
        }
        public override void ForwardSavingExtraData(ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(ISavedEventArgs e)
        {
            _refSaved?.Invoke(this, null);
        }
        public override void ForwardLoading(ILoadingEventArgs e)
        {
        }
        public override void ForwardLoaded(ILoadedEventArgs e)
        {
            //StarControl retains the old Game1.player reference in its PerScreen fields that we need to reset
            var mod = GetMod();

            var menuController = Helper.Reflection.GetField<object>(mod, "menuController").GetValue();
            var menuControllerReset = menuController.GetType().GetMethod("ResetAllScreens", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            menuControllerReset.Invoke(menuController, null);

            var modMenu = Helper.Reflection.GetField<object>(mod, "modMenu").GetValue();
            var modMenuReset = modMenu.GetType().GetMethod("ResetAllScreens", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            modMenuReset.Invoke(modMenu, null);

            var remappingController = Helper.Reflection.GetField<object>(mod, "remappingController").GetValue();
            var remappingControllerReset = remappingController.GetType().GetMethod("ResetAllScreens", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            remappingControllerReset.Invoke(remappingController, null);

            _refLoaded?.Invoke(this, null);
        }
    }
}
