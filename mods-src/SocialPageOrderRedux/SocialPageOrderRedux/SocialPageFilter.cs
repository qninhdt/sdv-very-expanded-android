using System;
using Common.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Menus;

namespace SocialPageOrderRedux;

internal class SocialPageFilter : ClickableComponent
{
	public readonly ISocialPageFilter Filter;

	private readonly Action<bool> onClicked;

	private readonly PerScreen<bool> isFiltering;

	public bool IsEnabled => Filter.Enabled;

	public bool IsFiltering
	{
		get
		{
			return isFiltering.Value;
		}
		set
		{
			PerPlayerConfig.SaveConfigOption(Game1.player, "FlyingTNT.SocialPageOrderRedux." + Filter.Name, value);
			isFiltering.Value = value;
		}
	}

	public string HoverText => Filter.HoverText(IsFiltering);

	public SocialPageFilter(int x, int y, ISocialPageFilter filter, Action<bool> onClicked = null)
		: base(new Rectangle(x, y, filter.SourceRectangle.Width * 4, filter.SourceRectangle.Height * 4), filter.Name)
	{
		Filter = filter;
		this.onClicked = onClicked;
		isFiltering = new PerScreen<bool>(() => PerPlayerConfig.LoadConfigOption(Game1.player, "FlyingTNT.SocialPageOrderRedux." + Filter.Name, defaultValue: false));
	}

	public void receiveLeftClick(int x, int y)
	{
		if (bounds.Contains(x, y))
		{
			Game1.playSound("drumkit6");
			IsFiltering = !IsFiltering;
			onClicked?.Invoke(IsFiltering);
		}
	}

	public void draw(SpriteBatch b)
	{
		if (StardewModdingAPI.Constants.TargetPlatform == StardewModdingAPI.GamePlatform.Android)
		{
			Color bgTint = IsFiltering ? new Color(180, 140, 140) : Color.White;
			IClickableMenu.drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), bounds.X, bounds.Y, bounds.Width, bounds.Height, bgTint, 3f, drawShadow: false);
			float iconScale = 3f;
			int iconW = (int)(Filter.SourceRectangle.Width * iconScale);
			int iconH = (int)(Filter.SourceRectangle.Height * iconScale);
			Vector2 iconPos = new Vector2(bounds.X + (bounds.Width - iconW) / 2, bounds.Y + (bounds.Height - iconH) / 2);
			b.Draw(Game1.content.Load<Texture2D>(Filter.TextureName), iconPos, Filter.SourceRectangle, IsFiltering ? (Color.DimGray * 0.85f) : Color.White, 0f, Vector2.Zero, iconScale, SpriteEffects.None, 0.4f);
			if (IsFiltering)
			{
				b.Draw(Game1.mouseCursors, new Vector2(bounds.Right - 22, bounds.Y + 2), new Rectangle(322, 498, 12, 12), Color.White, 0f, Vector2.Zero, 1.5f, SpriteEffects.None, 0.5f);
			}
			return;
		}
		b.Draw(Game1.content.Load<Texture2D>(Filter.TextureName), new Vector2(bounds.X, bounds.Y), Filter.SourceRectangle, (!IsFiltering) ? Color.White : Color.DimGray, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0.4f);
	}
}
