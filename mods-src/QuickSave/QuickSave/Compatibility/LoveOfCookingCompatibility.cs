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
    internal class LoveOfCookingCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "LoveOfCooking";
        protected override string ModId => "blueberry.LoveOfCooking";

        private IReflectedMethod? _refGameLoop_Saving;

        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for LoveOfCooking GameLoop_Saving");

            _refGameLoop_Saving = Helper.Reflection.GetMethod(mod, "GameLoop_Saving");
        }

        public override bool IsConfigActive()
            => Config.LoveOfCookingCompatibilityEnabled;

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
        }
        public override void ForwardLoaded(ILoadedEventArgs e)
        {
        }
    }
}
