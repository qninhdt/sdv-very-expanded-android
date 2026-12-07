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
    internal class JunimaticCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "Junimatic";
        protected override string ModId => "NermNermNerm.Junimatic";

        private IReflectedMethod? _refDayEndingChildsplay;
        private IReflectedMethod? _refDayStartedWorkFinder;
        private IReflectedMethod? _refDayEndingWorkFinder;

        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for Junimatic Childsplay->GameLoop_DayEnding & WorkFinder->GameLoop_DayStarted / GameLoop_DayEnding");

            var childsplay = Helper.Reflection.GetField<object>(mod, "childsplay")?.GetValue();

            if (childsplay is null)
                Monitor.Log("Failed getting Junimatic childsplay field");
            else
                _refDayEndingChildsplay = Helper.Reflection.GetMethod(childsplay, "GameLoop_DayEnding");

            var workFinder = Helper.Reflection.GetField<object>(mod, "workFinder")?.GetValue();
            if (workFinder is null)
                Monitor.Log("Failed getting Junimatic workFinder field");
            else {
                _refDayStartedWorkFinder = Helper.Reflection.GetMethod(workFinder, "GameLoop_DayStarted");
                _refDayEndingWorkFinder = Helper.Reflection.GetMethod(workFinder, "GameLoop_DayEnding");
            }
                
        }

        public override bool IsConfigActive()
            => Config.JunimaticCompatibilityEnabled;

        public override void ForwardSaving(ISavingEventArgs e)
        {
            _refDayEndingChildsplay?.Invoke(this, null);
            _refDayEndingWorkFinder?.Invoke(this, null);
        }
        public override void ForwardSavingExtraData(ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(ISavedEventArgs e)
        {
            _refDayStartedWorkFinder?.Invoke(this, null);
        }
        public override void ForwardLoading(ILoadingEventArgs e)
        {
        }
        public override void ForwardLoaded(ILoadedEventArgs e)
        {
        }
    }
}
