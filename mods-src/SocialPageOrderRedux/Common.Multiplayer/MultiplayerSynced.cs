using System;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace Common.Multiplayer;

public class MultiplayerSynced<T> : IMultiplayerSynced
{
	public struct Message
	{
		public bool IsFromMainPlayer;

		public T Value;

		public Message(T value, bool fromMainPlayer)
		{
			IsFromMainPlayer = false;
			Value = default(T);
			IsFromMainPlayer = fromMainPlayer;
			Value = value;
		}
	}

	private T internalValue;

	private readonly IModHelper SHelper;

	private readonly string ModId;

	private readonly Func<T> Initializer;

	public string Name { get; }

	public T Value
	{
		get
		{
			return internalValue;
		}
		set
		{
			internalValue = value;
			PushChanges();
		}
	}

	public bool IsReady { get; private set; }

	public MultiplayerSynced(Mod mod, string name, Func<T> initializer)
	{
		Name = name;
		SHelper = mod.Helper;
		ModId = mod.ModManifest.UniqueID;
		Initializer = initializer;
		SHelper.Events.Multiplayer.ModMessageReceived += Multiplayer_ModMessageRecieved;
		SHelper.Events.Multiplayer.PeerConnected += Multiplayer_PeerConnected;
		SHelper.Events.GameLoop.SaveLoaded += GameLoop_SaveLoaded;
		SHelper.Events.GameLoop.ReturnedToTitle += GameLoop_ReturnedToTitle;
	}

	internal MultiplayerSynced(string name, IModHelper helper, string modId, Func<T> initializer)
	{
		Name = name;
		SHelper = helper;
		ModId = modId;
		Initializer = initializer;
	}

	private void Multiplayer_ModMessageRecieved(object sender, ModMessageReceivedEventArgs args)
	{
		if (args.FromModID != ModId)
		{
			return;
		}
		if (args.Type == Name + "Request" && Context.IsMainPlayer)
		{
			SendModelTo(new long[1] { args.FromPlayerID });
		}
		else if (args.Type == Name + "Response")
		{
			UpdateValueFrom(args);
			if (Context.IsMainPlayer)
			{
				SendModelTo(null);
			}
		}
	}

	[EventPriority(EventPriority.High)]
	private void GameLoop_SaveLoaded(object sender, SaveLoadedEventArgs args)
	{
		if (Context.IsMainPlayer)
		{
			internalValue = Initializer();
		}
		if (Context.IsOnHostComputer)
		{
			IsReady = true;
		}
		else if (!IsReady)
		{
			SHelper.Multiplayer.SendMessage("", Name + "Request", new string[1] { ModId });
		}
	}

	private void GameLoop_ReturnedToTitle(object sender, ReturnedToTitleEventArgs args)
	{
		IsReady = false;
	}

	private void Multiplayer_PeerConnected(object sender, PeerConnectedEventArgs args)
	{
		if (Context.IsMainPlayer && args.Peer.HasSmapi && !args.Peer.IsSplitScreen && !args.Peer.IsHost && args.Peer.GetMod(ModId) != null && IsReady)
		{
			SendModelTo(new long[1] { args.Peer.PlayerID });
		}
	}

	public void SendModelTo(long[] UniqueMultiplayerIds)
	{
		SHelper.Multiplayer.SendMessage(new Message(internalValue, Context.IsMainPlayer), Name + "Response", new string[1] { ModId }, UniqueMultiplayerIds);
	}

	public void PushChanges()
	{
		SendModelTo(Context.IsMainPlayer ? null : new long[1] { Game1.MasterPlayer.UniqueMultiplayerID });
	}

	public void UpdateValueFrom(ModMessageReceivedEventArgs message)
	{
		Message message2 = message.ReadAs<Message>();
		if ((message2.IsFromMainPlayer && !Context.IsOnHostComputer) || (!message2.IsFromMainPlayer && Context.IsMainPlayer))
		{
			internalValue = message2.Value;
			IsReady = true;
		}
	}

	public void Initialize()
	{
		Value = Initializer();
		IsReady = true;
	}

	public void Invalidate()
	{
		IsReady = false;
	}
}
