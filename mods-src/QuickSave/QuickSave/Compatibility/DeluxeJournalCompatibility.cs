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
    internal class DeluxeJournalCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "DeluxeJournal";
        protected override string ModId => "MolsonCAD.DeluxeJournal";

        private IReflectedMethod? _refOnSaving;
        private IReflectedMethod? _refTaskManagerOnSaving;
        private IReflectedMethod? _refOverlayManagerOnReturnToTitle;
        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for DeluxeJournal OnSaving & TaskManager->OnSaving / OnReturnToTitle");

            _refOnSaving = Helper.Reflection.GetMethod(mod, "OnSaving");

            var taskManager = mod.GetType().GetProperty("TaskManager")?.GetValue(mod);

            if (taskManager is null)
                Monitor.Log("Failed getting DeluxeJournal TaskManager instance", LogLevel.Warn);
            else
                _refTaskManagerOnSaving = Helper.Reflection.GetMethod(taskManager, "OnSaving");

            var overlayManager = mod.GetType().GetProperty("OverlayManager")?.GetValue(mod);

            if (overlayManager is null)
                Monitor.Log("Failed getting DeluxeJournal TaskManager instance", LogLevel.Warn);
            else
                _refOverlayManagerOnReturnToTitle = Helper.Reflection.GetMethod(overlayManager, "OnReturnToTitle");
        }

        public override bool IsConfigActive()
            => Config.DeluxeJournalCompatibilityEnabled;

        public override void ForwardSaving(ISavingEventArgs e)
        {
            _refTaskManagerOnSaving?.Invoke(this, null);
            _refOnSaving?.Invoke(this, null);
        }
        public override void ForwardSavingExtraData(ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(ISavedEventArgs e)
        {
        }
        public override void ForwardLoading(ILoadingEventArgs e)
        {
            _refOverlayManagerOnReturnToTitle?.Invoke(this, null);
        }
        public override void ForwardLoaded(ILoadedEventArgs e)
        {
        }
    }
}
