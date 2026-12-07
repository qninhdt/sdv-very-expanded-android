using StardewValley.Menus;

namespace SocialPageOrderRedux;

internal class NameSpriteSlot
{
	public SocialPage.SocialEntry entry;

	public ClickableTextureComponent sprite;

	public ClickableTextureComponent slot;

	public NameSpriteSlot(SocialPage.SocialEntry obj, ClickableTextureComponent clickableTextureComponent, ClickableTextureComponent slotComponent)
	{
		entry = obj;
		sprite = clickableTextureComponent;
		slot = slotComponent;
	}
}
