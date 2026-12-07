using QuickSave.API;
using QuickSave.Lib.SaveDataExtras;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal class LittleNpcsCompatibility : CompatibilityBase
    {
        protected override string AssemblyName => "LittleNPCs";
        protected override string ModId => "Candidus42.LittleNPCs";


        private IReflectedMethod? _refOnSaving;
        private IReflectedMethod? _refOnOneSecondUpdateTicking;
        private IReflectedField<int?>? _refRelativeSeconds;
        private IReflectedProperty<IDictionary>? _refTrackedLittleNPCs;
        public override void Initialize()
        {
            var mod = GetMod();

            if (mod is null)
                return;

            Monitor.Log("Grabbing method references for LittleNpcs OnSaving & relativeSeconds_ & TrackedLittleNPCs");

            _refOnSaving = Helper.Reflection.GetMethod(mod, "OnSaving");
            _refOnOneSecondUpdateTicking = Helper.Reflection.GetMethod(mod, "OnOneSecondUpdateTicking");
            _refRelativeSeconds = Helper.Reflection.GetField<int?>(mod, "relativeSeconds_");
            _refTrackedLittleNPCs = Helper.Reflection.GetProperty<IDictionary>(mod.GetType(), "TrackedLittleNPCs");
        }

        public override bool IsConfigActive()
            => Config.LittleNpcsCompatibilityEnabled;

        public override void ForwardSaving(ISavingEventArgs e)
        {
        }
        public override void ForwardSavingExtraData(ISavingExtraDataEventArgs e)
        {
            _refOnSaving?.Invoke(this, null);
        }
        public override void ForwardSaved(ISavedEventArgs e)
        {
            _refRelativeSeconds?.SetValue(0);
            _refOnOneSecondUpdateTicking?.Invoke(this, null);

            var littleNpcs = _refTrackedLittleNPCs?.GetValue();
            if (littleNpcs is null)
                return;

            var npcData = (e as SavedEventArgs)!.ExtraSaveData.NPCs;
            foreach (DictionaryEntry littleNpc in littleNpcs) {
                var npc = littleNpc.Key as NPC;
                var child = littleNpc.Value as Child;
                if (!npcData.TryGetValue(npc!.Name, out var npcExtra))
                    continue;

                SaveDataExtraManager.ApplyNPCData(npc, npcExtra, true);
            }
        }
        public override void ForwardLoading(ILoadingEventArgs e)
        {
            _refTrackedLittleNPCs?.GetValue()?.Clear();
        }
        public override void ForwardLoaded(ILoadedEventArgs e)
        {
            _refRelativeSeconds?.SetValue(0);
            _refOnOneSecondUpdateTicking?.Invoke(this, null);

            var littleNpcs = _refTrackedLittleNPCs?.GetValue();
            if (littleNpcs is null)
                return;

            var npcData = (e as LoadedEventArgs)!.ExtraSaveData.NPCs;
            foreach (DictionaryEntry littleNpc in littleNpcs) {
                var npc = littleNpc.Key as NPC;
                var child = littleNpc.Value as Child;
                if (!npcData.TryGetValue(npc!.Name, out var npcExtra))
                    continue;

                //Prevents duplicates
                var location = Game1.getLocationFromName(npcExtra.Location);
                location.characters.RemoveWhere(el => el.Name == npc.Name && el != npc);

                if (location.NameOrUniqueName == npc.currentLocation?.NameOrUniqueName && !location.characters.Contains(npc))
                    location.addCharacter(npc);

                SaveDataExtraManager.ApplyNPCData(npc, npcExtra, true);
            }
        }
    }
}
