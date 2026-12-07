using System;
using StardewValley.Menus;

namespace Common.Integrations;

public interface IPageOverlayCreationEvent
{
	IClickableMenu Menu { get; }

	string Tab { get; }

	string Source { get; }

	IClickableMenu Page { get; }

	void AddOverlay(IDisposable overlay);
}
