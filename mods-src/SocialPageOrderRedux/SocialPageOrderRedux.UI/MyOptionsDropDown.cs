using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace SocialPageOrderRedux.UI;

public class MyOptionsDropDown : OptionsDropDown
{
	public Rectangle CompactDropDownBounds { get; private set; }

	public bool IsOpen
	{
		get => dropDownOpen;
		set
		{
			dropDownOpen = value;
			OptionsDropDown.selected = value ? this : null;
		}
	}

	public MyOptionsDropDown(string label, int x = -1, int y = -1)
		: base(label, -1, x, y)
	{
		bounds = new Rectangle(0, 0, 240, 48);
		CompactDropDownBounds = new Rectangle(0, 0, 240, 48);
	}

	public override void RecalculateBounds()
	{
		float maxTextWidth = 140f;
		foreach (string option in dropDownDisplayOptions)
		{
			float w = Game1.smallFont.MeasureString(option).X;
			if (w > maxTextWidth)
			{
				maxTextWidth = w;
			}
		}
		int targetWidth = (int)Math.Clamp(maxTextWidth + 72f, 210f, 320f);
		bounds = new Rectangle(0, 0, targetWidth, 48);
		CompactDropDownBounds = new Rectangle(0, 0, targetWidth, bounds.Height * Math.Max(1, dropDownOptions.Count));
	}

	public void SetWidth(int width)
	{
		int clamped = Math.Max(160, width);
		bounds = new Rectangle(0, 0, clamped, 48);
		CompactDropDownBounds = new Rectangle(0, 0, clamped, bounds.Height * Math.Max(1, dropDownOptions.Count));
	}

	public bool HandleTap(int relX, int relY)
	{
		if (dropDownOpen)
		{
			if (CompactDropDownBounds.Contains(relX, relY))
			{
				int idx = (int)Math.Clamp((relY - CompactDropDownBounds.Y) / bounds.Height, 0, Math.Max(0, dropDownOptions.Count - 1));
				selectedOption = idx;
				IsOpen = false;
				Game1.playSound("drumkit6");
				ModEntry.CurrentSort = selectedOption;
				ModEntry.ResortSocialList();
				return true;
			}
			IsOpen = false;
			return true;
		}
		if (bounds.Contains(relX, relY))
		{
			IsOpen = true;
			Game1.playSound("shwip");
			return true;
		}
		return false;
	}

	public override void receiveLeftClick(int x, int y)
	{
		HandleTap(x, y);
	}

	public override void leftClickReleased(int x, int y)
	{
		base.leftClickReleased(x, y);
	}

	public override void draw(SpriteBatch b, int slotX, int slotY)
	{
		recentSlotY = slotY;
		float alpha = greyedOut ? 0.33f : 1f;
		int boxW = bounds.Width - 44;
		if (dropDownOpen)
		{
			int totalH = bounds.Height * Math.Max(1, dropDownDisplayOptions.Count);
			IClickableMenu.drawTextureBox(b, Game1.mouseCursors, dropDownBGSource, slotX + bounds.X, slotY + bounds.Y, boxW, totalH, Color.White * alpha, 4f, drawShadow: true);
			for (int i = 0; i < dropDownDisplayOptions.Count; i++)
			{
				if (i == selectedOption)
				{
					b.Draw(Game1.staminaRect, new Rectangle(slotX + bounds.X + 4, slotY + bounds.Y + 4 + i * bounds.Height, boxW - 8, bounds.Height - 8), Color.Wheat);
				}
				string text = dropDownDisplayOptions[i];
				float textH = Game1.smallFont.MeasureString(text).Y;
				b.DrawString(Game1.smallFont, text, new Vector2(slotX + bounds.X + 10, slotY + bounds.Y + i * bounds.Height + (bounds.Height - textH) / 2f), Game1.textColor * alpha);
			}
			b.Draw(Game1.mouseCursors, new Vector2(slotX + bounds.X + bounds.Width - 48, slotY + bounds.Y + 2), dropDownButtonSource, Color.Wheat * alpha, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0.981f);
		}
		else
		{
			IClickableMenu.drawTextureBox(b, Game1.mouseCursors, dropDownBGSource, slotX + bounds.X, slotY + bounds.Y, boxW, bounds.Height, Color.White * alpha, 4f, drawShadow: false);
			string text = (selectedOption >= 0 && selectedOption < dropDownDisplayOptions.Count) ? dropDownDisplayOptions[selectedOption] : "";
			float textH = Game1.smallFont.MeasureString(text).Y;
			b.DrawString(Game1.smallFont, text, new Vector2(slotX + bounds.X + 10, slotY + bounds.Y + (bounds.Height - textH) / 2f), Game1.textColor * alpha);
			b.Draw(Game1.mouseCursors, new Vector2(slotX + bounds.X + bounds.Width - 48, slotY + bounds.Y + 2), dropDownButtonSource, Color.White * alpha, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0.88f);
		}
	}
}
