using QuickSave.Lib.SaveDataExtras;

namespace QuickSave.API
{
    internal class SavingEventArgs : ISavingEventArgs { }
    internal class SavingExtraDataEventArgs : ISavingExtraDataEventArgs
    {
        public GameStateExtra ExtraSaveData { get; set; }

        public SavingExtraDataEventArgs(GameStateExtra extraSaveData)
        {
            ExtraSaveData = extraSaveData;
        }
    }
    internal class SavedEventArgs : ISavedEventArgs
    {
        public GameStateExtra ExtraSaveData { get; set; }

        public SavedEventArgs(GameStateExtra extraSaveData)
        {
            ExtraSaveData = extraSaveData;
        }

    }

    internal class LoadingEventArgs : ILoadingEventArgs { }

    internal class LoadedEventArgs : ILoadedEventArgs
    {
        public GameStateExtra ExtraSaveData { get; }

        public LoadedEventArgs(GameStateExtra extraSaveData)
        {
            ExtraSaveData = extraSaveData;
        }
    }
}
