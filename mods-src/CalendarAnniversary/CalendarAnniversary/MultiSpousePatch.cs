using System.Collections.Generic;
using StardewValley;

namespace CalendarAnniversary;

internal class MultiSpousePatch
{
	public class SpouseInfo
	{
		public string SpouseName { get; set; }

		public string SpouseDisplayName { get; set; }

		public WorldDate WeddingDate { get; set; }

		public bool SpouseIsFarmer { get; set; }
	}

	public static List<SpouseInfo> GetSpouses(Farmer farmer)
	{
		List<SpouseInfo> list = new List<SpouseInfo>();
		foreach (string key in farmer.friendshipData.Keys)
		{
			if (farmer.friendshipData[key].IsMarried())
			{
				SpouseInfo spouseInfo = new SpouseInfo();
				spouseInfo.SpouseName = key;
				spouseInfo.SpouseDisplayName = Game1.getCharacterFromName(key).displayName;
				WorldDate weddingDate = new WorldDate(farmer.friendshipData[key].WeddingDate);
				spouseInfo.WeddingDate = weddingDate;
				list.Add(spouseInfo);
			}
		}
		foreach (Farmer allFarmer in Game1.getAllFarmers())
		{
			if (Game1.player != allFarmer)
			{
				Friendship friendship = Game1.player.team.GetFriendship(allFarmer.UniqueMultiplayerID, Game1.player.UniqueMultiplayerID);
				if (friendship.Status.ToString() == "Married")
				{
					SpouseInfo spouseInfo2 = new SpouseInfo();
					string spouseName = (spouseInfo2.SpouseDisplayName = Game1.getFarmerMaybeOffline(allFarmer.UniqueMultiplayerID).Name);
					spouseInfo2.SpouseName = spouseName;
					spouseInfo2.WeddingDate = friendship.WeddingDate;
					spouseInfo2.SpouseIsFarmer = true;
					list.Add(spouseInfo2);
				}
			}
		}
		return list;
	}
}
