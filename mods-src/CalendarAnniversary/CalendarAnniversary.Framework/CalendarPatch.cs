using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace CalendarAnniversary.Framework;

internal static class CalendarPatch
{
	private static IMonitor monitor_;

	public static bool showAnni;

	public static bool showBday;

	public static bool showPlayerBday;

	public static string playerBSeason;

	public static int playerBDay;

	public static bool platonicKrobus;

	public static bool multiplayerRing;

	public static Season showSeason;

	public static int showYear;

	public static int showSeasonPlusN;

	private static ClickableComponent prevSeasonButton;

	private static ClickableComponent nextSeasonButton;

	private static Vector2 prevArrowDrawPos;

	private static Vector2 nextArrowDrawPos;

	private static float nextButtonScale = 4f;

	private static readonly FieldInfo dailyQuestBoardField = AccessTools.Field(typeof(Billboard), "dailyQuestBoard");

	private static readonly FieldInfo hoverTextField = AccessTools.Field(typeof(Billboard), "hoverText");

	private static readonly FieldInfo infoPanelTextField = AccessTools.Field(typeof(Billboard), "infoPanelText");

	private static bool IsAndroid => Constants.TargetPlatform == GamePlatform.Android;

	private static int GetBillboardZoom(Billboard billboard)
	{
		return billboard.pixelZoom > 0 ? billboard.pixelZoom : 4;
	}

	private static void UpdateSeasonButtonLayout(Billboard billboard)
	{
		int zoom = GetBillboardZoom(billboard);
		int arrowSize = 13 * zoom;
		int touchPad = IsAndroid ? 14 : 4;
		int prevX = billboard.xPositionOnScreen + 184 * zoom;
		int nextX = billboard.xPositionOnScreen + 220 * zoom;
		int arrowY = billboard.yPositionOnScreen + 19 * zoom;
		prevArrowDrawPos = new Vector2(prevX, arrowY);
		nextArrowDrawPos = new Vector2(nextX, arrowY);
		prevSeasonButton = new ClickableComponent(new Rectangle(prevX - touchPad, arrowY - touchPad, arrowSize + touchPad * 2, arrowSize + touchPad * 2), "");
		nextSeasonButton = new ClickableComponent(new Rectangle(nextX - touchPad, arrowY - touchPad, arrowSize + touchPad * 2, arrowSize + touchPad * 2), "");
		nextButtonScale = zoom;
	}

	public static void Create(string uniqueID, IMonitor monitor, ModConfig config)
	{
		monitor_ = monitor;
		showAnni = config.ShowAnniversaryOnCal;
		showBday = config.ShowChildrenBirthdaysOnCal;
		platonicKrobus = config.PlatonicKrobus;
		multiplayerRing = config.MultiplayerRing;
		if (ModEntry.HbIsLoaded)
		{
			showPlayerBday = false;
		}
		else
		{
			showPlayerBday = config.ShowPlayerBirthdaysOnCal;
			playerBSeason = config.PlayerBirthdaySeason.ToLower();
			playerBDay = config.PlayerBirthdayDay;
		}
		if (showAnni | showBday | showPlayerBday)
		{
			Harmony harmony = new Harmony(uniqueID);
			harmony.Patch(AccessTools.Method(typeof(Billboard), "performHoverAction"), null, new HarmonyMethod(typeof(CalendarPatch), "Postfix_performHoverAction"));
			harmony.Patch((from x in typeof(Billboard).GetMethods()
				where x.Name == "draw"
				select x).FirstOrDefault((MethodInfo x) => !x.IsGenericMethod), null, new HarmonyMethod(typeof(CalendarPatch), "Postfix_draw"));
			if (ModEntry.FutureCalOn)
			{
				harmony.Patch(typeof(Billboard).GetMethod("receiveLeftClick"), null, new HarmonyMethod(typeof(CalendarPatch), "Postfix_receiveLeftClick"));
				harmony.Patch(typeof(Billboard).GetConstructor(new Type[1] { typeof(bool) }), null, new HarmonyMethod(typeof(CalendarPatch), "Postfix_billboard"));
			}
			MethodInfo selectDateMethod = AccessTools.Method(typeof(Billboard), "SelectCalendarDate");
			if (selectDateMethod != null)
			{
				harmony.Patch(selectDateMethod, null, new HarmonyMethod(typeof(CalendarPatch), "Postfix_SelectCalendarDate"));
			}
		}
	}

	private static void Postfix_billboard(Billboard __instance)
	{
		try
		{
			if (!(bool)dailyQuestBoardField.GetValue(__instance))
			{
				UpdateSeasonButtonLayout(__instance);
				showSeason = Game1.season;
				showYear = Game1.year;
				showSeasonPlusN = 0;
			}
		}
		catch (Exception value)
		{
			monitor_.LogOnce($"Failed in Postfix_billboard:\n{value}", LogLevel.Error);
		}
	}

	private static void Postfix_SelectCalendarDate(ClickableTextureComponent c, Billboard __instance)
	{
		try
		{
			if (c == null || infoPanelTextField == null || (bool)dailyQuestBoardField.GetValue(__instance))
			{
				return;
			}
			string extra = BuildExtraDayText(c.myID, Game1.season);
			if (string.IsNullOrEmpty(extra))
			{
				return;
			}
			string current = (infoPanelTextField.GetValue(__instance) as string) ?? string.Empty;
			string combined = string.IsNullOrEmpty(current) ? extra : (extra + " / " + current);
			infoPanelTextField.SetValue(__instance, combined);
			int zoom = GetBillboardZoom(__instance);
			int measured = (int)Game1.dialogueFont.MeasureString(combined).X + zoom * 8;
			int panelW = Math.Max(measured, 242 * zoom);
			panelW = Math.Min(panelW, Game1.uiViewport.Width - 32);
			__instance.infoPanelX = __instance.xPositionOnScreen + 301 * zoom / 2 - panelW / 2;
			__instance.infoPanelWidth = panelW;
		}
		catch (Exception value)
		{
			monitor_.LogOnce($"Failed in Postfix_SelectCalendarDate:\n{value}", LogLevel.Error);
		}
	}

	public static string BuildExtraDayText(int day, Season season)
	{
		List<string> parts = new List<string>();
		string seasonKey = Utility.getSeasonKey(season);
		if (showBday)
		{
			int numberOfChildren = Game1.player.getNumberOfChildren();
			for (int i = 0; i < numberOfChildren; i++)
			{
				WorldDate worldDate = ChildBirthday(i);
				if (worldDate.Season == season && day == worldDate.DayOfMonth)
				{
					string name = Game1.player.getChildren()[i].Name;
					string text = ((name.Last() == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (name.Last() == 'x' || name.Last() == 'ß' || name.Last() == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", name) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", name));
					parts.Add(text);
				}
			}
		}
		if (showPlayerBday && playerBSeason == seasonKey && day == playerBDay)
		{
			string name2 = Game1.player.Name;
			string text2 = ((name2.Last() == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (name2.Last() == 'x' || name2.Last() == 'ß' || name2.Last() == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", name2) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", name2));
			parts.Add(text2);
		}
		if (Game1.player.isMarriedOrRoommates() && showAnni)
		{
			foreach (MultiSpousePatch.SpouseInfo spouse in MultiSpousePatch.GetSpouses(Game1.player))
			{
				if (season == spouse.WeddingDate.Season && day == spouse.WeddingDate.DayOfMonth)
				{
					string text3 = ((platonicKrobus && spouse.SpouseName == "Krobus") ? ModEntry.RoomieText : ModEntry.AnniText_);
					if (MultiSpousePatch.GetSpouses(Game1.player).Count > 1)
					{
						text3 = text3 + " (" + spouse.SpouseDisplayName + ")";
					}
					parts.Add(text3);
				}
			}
		}
		return string.Join(" / ", parts);
	}

	private static void Postfix_receiveLeftClick(int x, int y, Billboard __instance)
	{
		try
		{
			FieldInfo field = typeof(Billboard).GetField("dailyQuestBoard", BindingFlags.Instance | BindingFlags.NonPublic);
			if (!(bool)field.GetValue(__instance) && nextSeasonButton.bounds.Contains(x, y))
			{
				ChangeCalNext();
			}
		}
		catch (Exception value)
		{
			monitor_.LogOnce($"Failed in Postfix_receiveLeftClick:\n{value}", LogLevel.Error);
		}
	}

	public static void ChangeCalNext()
	{
		Game1.playSound("shwip");
		showSeasonPlusN++;
		switch (showSeason)
		{
		case Season.Spring:
			showSeason = Season.Summer;
			break;
		case Season.Summer:
			showSeason = Season.Fall;
			break;
		case Season.Fall:
			showSeason = Season.Winter;
			break;
		case Season.Winter:
			showSeason = Season.Spring;
			showYear++;
			break;
		default:
			showSeason = Game1.season;
			showYear = Game1.year;
			Game1.activeClickableMenu = new Billboard();
			return;
		}
		Game1.activeClickableMenu = new FutureCal();
	}

	private static void Postfix_performHoverAction(int x, int y, Billboard __instance)
	{
		try
		{
			FieldInfo field = typeof(Billboard).GetField("dailyQuestBoard", BindingFlags.Instance | BindingFlags.NonPublic);
			if ((bool)field.GetValue(__instance))
			{
				return;
			}
			if (ModEntry.FutureCalOn && nextSeasonButton != null)
			{
				float baseScale = GetBillboardZoom(__instance);
				nextButtonScale = (nextSeasonButton.bounds.Contains(x, y) ? (baseScale + 0.1f) : baseScale);
			}
			if (ModEntry.HbIsLoaded)
			{
				string text = "";
				try
				{
					if (Game1.player != null)
					{
						Type type = ModEntry.hbAPI.GetType().Assembly.GetType("Omegasis.HappyBirthday.HappyBirthdayModCore");
						object value = AccessTools.Field(type, "Instance").GetValue(null);
						object value2 = AccessTools.Field(value.GetType(), "birthdayManager").GetValue(value);
						if ((bool)AccessTools.Method(value2.GetType(), "hasChosenBirthday").Invoke(value2, new object[0]))
						{
							object value3 = AccessTools.Field(value2.GetType(), "playerBirthdayData").GetValue(value2);
							text = (string)AccessTools.Field(value3.GetType(), "BirthdaySeason").GetValue(value3);
						}
					}
				}
				catch (Exception value4)
				{
					monitor_.LogOnce($"Failed in HappyBirthday Patch (3):\n{value4}", LogLevel.Error);
				}
				if (text.ToLower() == Game1.currentSeason)
				{
					return;
				}
			}
			foreach (ClickableTextureComponent calendarDay in __instance.calendarDays)
			{
				if (!calendarDay.bounds.Contains(x, y))
				{
					continue;
				}
				FieldInfo field2 = typeof(Billboard).GetField("hoverText", BindingFlags.Instance | BindingFlags.NonPublic);
				string text2 = (string)field2.GetValue(__instance);
				bool flag = false;
				if (showBday)
				{
					int numberOfChildren = Game1.player.getNumberOfChildren();
					if (numberOfChildren > 0)
					{
						for (int i = 0; i < numberOfChildren; i++)
						{
							WorldDate worldDate = ChildBirthday(i);
							if ((worldDate.Season == Game1.season) & (calendarDay.myID == worldDate.DayOfMonth))
							{
								string name = Game1.player.getChildren()[i].Name;
								string text3 = ((name.Last() == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (name.Last() == 'x' || name.Last() == 'ß' || name.Last() == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", name) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", name));
								text2 = ((text2 == "") ? text3 : (text3 + Environment.NewLine + text2));
								flag = true;
							}
						}
					}
				}
				if (showPlayerBday && ((playerBSeason == Game1.currentSeason) & (calendarDay.myID == playerBDay)))
				{
					string name2 = Game1.player.Name;
					string text4 = ((name2.Last() == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (name2.Last() == 'x' || name2.Last() == 'ß' || name2.Last() == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", name2) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", name2));
					text2 = ((text2 == "") ? text4 : (text4 + Environment.NewLine + text2));
					flag = true;
				}
				if (Game1.player.isMarriedOrRoommates() & showAnni)
				{
					foreach (MultiSpousePatch.SpouseInfo spouse in MultiSpousePatch.GetSpouses(Game1.player))
					{
						if ((Game1.season == spouse.WeddingDate.Season) & (calendarDay.myID == spouse.WeddingDate.DayOfMonth))
						{
							string text5 = ((platonicKrobus & (spouse.SpouseName == "Krobus")) ? ModEntry.RoomieText : ModEntry.AnniText_);
							if (MultiSpousePatch.GetSpouses(Game1.player).Count > 1)
							{
								text5 = text5 + " (" + spouse.SpouseDisplayName + ")";
							}
							text2 = ((text2 == "") ? text5 : (text5 + Environment.NewLine + text2));
							flag = true;
						}
					}
				}
				if (flag)
				{
					field2.SetValue(__instance, text2);
				}
			}
		}
		catch (Exception value5)
		{
			monitor_.LogOnce($"Failed in Postfix_performHoverAction:\n{value5}", LogLevel.Error);
		}
	}

	private static void Postfix_draw(SpriteBatch b, Billboard __instance)
	{
		try
		{
			if ((bool)dailyQuestBoardField.GetValue(__instance))
			{
				return;
			}
			int zoom = GetBillboardZoom(__instance);
			if (ModEntry.FutureCalOn)
			{
				if (prevSeasonButton == null || nextSeasonButton == null)
				{
					UpdateSeasonButtonLayout(__instance);
				}
				b.Draw(Game1.mouseCursors, prevArrowDrawPos, new Rectangle(352, 494, 13, 13), Color.Gray, 0f, Vector2.Zero, zoom, SpriteEffects.None, 1f);
				b.Draw(Game1.mouseCursors, nextArrowDrawPos, new Rectangle(365, 494, 13, 13), Color.White, 0f, Vector2.Zero, nextButtonScale, SpriteEffects.None, 1f);
			}
			float pendantScale = zoom * 0.95f;
			float hatScale = zoom * 0.875f;
			if (Game1.player.isMarriedOrRoommates() & showAnni)
			{
				bool[] array = new bool[28];
				foreach (MultiSpousePatch.SpouseInfo spouse in MultiSpousePatch.GetSpouses(Game1.player))
				{
					if (Game1.season == spouse.WeddingDate.Season)
					{
						int dayOfMonth = spouse.WeddingDate.DayOfMonth;
						int x = ((spouse.SpouseName == "Krobus") ? 11 : ((!(multiplayerRing & spouse.SpouseIsFarmer)) ? 1 : 21));
						if (!array[dayOfMonth - 1])
						{
							b.Draw(ModEntry.PendantTexture, new Vector2(__instance.calendarDays[dayOfMonth - 1].bounds.Right - (int)(9.5f * zoom), __instance.calendarDays[dayOfMonth - 1].bounds.Top + 2), new Rectangle(x, 0, 9, 10), (Game1.dayOfMonth > dayOfMonth) ? (Color.Gray * 0.75f) : Color.White, 0f, Vector2.Zero, pendantScale, SpriteEffects.None, 1f);
							array[dayOfMonth - 1] = true;
						}
					}
				}
			}
			bool[] array2 = new bool[28];
			if (showBday)
			{
				int numberOfChildren = Game1.player.getNumberOfChildren();
				if (numberOfChildren > 0)
				{
					for (int i = 0; i < numberOfChildren; i++)
					{
						WorldDate worldDate = ChildBirthday(i);
						if (worldDate.Season == Game1.season && !array2[worldDate.DayOfMonth - 1])
						{
							Texture2D texture = Game1.temporaryContent.Load<Texture2D>("Characters\\Farmer\\hats");
							b.Draw(texture, new Vector2(__instance.calendarDays[worldDate.DayOfMonth - 1].bounds.Left + 2, __instance.calendarDays[worldDate.DayOfMonth - 1].bounds.Bottom - (int)(11.25f * zoom)), new Rectangle(185, 320, 10, 12), (Game1.dayOfMonth > worldDate.DayOfMonth) ? (Color.Gray * 0.75f) : Color.White, 0f, Vector2.Zero, hatScale, SpriteEffects.None, 1f);
							array2[worldDate.DayOfMonth - 1] = true;
						}
					}
				}
			}
			if (showPlayerBday && ((playerBDay >= 1) & (playerBDay <= 28) & (playerBSeason == Game1.currentSeason)) && !array2[playerBDay - 1])
			{
				Texture2D texture2 = Game1.temporaryContent.Load<Texture2D>("Characters\\Farmer\\hats");
				b.Draw(texture2, new Vector2(__instance.calendarDays[playerBDay - 1].bounds.Left + 2, __instance.calendarDays[playerBDay - 1].bounds.Bottom - (int)(11.25f * zoom)), new Rectangle(185, 320, 10, 12), (Game1.dayOfMonth > playerBDay) ? (Color.Gray * 0.75f) : Color.White, 0f, Vector2.Zero, hatScale, SpriteEffects.None, 1f);
			}
			if (!IsAndroid)
			{
				__instance.drawMouse(b);
				string text = (string)hoverTextField.GetValue(__instance);
				if (text.Length > 0)
				{
					IClickableMenu.drawHoverText(b, text, Game1.dialogueFont, 0, 0, -1, (string)null, -1, (string[])null, (Item)null, 0, (string)null, -1, -1, -1, 1f, (CraftingRecipe)null, (IList<Item>)null, (Texture2D)null, (Rectangle?)null, (Color?)null, (Color?)null, 1f, -1, -1);
				}
			}
		}
		catch (Exception value)
		{
			monitor_.LogOnce($"Failed in Postfix_draw:\n{value}", LogLevel.Error);
		}
	}

	public static WorldDate ChildBirthday(int i)
	{
		if (Game1.player.getChildren()[i].Birthday_Day == 0)
		{
			WorldDate worldDate = new WorldDate(Game1.Date);
			worldDate.TotalDays -= Game1.player.getChildren()[i].daysOld.Value;
			return worldDate;
		}
		WorldDate worldDate2 = new WorldDate(Game1.Date);
		worldDate2.DayOfMonth = Game1.player.getChildren()[i].Birthday_Day;
		worldDate2.SeasonKey = Game1.player.getChildren()[i].Birthday_Season;
		return worldDate2;
	}
}
