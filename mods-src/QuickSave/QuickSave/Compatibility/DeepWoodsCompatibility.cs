using StardewModdingAPI;
using StardewValley;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal class DeepWoodsCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "DeepWoodsMod";
        protected override string ModId => "maxmakesmods.deepwoodsmod";

        private IReflectedMethod? _refCleanupBeforeSave;
        private IReflectedMethod? _refRestoreAfterSave;
        private IReflectedMethod? _refInitAfterLoad;
        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for DeepWoods CleanupBeforeSave & RestoreAfterSave & InitAfterLoad");

            _refCleanupBeforeSave = Helper.Reflection.GetMethod(mod, "CleanupBeforeSave");
            _refRestoreAfterSave = Helper.Reflection.GetMethod(mod, "RestoreAfterSave");
            _refInitAfterLoad = Helper.Reflection.GetMethod(mod, "InitAfterLoad");
        }

        public override bool IsConfigActive()
            => Config.DeepWoodsCompatibilityEnabled;

        public override void ForwardSaving(API.ISavingEventArgs e)
        {
            _refCleanupBeforeSave?.Invoke();
        }
        public override void ForwardSavingExtraData(API.ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(API.ISavedEventArgs e)
        {
            _refRestoreAfterSave?.Invoke();
        }
        public override void ForwardLoading(API.ILoadingEventArgs e)
        {
        }
        public override void ForwardLoaded(API.ILoadedEventArgs e)
        {
            _refInitAfterLoad?.Invoke();
        }

        public bool IsPlayerInDeepWoods()
        {
            return Game1.currentLocation.GetType().Assembly.GetName().Name == AssemblyName;
        }
    }
}
