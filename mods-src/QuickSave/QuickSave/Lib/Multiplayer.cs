using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static QuickSave.ModEntry;
using StardewModdingAPI.Events;
using QuickSave.API;

namespace QuickSave.Lib
{
    internal class Multiplayer
    {
        public static void Initialize()
        {
            Helper.Events.Multiplayer.ModMessageReceived += ModMessageReceived;
        }

        public static void BroadcastEventRaised(object args)
        {
            Helper.Multiplayer.SendMessage(new KeyValuePair<Type, object>(args.GetType(), args), "QS_EventRaised", modIDs: new[] { ModManifest.UniqueID } );
        }


        private static void ModMessageReceived(object? sender, ModMessageReceivedEventArgs e)
        {
            switch (e.Type) {
                case "QS_EventRaised":
                    EventRaised(e); break;
            }
        }

        private static void EventRaised(ModMessageReceivedEventArgs e)
        {
            var data = e.ReadAs<KeyValuePair<Type, object>>();

            if(data.Key == typeof(ISavingEventArgs))
                ModAPI.RaiseSaving((ISavingEventArgs)data.Value);

            else if(data.Key == typeof(ISavedEventArgs))
                ModAPI.RaiseSaved((ISavedEventArgs)data.Value);

            else if(data.Key == typeof(ILoadingEventArgs))
                ModAPI.RaiseLoading((ILoadingEventArgs)data.Value);

            else if(data.Key == typeof(ILoadedEventArgs))
                ModAPI.RaiseLoaded((ILoadedEventArgs)data.Value);
        }
    }
}
