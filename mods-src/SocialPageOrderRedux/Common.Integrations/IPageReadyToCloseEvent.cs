using StardewValley.Menus;

namespace Common.Integrations;

public interface IPageReadyToCloseEvent
{
	IClickableMenu Menu { get; }

	string Tab { get; }

	string Source { get; }

	IClickableMenu Page { get; }

	bool ReadyToClose { get; set; }

	PageReadyToCloseReason Reason { get; }
}
