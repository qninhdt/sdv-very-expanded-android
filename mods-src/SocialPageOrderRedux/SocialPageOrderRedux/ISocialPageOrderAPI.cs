using System.Collections.Generic;

namespace SocialPageOrderRedux;

public interface ISocialPageOrderAPI
{
	void AddFilter(ISocialPageFilter filter);

	bool RemoveFilter(string filterName);

	IEnumerable<ISocialPageFilter> GetFilters();

	int GetComponentId(ISocialPageFilter filter);
}
