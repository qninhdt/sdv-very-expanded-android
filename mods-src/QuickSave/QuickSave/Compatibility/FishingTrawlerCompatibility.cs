using StardewModdingAPI;
using System;
using System.Reflection;

using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal class FishingTrawlerCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "FishingTrawler";
        protected override string ModId => "PeacefulEnd.FishingTrawler.NewHorizons";

        private IReflectedMethod? _refOnDayEnding;
        private IReflectedMethod? _refOnDayStarted;

        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for FishingTrawler OnDayEnding & OnDayStarted");

            _refOnDayEnding = Helper.Reflection.GetMethod(mod, "OnDayEnding");
            _refOnDayStarted = Helper.Reflection.GetMethod(mod, "OnDayStarted");
        }

        public override bool IsConfigActive()
            => Config.FishingTrawlerCompatibilityEnabled;

        public override void ForwardSaving(API.ISavingEventArgs e)
        {
            _refOnDayEnding?.Invoke(this, null);
        }
        public override void ForwardSavingExtraData(API.ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(API.ISavedEventArgs e)
        {
            _refOnDayStarted?.Invoke(this, null);
        }
        public override void ForwardLoading(API.ILoadingEventArgs e)
        {
        }
        public override void ForwardLoaded(API.ILoadedEventArgs e)
        {
        }
    }
}
