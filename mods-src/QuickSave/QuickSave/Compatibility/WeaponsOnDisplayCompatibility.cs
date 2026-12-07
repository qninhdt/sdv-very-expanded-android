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
    internal class WeaponsOnDisplayCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "WeaponsOnDisplay";
        protected override string ModId => "com.anthonyhilyard.WeaponsOnDisplay";

        private IReflectedMethod? _refSaving;
        private IReflectedMethod? _refSaved;
        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for WeaponsOnDisplay makePlaceholderObjects & restorePlaceholderObjects");

            _refSaving = Helper.Reflection.GetMethod(mod, "makePlaceholderObjects");
            _refSaved = Helper.Reflection.GetMethod(mod, "restorePlaceholderObjects");
        }

        public override bool IsConfigActive()
            => Config.WeaponsOnDisplayCompatibilityEnabled;

        public override void ForwardSaving(ISavingEventArgs e)
        {
            _refSaving?.Invoke();
        }
        public override void ForwardSavingExtraData(ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(ISavedEventArgs e)
        {
            _refSaved?.Invoke();
        }
        public override void ForwardLoading(ILoadingEventArgs e)
        {
        }
        public override void ForwardLoaded(ILoadedEventArgs e)
        {
        }
    }
}
