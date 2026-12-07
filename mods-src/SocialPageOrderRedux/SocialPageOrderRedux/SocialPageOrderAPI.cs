using System.Collections.Generic;
using System.Linq;

namespace SocialPageOrderRedux;

public class SocialPageOrderAPI : ISocialPageOrderAPI
{
	public void AddFilter(ISocialPageFilter filter)
	{
		ModEntry.filters.Add(new SocialPageFilter(0, 0, filter, ModEntry.OnFilterClicked));
	}

	public int GetComponentId(ISocialPageFilter filter)
	{
		return ModEntry.filters.FirstOrDefault((SocialPageFilter maybeFilter) => maybeFilter.Filter == filter, null)?.myID ?? (-1);
	}

	public IEnumerable<ISocialPageFilter> GetFilters()
	{
		return ModEntry.filters.Select((SocialPageFilter filter) => filter.Filter);
	}

	public bool RemoveFilter(string filterName)
	{
		return ModEntry.filters.RemoveAll((SocialPageFilter filter) => filter.Filter.Name == filterName) > 0;
	}
}
