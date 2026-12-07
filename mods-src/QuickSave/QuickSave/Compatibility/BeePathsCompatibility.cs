using HarmonyLib;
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
    internal class BeePathsCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "BeePaths";
        protected override string ModId => "aedenthorn.BeePaths";

        private IReflectedField<object>? _refConfig;
        private IReflectedProperty<bool>? _refEnabled;
        private bool _modWasEnabled;
        private IReflectedMethod? _refGameLoop_DayStarted;

        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            _refConfig = Helper.Reflection.GetField<object>(mod.GetType(), "Config");
            _refGameLoop_DayStarted = Helper.Reflection.GetMethod(mod, "GameLoop_DayStarted");
        }

        public override bool IsConfigActive()
            => Config.BeePathsCompatibilityEnabled;

        public override void ForwardSaving(ISavingEventArgs e)
        {
        }
        public override void ForwardSavingExtraData(ISavingExtraDataEventArgs e)
        {
        }
        public override void ForwardSaved(ISavedEventArgs e)
        {
        }
        public override void ForwardLoading(ILoadingEventArgs e)
        {
            if (_refConfig is null)
                return;

            var modConfig = _refConfig.GetValue();
            _refEnabled ??= Helper.Reflection.GetProperty<bool>(modConfig, "ModEnabled");
            _modWasEnabled = _refEnabled.GetValue();
            _refEnabled?.SetValue(false);
        }
        public override void ForwardLoaded(ILoadedEventArgs e)
        {
            _refEnabled?.SetValue(_modWasEnabled);
            _refGameLoop_DayStarted?.Invoke(this, null);
        }
    }
}
