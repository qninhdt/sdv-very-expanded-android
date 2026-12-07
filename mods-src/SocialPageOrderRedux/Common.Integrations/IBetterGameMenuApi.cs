using System;
using StardewModdingAPI.Events;
using StardewValley.Menus;

namespace Common.Integrations;

public interface IBetterGameMenuApi
{
	public delegate void TabChangedDelegate(ITabChangedEvent evt);

	public delegate void MenuCreatedDelegate(IClickableMenu menu);

	public delegate void PageCreatedDelegate(IPageCreatedEvent evt);

	public delegate void PageOverlayCreationDelegate(IPageOverlayCreationEvent evt);

	public delegate void PageReadyToCloseDelegate(IPageReadyToCloseEvent evt);

	IClickableMenu? ActivePage { get; }

	Type GetMenuType();

	bool IsMenu(IClickableMenu menu);

	IClickableMenu? GetCurrentPage(IClickableMenu menu);

	void OnTabChanged(TabChangedDelegate handler, EventPriority priority = EventPriority.Normal);

	void OnMenuCreated(MenuCreatedDelegate handler, EventPriority priority = EventPriority.Normal);

	void OnPageCreated(PageCreatedDelegate handler, EventPriority priority = EventPriority.Normal);

	void OnPageOverlayCreation(PageOverlayCreationDelegate handler, EventPriority priority = EventPriority.Normal);

	void OnPageReadyToClose(PageReadyToCloseDelegate handler, EventPriority priority = EventPriority.Normal);
}
