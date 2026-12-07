using Common.Integrations;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace SocialPageOrderRedux;

public static class Filters
{
	public class TalkedFilter : ISocialPageFilter
	{
		private static readonly Rectangle sourceRect = new Rectangle(181, 175, 12, 11);

		string ISocialPageFilter.Name => "ShowTalked";

		bool ISocialPageFilter.Enabled => Config.UseShowTalked;

		int ISocialPageFilter.OffsetX => 0;

		int ISocialPageFilter.OffsetY => 0;

		string ISocialPageFilter.TextureName => "LooseSprites/Cursors2";

		Rectangle ISocialPageFilter.SourceRectangle => sourceRect;

		string ISocialPageFilter.HoverText(bool isFiltering)
		{
			return SHelper.Translation.Get((isFiltering ? "hiding" : "showing") + "-talked");
		}

		bool ISocialPageFilter.ShouldFilter(SocialPage.SocialEntry entry)
		{
			return entry.Friendship?.TalkedToToday ?? false;
		}
	}

	public class GiftedFilter : ISocialPageFilter
	{
		private static ICustomGiftLimitsAPI CustomGiftLimitsAPI;

		private static readonly Rectangle sourceRect = new Rectangle(167, 175, 12, 11);

		string ISocialPageFilter.Name => "ShowGifted";

		bool ISocialPageFilter.Enabled => Config.UseShowGifted;

		int ISocialPageFilter.OffsetX => 0;

		int ISocialPageFilter.OffsetY => 0;

		string ISocialPageFilter.TextureName => "LooseSprites/Cursors2";

		Rectangle ISocialPageFilter.SourceRectangle => sourceRect;

		public GiftedFilter()
		{
			CustomGiftLimitsAPI = SHelper.ModRegistry.GetApi<ICustomGiftLimitsAPI>("FlyingTNT.CustomGiftLimits");
		}

		string ISocialPageFilter.HoverText(bool isFiltering)
		{
			return SHelper.Translation.Get((isFiltering ? "hiding" : "showing") + "-gifted");
		}

		bool ISocialPageFilter.ShouldFilter(SocialPage.SocialEntry entry)
		{
			return IsMaxGifted(entry);
		}

		private static bool IsMaxGifted(SocialPage.SocialEntry entry)
		{
			if (entry.Friendship == null)
			{
				return false;
			}
			int giftsPerWeek;
			int giftePerDay;
			if (CustomGiftLimitsAPI != null)
			{
				CustomGiftLimitsAPI.GetGiftLimits(entry.Friendship, out giftsPerWeek, out giftePerDay);
			}
			else
			{
				giftePerDay = 1;
				giftsPerWeek = (entry.IsMarriedToCurrentPlayer() ? (-1) : 2);
			}
			if ((entry.Friendship.GiftsThisWeek >= giftsPerWeek && giftsPerWeek >= 0) || (entry.Friendship.GiftsToday >= giftePerDay && giftePerDay >= 0))
			{
				if (IsBirthday(entry))
				{
					return entry.Friendship.GiftsToday >= 1;
				}
				return true;
			}
			return false;
		}

		private static bool IsBirthday(SocialPage.SocialEntry entry)
		{
			if (entry.Data == null)
			{
				return false;
			}
			if (entry.Data.BirthSeason == Game1.season)
			{
				return entry.Data.BirthDay == Game1.dayOfMonth;
			}
			return false;
		}
	}

	public class MaxedFriendshipFilter : ISocialPageFilter
	{
		private static readonly Rectangle sourceRect = new Rectangle(0, 0, 12, 11);

		string ISocialPageFilter.Name => "ShowMaxedFriendship";

		bool ISocialPageFilter.Enabled => Config.UseShowMaxFriendship;

		int ISocialPageFilter.OffsetX => 0;

		int ISocialPageFilter.OffsetY => 0;

		string ISocialPageFilter.TextureName => "Mods/FlyingTNT.SocialPageOrderRedux/MaxHeartsIcon";

		Rectangle ISocialPageFilter.SourceRectangle => sourceRect;

		string ISocialPageFilter.HoverText(bool isFiltering)
		{
			return SHelper.Translation.Get((isFiltering ? "hiding" : "showing") + "-max-friend");
		}

		bool ISocialPageFilter.ShouldFilter(SocialPage.SocialEntry entry)
		{
			if (entry.Friendship == null)
			{
				return false;
			}
			return Utility.GetMaximumHeartsForCharacter(entry.Character) * 250 <= entry.Friendship.Points;
		}
	}

	public class UnmetFilter : ISocialPageFilter
	{
		private static readonly Rectangle sourceRect = new Rectangle(0, 0, 12, 11);

		string ISocialPageFilter.Name => "ShowUnmet";

		bool ISocialPageFilter.Enabled => Config.UseShowUnmet;

		int ISocialPageFilter.OffsetX => 0;

		int ISocialPageFilter.OffsetY => 0;

		string ISocialPageFilter.TextureName => "Mods/FlyingTNT.SocialPageOrderRedux/UnmetIcon";

		Rectangle ISocialPageFilter.SourceRectangle => sourceRect;

		string ISocialPageFilter.HoverText(bool isFiltering)
		{
			return SHelper.Translation.Get((isFiltering ? "hiding" : "showing") + "-unmet");
		}

		bool ISocialPageFilter.ShouldFilter(SocialPage.SocialEntry entry)
		{
			return entry.Friendship == null;
		}
	}

	private static ModConfig Config => ModEntry.Config;

	private static IModHelper SHelper => ModEntry.SHelper;
}
