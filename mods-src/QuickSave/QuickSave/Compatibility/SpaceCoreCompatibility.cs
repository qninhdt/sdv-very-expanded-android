using QuickSave.API;
using StardewModdingAPI;

using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal class SpaceCoreCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "SpaceCore";
        protected override string ModId => "spacechase0.SpaceCore";

        private IReflectedMethod? _refOnSavingSkills;
        private IReflectedMethod? _refOnSavingVanillaAssetExpansion;

        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for SpaceCore Skills->OnSaving & VanillaAssetExpansion->GameLoop_Saving");

            var assembly = mod.GetType().Assembly;
            var skillsType = assembly.GetType("SpaceCore.Skills");

            if (skillsType is null)
                Monitor.Log("Failed getting SpaceCore Skills type");
            else
                _refOnSavingSkills = Helper.Reflection.GetMethod(skillsType, "OnSaving");

            var vanillaAssetExpansionType = assembly.GetType("SpaceCore.VanillaAssetExpansion.VanillaAssetExpansion");
            if (vanillaAssetExpansionType is null)
                Monitor.Log("Failed getting SpaceCore VanillaAssetExpansion type");
            else
                _refOnSavingVanillaAssetExpansion = Helper.Reflection.GetMethod(vanillaAssetExpansionType, "GameLoop_Saving");
        }

        public override bool IsConfigActive()
            => Config.SpaceCoreCompatibilityEnabled;

        public override void ForwardSaving(ISavingEventArgs e)
        {
            _refOnSavingSkills?.Invoke(this, null);
            _refOnSavingVanillaAssetExpansion?.Invoke(this, null);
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
