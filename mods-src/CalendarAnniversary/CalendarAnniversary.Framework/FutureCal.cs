using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.GameData.Characters;
using StardewValley.Menus;
using StardewValley.TokenizableStrings;

namespace CalendarAnniversary.Framework;

public class FutureCal : IClickableMenu
{
	[Flags]
	public enum BillboardEventType
	{
		None = 0,
		Birthday = 1,
		Festival = 2,
		FishingDerby = 4,
		PassiveFestival = 8,
		Wedding = 0x10,
		Bookseller = 0x20
	}

	public class BillboardDay
	{
		public Billboard.BillboardEventType Type { get; }

		public Billboard.BillboardEvent[] Events { get; }

		public string HoverText { get; }

		public Texture2D Texture { get; }

		public Rectangle TextureSourceRect { get; }

		public BillboardDay(Billboard.BillboardEvent[] events)
		{
			Events = events;
			HoverText = string.Empty;
			foreach (Billboard.BillboardEvent billboardEvent in events)
			{
				Type |= billboardEvent.Type;
				if (Texture == null && billboardEvent.Texture != null)
				{
					Texture = billboardEvent.Texture;
					TextureSourceRect = billboardEvent.TextureSourceRect;
				}
				HoverText = HoverText + billboardEvent.DisplayName + Environment.NewLine;
			}
			HoverText = HoverText.Trim();
		}

		public Billboard.BillboardEvent GetEventOfType(Billboard.BillboardEventType type)
		{
			Billboard.BillboardEvent[] events = Events;
			foreach (Billboard.BillboardEvent billboardEvent in events)
			{
				if (billboardEvent.Type == type)
				{
					return billboardEvent;
				}
			}
			return null;
		}
	}

	public class BillboardEvent
	{
		public bool locked;

		public Billboard.BillboardEventType Type { get; }

		public string[] Arguments { get; }

		public string DisplayName { get; }

		public Texture2D Texture { get; }

		public Rectangle TextureSourceRect { get; }

		public BillboardEvent(Billboard.BillboardEventType type, string[] arguments, string displayName, Texture2D texture = null, Rectangle sourceRect = default(Rectangle))
		{
			Type = type;
			Arguments = arguments;
			DisplayName = displayName;
			Texture = texture;
			TextureSourceRect = sourceRect;
		}
	}

	private Texture2D billboardTexture;

	public const int basewidth = 338;

	public const int baseWidth_calendar = 301;

	public const int baseheight = 198;

	public ClickableComponent acceptQuestButton;

	public List<ClickableTextureComponent> calendarDays;

	private string hoverText = "";

	public readonly Dictionary<int, Billboard.BillboardDay> calendarDayData = new Dictionary<int, Billboard.BillboardDay>();

	private readonly ClickableComponent prevSeasonButton;

	private readonly ClickableComponent nextSeasonButton;

	private readonly Vector2 prevArrowDrawPos;

	private readonly Vector2 nextArrowDrawPos;

	private readonly int pixelZoom;

	private readonly SpriteFont billboardFont;

	private int infoPanelX;

	private int infoPanelY;

	private int infoPanelWidth;

	private int infoPanelHeight;

	private string infoPanelText = "";

	private ClickableTextureComponent selectedDate;

	private float prevButtonScale = 4f;

	private float nextButtonScale = 4f;

	private string hb_season = "";

	private int hb_bday = -1;

	public FutureCal()
		: base(0, 0, 0, 0, showUpperRightCloseButton: true)
	{
		billboardTexture = Game1.temporaryContent.Load<Texture2D>("LooseSprites\\Billboard");
		width = Game1.uiViewport.Width;
		height = Game1.uiViewport.Height;
		float heightRatio = (float)height / 720f;
		billboardFont = Game1.dialogueFont;
		pixelZoom = (width >= 1204 && height >= 792) ? 4 : 3;
		xPositionOnScreen = (width - 301 * pixelZoom) / 2;
		yPositionOnScreen = (height - 198 * pixelZoom) / 2 - 10;
		infoPanelX = xPositionOnScreen;
		infoPanelY = (int)(632f * heightRatio);
		infoPanelWidth = 301 * pixelZoom;
		infoPanelHeight = (int)(56f * heightRatio);
		initializeUpperRightCloseButton();
		Game1.playSound("bigSelect");

		int arrowSize = 13 * pixelZoom;
		int touchPad = 14;
		int prevX = xPositionOnScreen + 184 * pixelZoom;
		int nextX = xPositionOnScreen + 220 * pixelZoom;
		int arrowY = yPositionOnScreen + 19 * pixelZoom;
		prevArrowDrawPos = new Vector2(prevX, arrowY);
		nextArrowDrawPos = new Vector2(nextX, arrowY);
		prevSeasonButton = new ClickableComponent(new Rectangle(prevX - touchPad, arrowY - touchPad, arrowSize + touchPad * 2, arrowSize + touchPad * 2), "");
		nextSeasonButton = new ClickableComponent(new Rectangle(nextX - touchPad, arrowY - touchPad, arrowSize + touchPad * 2, arrowSize + touchPad * 2), "");
		prevButtonScale = pixelZoom;
		nextButtonScale = pixelZoom;
		if (CalendarPatch.showSeasonPlusN > 2)
		{
			nextSeasonButton.visible = false;
		}
		else
		{
			nextSeasonButton.visible = true;
		}
		calendarDays = new List<ClickableTextureComponent>();
		Dictionary<int, List<NPC>> birthdays = GetBirthdays();
		for (int i = 1; i <= 28; i++)
		{
			List<Billboard.BillboardEvent> eventsForDay = GetEventsForDay(i, birthdays);
			if (eventsForDay.Count > 0)
			{
				calendarDayData[i] = new Billboard.BillboardDay(eventsForDay.ToArray());
			}
			int num = i - 1;
			List<ClickableTextureComponent> list = calendarDays;
			list.Add(new ClickableTextureComponent(i.ToString(), new Rectangle(xPositionOnScreen + 38 * pixelZoom + num % 7 * 32 * pixelZoom, yPositionOnScreen + 50 * pixelZoom + num / 7 * 32 * pixelZoom, 31 * pixelZoom, 31 * pixelZoom), string.Empty, string.Empty, null, Rectangle.Empty, 1f)
			{
				myID = i,
				rightNeighborID = ((i % 7 != 0) ? (i + 1) : (-1)),
				leftNeighborID = ((i % 7 != 1) ? (i - 1) : (-1)),
				downNeighborID = i + 7,
				upNeighborID = ((i > 7) ? (i - 7) : (-1))
			});
		}
		if (Game1.options.SnappyMenus)
		{
			populateClickableComponentList();
			snapToDefaultClickableComponent();
		}
	}

	public virtual Dictionary<int, List<NPC>> GetBirthdays()
	{
		HashSet<string> addedBirthdays = new HashSet<string>();
		Dictionary<int, List<NPC>> birthdays = new Dictionary<int, List<NPC>>();
		Utility.ForEachVillager(delegate(NPC npc)
		{
			if (npc.Birthday_Season != Utility.getSeasonKey(CalendarPatch.showSeason))
			{
				return true;
			}
			CalendarBehavior? calendarBehavior = npc.GetData()?.Calendar;
			if (calendarBehavior != CalendarBehavior.HiddenAlways && (calendarBehavior != CalendarBehavior.HiddenUntilMet || Game1.player.friendshipData.ContainsKey(npc.Name)) && !addedBirthdays.Contains(npc.Name))
			{
				if (!birthdays.TryGetValue(npc.Birthday_Day, out var value))
				{
					value = (birthdays[npc.Birthday_Day] = new List<NPC>());
				}
				value.Add(npc);
				addedBirthdays.Add(npc.Name);
				return true;
			}
			return true;
		});
		return birthdays;
	}

	public virtual List<Billboard.BillboardEvent> GetEventsForDay(int day, Dictionary<int, List<NPC>> birthdays)
	{
		List<Billboard.BillboardEvent> list = new List<Billboard.BillboardEvent>();
		if (Utility.isFestivalDay(day, CalendarPatch.showSeason))
		{
			string text = Utility.getSeasonKey(CalendarPatch.showSeason) + day;
			string displayName = Game1.temporaryContent.Load<Dictionary<string, string>>("Data\\Festivals\\" + text)["name"];
			list.Add(new Billboard.BillboardEvent(Billboard.BillboardEventType.Festival, new string[1] { text }, displayName));
		}
		if (Utility.TryGetPassiveFestivalDataForDay(day, CalendarPatch.showSeason, null, out var id, out var data, ignoreConditionsCheck: true) && (data?.ShowOnCalendar ?? false))
		{
			string displayName2 = TokenParser.ParseText(data.DisplayName);
			if (!GameStateQuery.CheckConditions(data.Condition))
			{
				list.Add(new Billboard.BillboardEvent(Billboard.BillboardEventType.PassiveFestival, new string[1] { id }, "???")
				{
					locked = true
				});
			}
			else
			{
				list.Add(new Billboard.BillboardEvent(Billboard.BillboardEventType.PassiveFestival, new string[1] { id }, displayName2));
			}
		}
		if (CalendarPatch.showSeason == Season.Summer && (day == 20 || day == 21))
		{
			string displayName3 = Game1.content.LoadString("Strings\\1_6_Strings:TroutDerby");
			list.Add(new Billboard.BillboardEvent(Billboard.BillboardEventType.FishingDerby, LegacyShimsAlt.EmptyArray<string>(), displayName3));
		}
		else if (CalendarPatch.showSeason == Season.Winter && (day == 12 || day == 13))
		{
			string displayName4 = Game1.content.LoadString("Strings\\1_6_Strings:SquidFest");
			list.Add(new Billboard.BillboardEvent(Billboard.BillboardEventType.FishingDerby, LegacyShimsAlt.EmptyArray<string>(), displayName4));
		}
		if (birthdays.TryGetValue(day, out var value))
		{
			foreach (NPC item in value)
			{
				char c = item.displayName.Last();
				string displayName5 = ((c == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (c == 'x' || c == 'ß' || c == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", item.displayName) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", item.displayName));
				Texture2D texture;
				try
				{
					texture = Game1.content.Load<Texture2D>("Characters\\" + item.getTextureName());
				}
				catch
				{
					texture = item.Sprite.Texture;
				}
				list.Add(new Billboard.BillboardEvent(Billboard.BillboardEventType.Birthday, new string[1] { item.Name }, displayName5, texture, item.getMugShotSourceRect()));
			}
		}
		return list;
	}

	public override void snapToDefaultClickableComponent()
	{
		currentlySnappedComponent = getComponentWithID(1);
		snapCursorToCurrentSnappedComponent();
	}

	public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
	{
		base.gameWindowSizeChanged(oldBounds, newBounds);
		Game1.activeClickableMenu = new FutureCal();
	}

	public override void receiveRightClick(int x, int y, bool playSound = true)
	{
		Game1.playSound("bigDeSelect");
		exitThisMenu();
	}

	public override void receiveLeftClick(int x, int y, bool playSound = true)
	{
		base.receiveLeftClick(x, y, playSound);
		if (prevSeasonButton.bounds.Contains(x, y))
		{
			ChangeCalPrev();
			return;
		}
		if (nextSeasonButton.bounds.Contains(x, y) && nextSeasonButton.visible)
		{
			ChangeCalNext();
			return;
		}
		if (calendarDays != null)
		{
			foreach (ClickableTextureComponent calendarDay in calendarDays)
			{
				if (calendarDay.bounds.Contains(x, y))
				{
					SelectCalendarDate(calendarDay);
					return;
				}
			}
		}
	}

	private void SelectCalendarDate(ClickableTextureComponent c)
	{
		selectedDate = c;
		string text = calendarDayData.TryGetValue(c.myID, out var value) ? value.HoverText : string.Empty;
		try
		{
			string extra = CalendarPatch.BuildExtraDayText(c.myID, CalendarPatch.showSeason);
			if (!string.IsNullOrEmpty(extra))
			{
				text = string.IsNullOrEmpty(text) ? extra : (extra + Environment.NewLine + text);
			}
			if (ModEntry.HbIsLoaded && hb_season == Utility.getSeasonKey(CalendarPatch.showSeason) && hb_bday == c.myID)
			{
				string name = Game1.player.Name;
				string hbText = ((name.Last() == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (name.Last() == 'x' || name.Last() == 'ß' || name.Last() == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", name) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", name));
				text = string.IsNullOrEmpty(text) ? hbText : (hbText + Environment.NewLine + text);
			}
		}
		catch
		{
		}
		infoPanelText = text.Trim().Replace(Environment.NewLine, " / ");
		if (!string.IsNullOrEmpty(infoPanelText))
		{
			int val = (int)billboardFont.MeasureString(infoPanelText).X + pixelZoom * 8;
			val = Math.Max(val, 242 * pixelZoom);
			val = Math.Min(val, Game1.uiViewport.Width - 32);
			infoPanelX = xPositionOnScreen + 301 * pixelZoom / 2 - val / 2;
			infoPanelWidth = val;
		}
		else
		{
			infoPanelX = xPositionOnScreen;
			infoPanelWidth = 301 * pixelZoom;
		}
		Game1.playSound("smallSelect");
	}

	public static void ChangeCalPrev()
	{
		Game1.playSound("shwip");
		CalendarPatch.showSeasonPlusN--;
		if (CalendarPatch.showSeasonPlusN < 1)
		{
			Game1.activeClickableMenu = new Billboard();
			return;
		}
		switch (CalendarPatch.showSeason)
		{
		case Season.Spring:
			CalendarPatch.showSeason = Season.Winter;
			CalendarPatch.showYear--;
			break;
		case Season.Summer:
			CalendarPatch.showSeason = Season.Spring;
			break;
		case Season.Fall:
			CalendarPatch.showSeason = Season.Summer;
			break;
		case Season.Winter:
			CalendarPatch.showSeason = Season.Fall;
			break;
		default:
			CalendarPatch.showSeason = Game1.season;
			CalendarPatch.showYear = Game1.year;
			Game1.activeClickableMenu = new Billboard();
			break;
		}
		Game1.activeClickableMenu = new FutureCal();
	}

	public static void ChangeCalNext()
	{
		if (CalendarPatch.showSeasonPlusN < 3)
		{
			Game1.playSound("shwip");
			CalendarPatch.showSeasonPlusN++;
			switch (CalendarPatch.showSeason)
			{
			case Season.Spring:
				CalendarPatch.showSeason = Season.Summer;
				break;
			case Season.Summer:
				CalendarPatch.showSeason = Season.Fall;
				break;
			case Season.Fall:
				CalendarPatch.showSeason = Season.Winter;
				break;
			case Season.Winter:
				CalendarPatch.showSeason = Season.Spring;
				CalendarPatch.showYear++;
				break;
			default:
				CalendarPatch.showSeason = Game1.season;
				CalendarPatch.showYear = Game1.year;
				Game1.activeClickableMenu = new Billboard();
				return;
			}
			Game1.activeClickableMenu = new FutureCal();
		}
	}

	public override void performHoverAction(int x, int y)
	{
		base.performHoverAction(x, y);
		prevButtonScale = (prevSeasonButton.bounds.Contains(x, y) ? (pixelZoom + 0.1f) : pixelZoom);
		nextButtonScale = (nextSeasonButton.bounds.Contains(x, y) ? (pixelZoom + 0.1f) : pixelZoom);
		if (!nextSeasonButton.visible)
		{
			nextButtonScale = pixelZoom;
		}
		hoverText = "";
		if (calendarDays == null)
		{
			return;
		}
		foreach (ClickableTextureComponent calendarDay in calendarDays)
		{
			if (!calendarDay.bounds.Contains(x, y))
			{
				continue;
			}
			hoverText = (calendarDayData.TryGetValue(calendarDay.myID, out var value) ? value.HoverText : string.Empty);
			try
			{
				if (CalendarPatch.showBday)
				{
					int numberOfChildren = Game1.player.getNumberOfChildren();
					if (numberOfChildren > 0)
					{
						for (int i = 0; i < numberOfChildren; i++)
						{
							WorldDate worldDate = CalendarPatch.ChildBirthday(i);
							if ((worldDate.Season == CalendarPatch.showSeason) & (calendarDay.myID == worldDate.DayOfMonth))
							{
								string name = Game1.player.getChildren()[i].Name;
								string text = ((name.Last() == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (name.Last() == 'x' || name.Last() == 'ß' || name.Last() == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", name) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", name));
								hoverText = text + Environment.NewLine + hoverText;
							}
						}
					}
				}
				if (CalendarPatch.showPlayerBday && ((CalendarPatch.playerBSeason == Utility.getSeasonKey(CalendarPatch.showSeason)) & (calendarDay.myID == CalendarPatch.playerBDay)))
				{
					string name2 = Game1.player.Name;
					string text2 = ((name2.Last() == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (name2.Last() == 'x' || name2.Last() == 'ß' || name2.Last() == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", name2) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", name2));
					hoverText = text2 + Environment.NewLine + hoverText;
				}
				if (ModEntry.HbIsLoaded && ((hb_season == Utility.getSeasonKey(CalendarPatch.showSeason)) & (hb_bday == calendarDay.myID)))
				{
					string name3 = Game1.player.Name;
					string text3 = ((name3.Last() == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (name3.Last() == 'x' || name3.Last() == 'ß' || name3.Last() == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", name3) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", name3));
					hoverText = text3 + Environment.NewLine + hoverText;
				}
				if (Game1.player.isMarriedOrRoommates() & CalendarPatch.showAnni)
				{
					foreach (MultiSpousePatch.SpouseInfo spouse in MultiSpousePatch.GetSpouses(Game1.player))
					{
						if ((CalendarPatch.showSeason == spouse.WeddingDate.Season) & (calendarDay.myID == spouse.WeddingDate.DayOfMonth))
						{
							string text4 = ((CalendarPatch.platonicKrobus & (spouse.SpouseName == "Krobus")) ? ModEntry.RoomieText : ModEntry.AnniText_);
							if (MultiSpousePatch.GetSpouses(Game1.player).Count > 1)
							{
								text4 = text4 + " (" + spouse.SpouseDisplayName + ")";
							}
							hoverText = text4 + Environment.NewLine + hoverText;
						}
					}
				}
			}
			catch
			{
			}
			hoverText = hoverText.Trim();
			break;
		}
	}

	public override void draw(SpriteBatch b)
	{
		if (!Game1.options.showClearBackgrounds)
		{
			b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.75f);
		}
		b.Draw(billboardTexture, new Vector2(xPositionOnScreen, yPositionOnScreen), new Rectangle(0, 198, 301, 198), Color.White, 0f, Vector2.Zero, pixelZoom, SpriteEffects.None, 0.001f);
		b.DrawString(billboardFont, Utility.getSeasonNameFromNumber(Utility.getSeasonNumber(Utility.getSeasonKey(CalendarPatch.showSeason))), new Vector2(xPositionOnScreen + 160 * pixelZoom / 4, yPositionOnScreen + 80 * pixelZoom / 4), Game1.textColor);
		b.DrawString(billboardFont, Game1.content.LoadString("Strings\\UI:Billboard_Year", CalendarPatch.showYear), new Vector2(xPositionOnScreen + 448 * pixelZoom / 4, yPositionOnScreen + 80 * pixelZoom / 4), Game1.textColor);
		b.Draw(Game1.mouseCursors, prevArrowDrawPos, new Rectangle(352, 494, 13, 13), Color.White, 0f, Vector2.Zero, prevButtonScale, SpriteEffects.None, 1f);
		b.Draw(Game1.mouseCursors, nextArrowDrawPos, new Rectangle(365, 494, 13, 13), nextSeasonButton.visible ? Color.White : Color.Gray, 0f, Vector2.Zero, nextButtonScale, SpriteEffects.None, 1f);
		for (int i = 0; i < calendarDays.Count; i++)
		{
			ClickableTextureComponent clickableTextureComponent = calendarDays[i];
			if (calendarDayData.TryGetValue(clickableTextureComponent.myID, out var value))
			{
				bool hasMugshot = value.Texture != null;
				if (hasMugshot)
				{
					b.Draw(value.Texture, new Vector2(clickableTextureComponent.bounds.X + pixelZoom * 12, clickableTextureComponent.bounds.Y + 7 * pixelZoom), value.TextureSourceRect, Color.White, 0f, Vector2.Zero, pixelZoom, SpriteEffects.None, 1f);
				}
				if (value.Type.HasFlag(Billboard.BillboardEventType.PassiveFestival))
				{
					float starScale = hasMugshot ? pixelZoom * 0.8f : pixelZoom;
					Utility.drawWithShadow(b, Game1.mouseCursors, new Vector2(clickableTextureComponent.bounds.X + pixelZoom * 2, (float)(clickableTextureComponent.bounds.Y + pixelZoom * 16) - Game1.dialogueButtonScale / 2f), new Rectangle(346, 392, 8, 8), value.GetEventOfType(Billboard.BillboardEventType.PassiveFestival).locked ? (Color.Black * 0.3f) : Color.White, 0f, Vector2.Zero, starScale, flipped: false, 1f);
				}
				if (value.Type.HasFlag(Billboard.BillboardEventType.Festival))
				{
					if (hasMugshot)
					{
						Utility.drawWithShadow(b, billboardTexture, new Vector2(clickableTextureComponent.bounds.X + pixelZoom * 1, (float)(clickableTextureComponent.bounds.Y + pixelZoom * 16) - Game1.dialogueButtonScale / 2f), new Rectangle(1 + (int)(Game1.currentGameTime.TotalGameTime.TotalMilliseconds % 600.0 / 100.0) * 14, 398, 14, 12), Color.White, 0f, Vector2.Zero, pixelZoom * 0.72f, flipped: false, 1f);
					}
					else
					{
						Utility.drawWithShadow(b, billboardTexture, new Vector2(clickableTextureComponent.bounds.X + pixelZoom * 10, (float)(clickableTextureComponent.bounds.Y + pixelZoom * 14) - Game1.dialogueButtonScale / 2f), new Rectangle(1 + (int)(Game1.currentGameTime.TotalGameTime.TotalMilliseconds % 600.0 / 100.0) * 14, 398, 14, 12), Color.White, 0f, Vector2.Zero, pixelZoom, flipped: false, 1f);
					}
				}
				if (value.Type.HasFlag(Billboard.BillboardEventType.FishingDerby))
				{
					float hookScale = hasMugshot ? pixelZoom * 0.8f : pixelZoom;
					Utility.drawWithShadow(b, Game1.mouseCursors_1_6, new Vector2(calendarDays[i].bounds.X + pixelZoom * 2, (float)(calendarDays[i].bounds.Y + pixelZoom * 16) - Game1.dialogueButtonScale / 2f), new Rectangle(103, 2, 10, 11), Color.White, 0f, Vector2.Zero, hookScale, flipped: false, 1f);
				}
				if (value.Type.HasFlag(Billboard.BillboardEventType.Wedding))
				{
					b.Draw(Game1.mouseCursors2, new Vector2(clickableTextureComponent.bounds.Right - pixelZoom * 14, clickableTextureComponent.bounds.Top - 3 * pixelZoom), new Rectangle(112, 32, 16, 14), Color.White, 0f, Vector2.Zero, pixelZoom, SpriteEffects.None, 1f);
				}
				if (value.Type.HasFlag(Billboard.BillboardEventType.Bookseller))
				{
					float bobX = (float)(2.0 * Math.Sin((Game1.currentGameTime.TotalGameTime.TotalSeconds + (double)i * 0.3) * 3.0));
					float bobY = (float)(2.0 * Math.Cos((Game1.currentGameTime.TotalGameTime.TotalSeconds + (double)i * 0.3) * 2.0));
					if (hasMugshot)
					{
						b.Draw(Game1.mouseCursors_1_6, new Vector2((float)(clickableTextureComponent.bounds.X + pixelZoom * 2) - bobX, (float)(clickableTextureComponent.bounds.Y + pixelZoom * 15) - bobY), new Rectangle(71, 63, 8, 15), Color.White, 0f, Vector2.Zero, pixelZoom * 0.72f, SpriteEffects.None, 1f);
					}
					else
					{
						b.Draw(Game1.mouseCursors_1_6, new Vector2((float)(clickableTextureComponent.bounds.Right - pixelZoom * 18) - bobX, (float)(clickableTextureComponent.bounds.Top + 13 * pixelZoom) - bobY), new Rectangle(71, 63, 8, 15), Color.White, 0f, Vector2.Zero, pixelZoom, SpriteEffects.None, 1f);
					}
				}
			}
		}
		IClickableMenu.drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 320, 60, 60), infoPanelX, infoPanelY, infoPanelWidth, infoPanelHeight, Color.White);
		float pendantScale = pixelZoom * 0.95f;
		float hatScale = pixelZoom * 0.875f;
		if (Game1.player.isMarriedOrRoommates() & CalendarPatch.showAnni)
		{
			foreach (MultiSpousePatch.SpouseInfo spouse in MultiSpousePatch.GetSpouses(Game1.player))
			{
				if (CalendarPatch.showSeason == spouse.WeddingDate.Season)
				{
					int dayOfMonth = spouse.WeddingDate.DayOfMonth;
					int x = ((spouse.SpouseName == "Krobus") ? 11 : ((!(CalendarPatch.multiplayerRing & spouse.SpouseIsFarmer)) ? 1 : 21));
					b.Draw(ModEntry.PendantTexture, new Vector2(calendarDays[dayOfMonth - 1].bounds.Right - (int)(9.5f * pixelZoom), calendarDays[dayOfMonth - 1].bounds.Top + 2), new Rectangle(x, 0, 9, 10), Color.White, 0f, Vector2.Zero, pendantScale, SpriteEffects.None, 1f);
				}
			}
		}
		try
		{
			bool[] array = new bool[28];
			if (CalendarPatch.showBday)
			{
				int numberOfChildren = Game1.player.getNumberOfChildren();
				if (numberOfChildren > 0)
				{
					for (int j = 0; j < numberOfChildren; j++)
					{
						WorldDate worldDate = CalendarPatch.ChildBirthday(j);
						if (worldDate.Season == CalendarPatch.showSeason && !array[worldDate.DayOfMonth - 1])
						{
							Texture2D texture = Game1.temporaryContent.Load<Texture2D>("Characters\\Farmer\\hats");
							b.Draw(texture, new Vector2(calendarDays[worldDate.DayOfMonth - 1].bounds.Left + 2, calendarDays[worldDate.DayOfMonth - 1].bounds.Bottom - (int)(11.25f * pixelZoom)), new Rectangle(185, 320, 10, 12), Color.White, 0f, Vector2.Zero, hatScale, SpriteEffects.None, 1f);
							array[worldDate.DayOfMonth - 1] = true;
						}
					}
				}
			}
			if (CalendarPatch.showPlayerBday && ((CalendarPatch.playerBDay >= 1) & (CalendarPatch.playerBDay <= 28) & (CalendarPatch.playerBSeason == Utility.getSeasonKey(CalendarPatch.showSeason))) && !array[CalendarPatch.playerBDay - 1])
			{
				Texture2D texture2 = Game1.temporaryContent.Load<Texture2D>("Characters\\Farmer\\hats");
				b.Draw(texture2, new Vector2(calendarDays[CalendarPatch.playerBDay - 1].bounds.Left + 2, calendarDays[CalendarPatch.playerBDay - 1].bounds.Bottom - (int)(11.25f * pixelZoom)), new Rectangle(185, 320, 10, 12), Color.White, 0f, Vector2.Zero, hatScale, SpriteEffects.None, 1f);
				array[CalendarPatch.playerBDay - 1] = true;
			}
			if (ModEntry.HbIsLoaded && ((hb_bday >= 1) & (hb_bday <= 28) & (hb_season == Utility.getSeasonKey(CalendarPatch.showSeason))) && !array[hb_bday - 1])
			{
				Texture2D texture3 = Game1.temporaryContent.Load<Texture2D>("Characters\\Farmer\\hats");
				b.Draw(texture3, new Vector2(calendarDays[hb_bday - 1].bounds.Left + 2, calendarDays[hb_bday - 1].bounds.Bottom - (int)(11.25f * pixelZoom)), new Rectangle(205, 320, 10, 12), Color.White, 0f, Vector2.Zero, hatScale, SpriteEffects.None, 1f);
			}
		}
		catch
		{
		}
		upperRightCloseButton.bounds = new Rectangle(width - 68 - Game1.xEdge, 0, 68, 68);
		upperRightCloseButton.draw(b);
		base.draw(b);
		if (selectedDate != null)
		{
			IClickableMenu.drawTextureBox(b, Game1.mobileSpriteSheet, new Rectangle(20, 96, 20, 20), selectedDate.bounds.X, selectedDate.bounds.Y, selectedDate.bounds.Width, selectedDate.bounds.Height, Color.White, 4f, drawShadow: false);
		}
		if (infoPanelText.Length > 0)
		{
			int textX = (int)((float)infoPanelWidth - billboardFont.MeasureString(infoPanelText).X) / 2;
			int textY = (int)((float)infoPanelHeight - billboardFont.MeasureString(infoPanelText).Y) / 2 + 3;
			Utility.drawTextWithShadow(b, infoPanelText, billboardFont, new Vector2(textX + infoPanelX, textY + infoPanelY), Game1.textColor);
		}
		Game1.mouseCursorTransparency = 1f;
		drawMouse(b);
		if (hoverText.Length > 0 && StardewModdingAPI.Constants.TargetPlatform != StardewModdingAPI.GamePlatform.Android)
		{
			IClickableMenu.drawHoverText(b, hoverText, Game1.dialogueFont, 0, 0, -1, (string)null, -1, (string[])null, (Item)null, 0, (string)null, -1, -1, -1, 1f, (CraftingRecipe)null, (IList<Item>)null, (Texture2D)null, (Rectangle?)null, (Color?)null, (Color?)null, 1f, -1, -1);
		}
	}
}
