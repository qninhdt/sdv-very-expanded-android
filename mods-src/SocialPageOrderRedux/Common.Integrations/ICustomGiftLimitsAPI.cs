using StardewValley;

namespace Common.Integrations;

public interface ICustomGiftLimitsAPI
{
	bool ModEnabled { get; }

	int OrdinaryGiftsPerDay { get; }

	int FriendGiftsPerDay { get; }

	int MaxedHeartsGiftsPerDay { get; }

	int DatingGiftsPerDay { get; }

	int SpouseGiftsPerDay { get; }

	int OrdinaryGiftsPerWeek { get; }

	int FriendGiftsPerWeek { get; }

	int MaxedHeartsGiftsPerWeek { get; }

	int DatingGiftsPerWeek { get; }

	int SpouseGiftsPerWeek { get; }

	void GetGiftLimits(Friendship friendship, out int giftsPerWeek, out int giftePerDay);
}
