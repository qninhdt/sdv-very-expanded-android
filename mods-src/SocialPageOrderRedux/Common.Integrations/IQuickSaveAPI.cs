namespace Common.Integrations;

public interface IQuickSaveAPI
{
	public delegate void SavingDelegate(object sender, ISavingEventArgs e);

	public delegate void SavedDelegate(object sender, ISavedEventArgs e);

	public delegate void LoadingDelegate(object sender, ILoadingEventArgs e);

	public delegate void LoadedDelegate(object sender, ILoadedEventArgs e);

	bool IsSaving { get; }

	bool IsLoading { get; }

	event SavingDelegate SavingEvent;

	event SavedDelegate SavedEvent;

	event LoadingDelegate LoadingEvent;

	event LoadedDelegate LoadedEvent;
}
