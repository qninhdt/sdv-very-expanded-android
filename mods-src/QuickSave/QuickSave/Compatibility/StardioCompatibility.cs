using StardewModdingAPI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal class StardioCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "Stardio";
        protected override string ModId => "Jok.Stardio";

        private IReflectedMethod? _refOnSaving;
        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for Stardio OnSaving");

            _refOnSaving = Helper.Reflection.GetMethod(mod, "OnSaving");
        }

        public override bool IsConfigActive()
            => Config.StardioCompatibilityEnabled;

        public override void ForwardSaving(API.ISavingEventArgs e)
        {
            _refOnSaving?.Invoke(this, null);
        }
        public override void ForwardSavingExtraData(API.ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(API.ISavedEventArgs e)
        {
        }
        public override void ForwardLoading(API.ILoadingEventArgs e)
        {
        }
        public override void ForwardLoaded(API.ILoadedEventArgs e)
        {
        }
    }
}
