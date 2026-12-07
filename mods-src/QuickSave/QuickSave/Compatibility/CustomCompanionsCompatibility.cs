using QuickSave.API;
using StardewModdingAPI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal class CustomCompanionsCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "CustomCompanions";
        protected override string ModId => "PeacefulEnd.CustomCompanions";

        private IReflectedMethod? _refOnSaving;
        private IReflectedMethod? _refOnCustomLoad;

        public override void Initialize()
        {
            if(IsFixInstalled()) {
                Monitor.Log("You can remove the Custom Companions Fix mod as compatibility is now built into QuickSave directly.", LogLevel.Warn);
                return;
            }

            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for CustomCompanions OnSaving & OnCustomLoad");

            _refOnSaving = Helper.Reflection.GetMethod(mod, "OnSaving");
            _refOnCustomLoad = Helper.Reflection.GetMethod(mod, "OnCustomLoad");
        }

        //QuickSave had a separate mod for CustomCompanions for a while that imitated SaveAnywhere.
        public static bool IsFixInstalled()
            => Helper.ModRegistry.Get("Omegasis.SaveAnywhere")?.Manifest.EntryDll == "QuickSaveCCFix.dll";

        public override bool IsConfigActive()
            => Config.CustomCompanionsCompatibilityEnabled;

        public override void ForwardSaving(API.ISavingEventArgs e)
        {
            _refOnSaving?.Invoke(this, null);
        }
        public override void ForwardSavingExtraData(ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(API.ISavedEventArgs e)
        {
            _refOnCustomLoad?.Invoke(this, null);
        }
        public override void ForwardLoading(API.ILoadingEventArgs e)
        {
        }
        public override void ForwardLoaded(API.ILoadedEventArgs e)
        {
            _refOnCustomLoad?.Invoke(this, null);
        }
    }
}
