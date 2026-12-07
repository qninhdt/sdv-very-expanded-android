using StardewValley.Menus;

namespace Common.Integrations;

public interface ITabChangedEvent
{
	IClickableMenu Menu { get; }

	string Tab { get; }

	string OldTab { get; }
}
