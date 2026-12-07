using StardewValley;

namespace Common.Integrations;

public interface ILongerSeasonsAPI
{
	int? GetDaysPerMonth();

	int? GetMonthsInSeason(Season season);

	int? GetCurrentSeasonMonth();

	int GetLocalDaysPerMonth();

	int GetLocalMonthsInSeason(Season season);
}
