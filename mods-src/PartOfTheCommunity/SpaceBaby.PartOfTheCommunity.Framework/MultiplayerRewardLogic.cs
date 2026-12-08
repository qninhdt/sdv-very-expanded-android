using System;
using System.Collections.Generic;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public static class MultiplayerRewardLogic
{
	internal static int GetBundleBonus(int bundleCount, ModConfig config)
	{
		return bundleCount * config.UjimaBonusStore;
	}

	public static int ClaimPersistentQuestBonus(PlayerData data, int day, int baseBonus)
	{
		int? lastDailyQuestDay = data.LastDailyQuestDay;
		if (lastDailyQuestDay.HasValue)
		{
			int valueOrDefault = lastDailyQuestDay.GetValueOrDefault();
			if (data.LastDailyQuestRewardDay != day)
			{
				int num = day - valueOrDefault;
				if (num < 0 || num >= 3)
				{
					return 0;
				}
				data.LastDailyQuestRewardDay = day;
				return baseBonus / (1 << num);
			}
		}
		return 0;
	}

	public static bool ClaimFamilyEvent(PlayerData data, int day, bool marriedToday, int childCount)
	{
		bool flag = data.KnownChildCount.HasValue && childCount > data.KnownChildCount.Value;
		data.KnownChildCount = childCount;
		bool flag2 = marriedToday && data.LastWeddingRewardDay != day;
		if (flag2)
		{
			data.LastWeddingRewardDay = day;
		}
		return flag || flag2;
	}

	public static bool TryClaimShopBonus(long localPlayerId, long evaluatedFarmerId, string currentLocationName, bool hasOpenShopMenu, bool hasHeldItem, IReadOnlyDictionary<string, string> shops, FarmerSession session, out string shopOwnerName)
	{
		shopOwnerName = null;
		if (localPlayerId != evaluatedFarmerId || !hasOpenShopMenu || !hasHeldItem || string.IsNullOrWhiteSpace(currentLocationName))
		{
			return false;
		}
		if (!shops.TryGetValue(currentLocationName, out shopOwnerName))
		{
			return false;
		}
		string item = $"shop_{evaluatedFarmerId}_{shopOwnerName}";
		if (session.NearbyTalksSeen.Contains(item))
		{
			return false;
		}
		session.NearbyTalksSeen.Add(item);
		session.HasShopped = true;
		return true;
	}

	public static bool TryClaimFestivalBonus(long localPlayerId, long evaluatedFarmerId, bool isLocalPlayerAtFestival, FarmerSession session)
	{
		if (localPlayerId != evaluatedFarmerId || !isLocalPlayerAtFestival || session.HasEnteredFestival)
		{
			return false;
		}
		session.HasEnteredFestival = true;
		return true;
	}

	public static int ClaimInitialShippingBonus(PlayerData playerData, int currentUniqueItemsShipped, int perItemBonus, bool isMainPlayer)
	{
		if (!isMainPlayer || playerData.HasGottenInitialKuumbaBonus)
		{
			return 0;
		}
		playerData.HasGottenInitialKuumbaBonus = true;
		playerData.LastKnownUniqueItemsShipped = currentUniqueItemsShipped;
		return currentUniqueItemsShipped * perItemBonus;
	}

	public static int ClaimShippingDeltaBonus(PlayerData playerData, int currentUniqueItemsShipped, int perItemBonus, bool isMainPlayer)
	{
		if (!isMainPlayer)
		{
			return 0;
		}
		playerData.HasGottenInitialKuumbaBonus = true;
		if (currentUniqueItemsShipped <= playerData.LastKnownUniqueItemsShipped)
		{
			return 0;
		}
		int num = currentUniqueItemsShipped - playerData.LastKnownUniqueItemsShipped;
		playerData.LastKnownUniqueItemsShipped = currentUniqueItemsShipped;
		return num * perItemBonus;
	}

	public static int ClaimDailyQuestBonus(FarmerSession session, int currentDayKey, int baseBonus)
	{
		if (!session.HasTrackedDailyQuest || session.DaysSinceDailyQuest >= 3)
		{
			return 0;
		}
		if (session.LastDailyQuestBonusDayKey == currentDayKey)
		{
			return 0;
		}
		session.LastDailyQuestBonusDayKey = currentDayKey;
		return baseBonus / (int)Math.Pow(2.0, session.DaysSinceDailyQuest);
	}
}
