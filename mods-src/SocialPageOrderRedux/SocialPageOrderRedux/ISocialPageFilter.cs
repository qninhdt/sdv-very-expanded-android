using Microsoft.Xna.Framework;
using StardewValley.Menus;

namespace SocialPageOrderRedux;

public interface ISocialPageFilter
{
	string Name { get; }

	bool Enabled { get; }

	int OffsetX { get; }

	int OffsetY { get; }

	string TextureName { get; }

	Rectangle SourceRectangle { get; }

	string HoverText(bool isFiltering);

	bool ShouldFilter(SocialPage.SocialEntry entry);
}
