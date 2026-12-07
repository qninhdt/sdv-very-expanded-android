using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace Common.Multiplayer;

public class MultiplayerSyncedGroup
{
	private const bool DEBUG_LOG = false;

	private readonly IMonitor monitor;

	private readonly IModHelper helper;

	private readonly string ModId;

	private readonly Dictionary<string, IMultiplayerSynced> managedValues = new Dictionary<string, IMultiplayerSynced>();

	public MultiplayerSyncedGroup(Mod mod)
	{
		monitor = mod.Monitor;
		helper = mod.Helper;
		ModId = mod.ModManifest.UniqueID;
		helper.Events.Multiplayer.ModMessageReceived += Multiplayer_ModMessageRecieved;
		helper.Events.Multiplayer.PeerConnected += Multiplayer_PeerConnected;
		helper.Events.GameLoop.SaveLoaded += GameLoop_SaveLoaded;
		helper.Events.GameLoop.ReturnedToTitle += GameLoop_ReturnedToTitle;
	}

	public MultiplayerSynced<T> AddSyncedValue<T>(string name, Func<T> initializer)
	{
		MultiplayerSynced<T> multiplayerSynced = new MultiplayerSynced<T>(name, helper, ModId, initializer);
		managedValues.Add(name, multiplayerSynced);
		if (Context.IsWorldReady)
		{
			Initialize(multiplayerSynced);
		}
		return multiplayerSynced;
	}

	public bool IsReady(string name)
	{
		if (managedValues.TryGetValue(name, out var value))
		{
			return value.IsReady;
		}
		return false;
	}

	public bool TryGetValue<T>(string name, [NotNullWhen(true)] out T value)
	{
		if (!managedValues.TryGetValue(name, out var value2))
		{
			value = default(T);
			return false;
		}
		if (!value2.IsReady)
		{
			value = default(T);
			return false;
		}
		if (!(value2 is MultiplayerSynced<T> multiplayerSynced))
		{
			value = default(T);
			return false;
		}
		value = multiplayerSynced.Value;
		return true;
	}

	private void Multiplayer_ModMessageRecieved(object sender, ModMessageReceivedEventArgs args)
	{
		if (args.FromModID != ModId)
		{
			return;
		}
		bool flag = false;
		string key;
		if (args.Type.EndsWith("Response"))
		{
			flag = true;
			string type = args.Type;
			key = type.Substring(0, type.Length - 8);
		}
		else
		{
			if (!args.Type.EndsWith("Request"))
			{
				return;
			}
			string type = args.Type;
			key = type.Substring(0, type.Length - 7);
		}
		if ((!flag && !Context.IsMainPlayer) || !managedValues.TryGetValue(key, out var value))
		{
			return;
		}
		if (!flag)
		{
			value.SendModelTo(new long[1] { args.FromPlayerID });
			return;
		}
		value.UpdateValueFrom(args);
		if (Context.IsMainPlayer)
		{
			value.SendModelTo(null);
		}
	}

	[EventPriority(EventPriority.High)]
	private void GameLoop_SaveLoaded(object sender, SaveLoadedEventArgs args)
	{
		if (Context.IsMainPlayer)
		{
			foreach (IMultiplayerSynced value in managedValues.Values)
			{
				value.Initialize();
			}
			return;
		}
		foreach (var (text2, multiplayerSynced2) in managedValues)
		{
			if (!multiplayerSynced2.IsReady)
			{
				helper.Multiplayer.SendMessage("", text2 + "Request", new string[1] { ModId });
			}
		}
	}

	private void GameLoop_ReturnedToTitle(object sender, ReturnedToTitleEventArgs args)
	{
		foreach (IMultiplayerSynced value in managedValues.Values)
		{
			value.Invalidate();
		}
	}

	private void Multiplayer_PeerConnected(object sender, PeerConnectedEventArgs args)
	{
		if (!Context.IsMainPlayer || !args.Peer.HasSmapi || args.Peer.IsSplitScreen || args.Peer.IsHost || args.Peer.GetMod(ModId) == null)
		{
			return;
		}
		foreach (IMultiplayerSynced value in managedValues.Values)
		{
			if (value.IsReady)
			{
				value.SendModelTo(new long[1] { args.Peer.PlayerID });
			}
		}
	}

	private void Initialize(IMultiplayerSynced synced)
	{
		if (Context.IsMainPlayer)
		{
			synced.Initialize();
		}
		else if (!synced.IsReady)
		{
			helper.Multiplayer.SendMessage("", synced.Name + "Request", new string[1] { ModId });
		}
	}
}
