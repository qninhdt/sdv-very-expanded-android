using QuickSave.Lib;
using StardewModdingAPI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using static QuickSave.ModEntry;

namespace QuickSave.API
{
    public class QuickSaveAPI : IQuickSaveAPI
    {
        public bool IsSaving => Lib.Main.IsSaving;
        public bool IsLoading => Lib.Main.IsLoading;

        public event IQuickSaveAPI.SavingDelegate? SavingEvent;
        public event IQuickSaveAPI.SavingExtraDataDelegate? SavingExtraDataEvent;
        public event IQuickSaveAPI.SavedDelegate? SavedEvent;
        public event IQuickSaveAPI.LoadingDelegate? LoadingEvent;
        public event IQuickSaveAPI.LoadedDelegate? LoadedEvent;

        public void RaiseSaving(ISavingEventArgs args) => RaiseSafely(SavingEvent, args);
        public void RaiseSavingExtraData(ISavingExtraDataEventArgs args) => RaiseSafely(SavingExtraDataEvent, args);
        public void RaiseSaved(ISavedEventArgs args) => RaiseSafely(SavedEvent, args);
        public void RaiseLoading(ILoadingEventArgs args) => RaiseSafely(LoadingEvent,  args);
        public void RaiseLoaded(ILoadedEventArgs args) => RaiseSafely(LoadedEvent,  args);

        private void RaiseSafely(Delegate? @event, object args)
        {
            var invocationList = @event?.GetInvocationList();
            if (invocationList is null)
                return;

            foreach (var eventListener in invocationList) {
                try {
                    eventListener.DynamicInvoke(this, args);

                } catch (Exception ex) {
                    Monitor.Log($"EventListener '{eventListener.Method.Name}' from '{eventListener.GetType().Assembly.GetName().Name}' failed in {@event!.GetType().Name}:\n {ex}", LogLevel.Error);

                }
            }
        }

        public bool TrySave(IManifest manifest, string? saveFileName = null)
        {
            saveFileName ??= QuickSaveEnumerator.QuicksaveFileName;

            Monitor.Log($"Mod {manifest?.UniqueID ?? ""} calling TrySave on saveFile: {saveFileName}");

            return Main.TrySave(false, saveFileName);
        }

        public bool TryLoad(IManifest manifest, string? saveFileName = null)
        {
            saveFileName ??= QuickSaveEnumerator.QuicksaveFileName;

            Monitor.Log($"Mod {manifest?.UniqueID ?? ""} calling TryLoad on saveFile: {saveFileName}");

            return Main.TryLoad(false, saveFileName);
        }
    }
}
