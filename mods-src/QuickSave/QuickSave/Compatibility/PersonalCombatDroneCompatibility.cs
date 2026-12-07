using QuickSave.Lib.SaveDataExtras;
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
    internal class PersonalCombatDroneCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "CombatDrone";
        protected override string ModId => "prism99.cambam.MURDERDRONE.redux";

        private IReflectedMethod? _refGameLoop_Saving;
        private IReflectedMethod? _refGameLoop_DayStarted;
        private IReflectedMethod? _refRemoveAllDrones;

        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for PersonalCombatDrone GameLoop_Saving & GameLoop_DayStarted & RemoveAllDrones");

            _refGameLoop_Saving = Helper.Reflection.GetMethod(mod, "GameLoop_Saving");
            _refGameLoop_DayStarted = Helper.Reflection.GetMethod(mod, "GameLoop_DayStarted");
            _refRemoveAllDrones = Helper.Reflection.GetMethod(mod, "RemoveAllDrones");
        }

        public override bool IsConfigActive()
            => Config.CombatDroneCompatibilityEnabled;

        public override void ForwardSaving(API.ISavingEventArgs e)
        {
            _refGameLoop_Saving?.Invoke(this, null);

            //PersonalCombatDrone is calling ForEachLocation without includedGenerated, so it can crash when quicksaving in eg. the mines
            foreach (var farmer in Game1.getOnlineFarmers())
                _refRemoveAllDrones?.Invoke(farmer.currentLocation);
        }
        public override void ForwardSavingExtraData(API.ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(API.ISavedEventArgs e)
        {
            _refGameLoop_DayStarted?.Invoke(this, null);
        }
        public override void ForwardLoading(API.ILoadingEventArgs e)
        {
        }
        public override void ForwardLoaded(API.ILoadedEventArgs e)
        {
        }
    }
}
