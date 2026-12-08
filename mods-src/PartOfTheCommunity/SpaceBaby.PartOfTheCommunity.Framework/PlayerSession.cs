using System.Collections.Generic;
using StardewValley;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public static class PlayerSession
{
	private static readonly Dictionary<long, FarmerSession> FarmerSessions = new Dictionary<long, FarmerSession>();

	public static FarmerSession GetSession(Farmer farmer)
	{
		return GetSession(farmer.UniqueMultiplayerID);
	}

	public static FarmerSession GetSession(long uniqueMultiplayerID)
	{
		if (!FarmerSessions.TryGetValue(uniqueMultiplayerID, out var value))
		{
			value = new FarmerSession();
			FarmerSessions[uniqueMultiplayerID] = value;
		}
		return value;
	}

	public static void ResetAllSessions()
	{
		foreach (FarmerSession value in FarmerSessions.Values)
		{
			value.ResetDailyFlags();
		}
	}

	public static void IncrementDailyQuestCounter()
	{
		foreach (FarmerSession value in FarmerSessions.Values)
		{
			value.DaysSinceDailyQuest++;
		}
	}

	public static void ClearAll()
	{
		FarmerSessions.Clear();
	}
}
