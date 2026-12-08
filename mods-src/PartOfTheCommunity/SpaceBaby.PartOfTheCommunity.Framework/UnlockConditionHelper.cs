using System;
using StardewModdingAPI;
using StardewValley;

namespace SpaceBaby.PartOfTheCommunity.Framework;

internal static class UnlockConditionHelper
{
	public static IMonitor Monitor { get; set; }

	public static bool IsUnlocked(string unlockCondition, Farmer player = null, GameLocation location = null)
	{
		unlockCondition = unlockCondition?.Trim();
		if (string.IsNullOrWhiteSpace(unlockCondition))
		{
			return true;
		}
		if (GameStateQuery.IsImmutablyTrue(unlockCondition))
		{
			return true;
		}
		if (GameStateQuery.IsImmutablyFalse(unlockCondition))
		{
			return false;
		}
		Farmer farmer = player ?? Game1.player;
		GameLocation location2 = location ?? farmer?.currentLocation ?? Game1.currentLocation;
		if (farmer == null)
		{
			return false;
		}
		try
		{
			return GameStateQuery.CheckConditions(unlockCondition, location2, farmer);
		}
		catch (Exception value)
		{
			Monitor?.Log($"Failed to parse unlock condition '{unlockCondition}': {value}");
			return false;
		}
	}
}
