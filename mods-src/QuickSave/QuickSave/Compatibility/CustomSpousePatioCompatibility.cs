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
    internal class CustomSpousePatioCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "CustomSpousePatioRedux";
        protected override string ModId => "aedenthorn.CustomSpousePatioRedux";

        private IReflectedMethod? _refGameLoop_Saving;
        private IReflectedMethod? _refGameLoop_ReturnedToTitle;
        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for CustomSpousePatio GameLoop_Saving & GameLoop_ReturnedToTitle");

            _refGameLoop_Saving = Helper.Reflection.GetMethod(mod, "GameLoop_Saving");
            _refGameLoop_ReturnedToTitle = Helper.Reflection.GetMethod(mod, "GameLoop_ReturnedToTitle");
        }

        public override bool IsConfigActive()
            => Config.CustomSpousePatioCompatibilityEnabled;

        public override void ForwardSaving(ISavingEventArgs e)
        {
            _refGameLoop_Saving?.Invoke(this, null);
        }
        public override void ForwardSavingExtraData(ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(ISavedEventArgs e)
        {
        }
        public override void ForwardLoading(ILoadingEventArgs e)
        {
            _refGameLoop_ReturnedToTitle?.Invoke(this, null);
        }
        public override void ForwardLoaded(ILoadedEventArgs e)
        {
        }
    }
}
