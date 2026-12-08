using System.Collections.Generic;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public static class PlayerDataMigration
{
	public static IDictionary<long, PlayerData> ConvertStringKeyed(IDictionary<string, PlayerData> stringKeyed, long fallbackPlayerId)
	{
		Dictionary<long, PlayerData> dictionary = new Dictionary<long, PlayerData>();
		foreach (KeyValuePair<string, PlayerData> item in stringKeyed)
		{
			if (long.TryParse(item.Key, out var result))
			{
				dictionary[result] = item.Value;
			}
			else
			{
				dictionary[fallbackPlayerId] = item.Value;
			}
		}
		return dictionary;
	}

	public static bool TryConvertLegacyFlagMap(IDictionary<string, bool> legacyFlags, long playerId, out IDictionary<long, PlayerData> migratedData)
	{
		migratedData = null;
		if (legacyFlags == null || legacyFlags.Count == 0)
		{
			return false;
		}
		if (!legacyFlags.ContainsKey("HasGottenInitialUjimaBonus") && !legacyFlags.ContainsKey("HasGottenInitialKuumbaBonus"))
		{
			return false;
		}
		migratedData = new Dictionary<long, PlayerData> { [playerId] = new PlayerData
		{
			HasGottenInitialUjimaBonus = (legacyFlags.TryGetValue("HasGottenInitialUjimaBonus", out var value) && value),
			HasGottenInitialKuumbaBonus = (legacyFlags.TryGetValue("HasGottenInitialKuumbaBonus", out var value2) && value2)
		} };
		return true;
	}

	public static IDictionary<long, PlayerData> WrapLegacyPlayerData(PlayerData legacyData, long playerId)
	{
		return new Dictionary<long, PlayerData> { [playerId] = legacyData };
	}
}
