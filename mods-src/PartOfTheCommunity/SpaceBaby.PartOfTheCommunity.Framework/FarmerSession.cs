using System.Collections.Generic;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public class FarmerSession
{
	public bool HasEnteredEvent { get; set; }

	public bool HasEnteredFestival { get; set; }

	public bool HasProcessedWeddingOrBirth { get; set; }

	public bool HasTrackedDailyQuest { get; set; }

	public int DaysSinceDailyQuest { get; set; }

	public HashSet<string> NearbyTalksSeen { get; set; } = new HashSet<string>();

	public Dictionary<string, int> WitnessCount { get; set; } = new Dictionary<string, int>();

	public bool HasTalked { get; set; }

	public bool ReceivedGift { get; set; }

	public bool HasShopped { get; set; }

	public int? LastDailyQuestBonusDayKey { get; set; }

	public void ResetDailyFlags()
	{
		HasEnteredEvent = false;
		HasEnteredFestival = false;
		HasProcessedWeddingOrBirth = false;
		NearbyTalksSeen.Clear();
		WitnessCount.Clear();
		HasTalked = false;
		ReceivedGift = false;
		HasShopped = false;
		LastDailyQuestBonusDayKey = null;
	}
}
