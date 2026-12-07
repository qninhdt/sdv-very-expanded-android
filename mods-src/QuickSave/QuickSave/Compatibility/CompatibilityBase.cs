using QuickSave.API;
using StardewModdingAPI;
using System;
using System.Reflection;
using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal abstract class CompatibilityBase
    {
        protected abstract string AssemblyName { get; }
        protected abstract string ModId { get; }
        private IModInfo? _modInfo;
        public IModInfo? ModInfo
        => _modInfo ?? (_modInfo = Helper.ModRegistry.Get(ModId));

        public abstract void Initialize();

        public bool IsModLoaded() => Helper.ModRegistry.IsLoaded(ModId);
        public abstract bool IsConfigActive();

        public abstract void ForwardSaving(ISavingEventArgs e);
        public abstract void ForwardSavingExtraData(ISavingExtraDataEventArgs e);
        public abstract void ForwardSaved(ISavedEventArgs e);
        public abstract void ForwardLoading(ILoadingEventArgs e);
        public abstract void ForwardLoaded(ILoadedEventArgs e);

        protected Type? GetType(string qualifiedName)
            => Type.GetType($"{qualifiedName}, {AssemblyName}");

        protected IMod? GetMod()
        {
            if(ModInfo is null) {
                Monitor.Log("ModInfo returned null unexpectedly: " + ModId, LogLevel.Warn);
                return null;
            }

            var property = ModInfo.GetType().GetProperty("Mod", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            if (property is null) {
                Monitor.Log("Could not get Mod property using reflection: " + ModId, LogLevel.Warn);
                return null;
            }

            var mod = property.GetValue(ModInfo)! as Mod;

            if(mod is null)
                Monitor.Log("Could not get Mod instance using reflection: " + ModId, LogLevel.Warn);

            return mod;
        }
    }
}
