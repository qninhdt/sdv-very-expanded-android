using QuickSave.API;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using static QuickSave.ModEntry;

namespace QuickSave.Compatibility
{
    internal class Copy : CompatibilityBase
    {
        protected override string AssemblyName => "Test";
        protected override string ModId => "ModId";

        public override void Initialize()
        {
            
        }

        public override bool IsConfigActive()
            => Config.FishingTrawlerCompatibilityEnabled;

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
        }
        public override void ForwardLoaded(ILoadedEventArgs e)
        {
        }
    }
}
