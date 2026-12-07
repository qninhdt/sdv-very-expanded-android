using StardewModdingAPI.Events;

namespace Common.Multiplayer;

internal interface IMultiplayerSynced
{
	string Name { get; }

	bool IsReady { get; }

	internal void UpdateValueFrom(ModMessageReceivedEventArgs message);

	internal void SendModelTo(long[] ids);

	internal void Initialize();

	internal void Invalidate();
}
