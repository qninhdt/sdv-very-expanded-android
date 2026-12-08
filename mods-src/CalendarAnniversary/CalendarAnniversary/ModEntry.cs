using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CalendarAnniversary.Framework;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;

namespace CalendarAnniversary;

public class ModEntry : Mod
{
	public IModHelper modHelper;

	private ModConfig config_;

	private IDictionary<string, string> data;

	private static Texture2D pendantTexture;

	private static string anniText_;

	private static bool hbIsLoaded;

	private static bool futureCalOn;

	public static object hbAPI;

	public static Texture2D PendantTexture
	{
		get
		{
			return pendantTexture;
		}
		set
		{
			pendantTexture = value;
		}
	}

	public static string AnniText_
	{
		get
		{
			return anniText_;
		}
		set
		{
			anniText_ = value;
		}
	}

	public static string RoomieText { get; set; }

	public static bool HbIsLoaded
	{
		get
		{
			return hbIsLoaded;
		}
		set
		{
			hbIsLoaded = value;
		}
	}

	public static bool FutureCalOn
	{
		get
		{
			return futureCalOn;
		}
		set
		{
			futureCalOn = value;
		}
	}

	public override void Entry(IModHelper helper)
	{
		modHelper = helper;
		config_ = helper.ReadConfig<ModConfig>();
		futureCalOn = config_.FutureCalOn;
		data = helper.ModContent.Load<Dictionary<string, string>>("assets/greentodd-anni.json");
		pendantTexture = helper.ModContent.Load<Texture2D>("assets/anni_sprites.png");
		CalendarPatch.Create(base.ModManifest.UniqueID, base.Monitor, config_);
		helper.Events.GameLoop.SaveLoaded += OnGameLoad;
		if (futureCalOn)
		{
			helper.Events.Input.ButtonPressed += OnButtonPressed;
		}
		hbIsLoaded = base.Helper.ModRegistry.IsLoaded("Omegasis.HappyBirthday");
		if (hbIsLoaded)
		{
			helper.Events.Display.MenuChanged += HB_OnMenuChanged;
			helper.Events.GameLoop.GameLaunched += HB_GameLaunched;
		}
	}

	private void OnButtonPressed(object sender, ButtonPressedEventArgs e)
	{
		if (!Context.IsWorldReady || Game1.activeClickableMenu == null)
		{
			return;
		}
		if (Game1.activeClickableMenu.GetType().Name == "FutureCal")
		{
			if (e.Button == SButton.RightTrigger)
			{
				FutureCal.ChangeCalNext();
			}
			if (e.Button == SButton.LeftTrigger)
			{
				FutureCal.ChangeCalPrev();
			}
		}
		else if (Game1.activeClickableMenu.GetType().Name == "Billboard")
		{
			FieldInfo field = typeof(Billboard).GetField("dailyQuestBoard", BindingFlags.Instance | BindingFlags.NonPublic);
			if (!(bool)field.GetValue(Game1.activeClickableMenu) && e.Button == SButton.RightTrigger)
			{
				CalendarPatch.ChangeCalNext();
			}
		}
	}

	private void OnGameLoad(object sender, SaveLoadedEventArgs e)
	{
		var trAnni = base.Helper.Translation.Get("anniversary.wedding");
		var trRoomie = base.Helper.Translation.Get("anniversary.roommate");
		if (trAnni.HasValue() && trRoomie.HasValue())
		{
			anniText_ = trAnni.ToString();
			RoomieText = trRoomie.ToString();
		}
		else
		{
			string key = "Anniversary_" + LocalizedContentManager.CurrentLanguageCode;
			string key2 = "Roommate_" + LocalizedContentManager.CurrentLanguageCode;
			try
			{
				anniText_ = data[key];
				RoomieText = data[key2];
			}
			catch
			{
				anniText_ = "Wedding Anniversary";
				RoomieText = "Roommate Anniversary";
			}
		}
		if (!config_.LogDatesToConsole)
		{
			return;
		}
		if (Game1.player.isMarriedOrRoommates())
		{
			foreach (MultiSpousePatch.SpouseInfo spouse in MultiSpousePatch.GetSpouses(Game1.player))
			{
				try
				{
					IMonitor monitor = base.Monitor;
					string[] obj2 = new string[7]
					{
						"Anniversary (",
						spouse.SpouseName,
						"): ",
						spouse.WeddingDate.SeasonKey.ToUpper()[0].ToString(),
						null,
						null,
						null
					};
					string seasonKey = spouse.WeddingDate.SeasonKey;
					obj2[4] = seasonKey.Substring(1, seasonKey.Length - 1);
					obj2[5] = " ";
					obj2[6] = spouse.WeddingDate.DayOfMonth.ToString();
					monitor.Log(string.Concat(obj2), LogLevel.Info);
				}
				catch
				{
					IMonitor monitor2 = base.Monitor;
					string[] obj4 = new string[5]
					{
						"Anniversary: ",
						spouse.WeddingDate.SeasonKey.ToUpper()[0].ToString(),
						null,
						null,
						null
					};
					string seasonKey = spouse.WeddingDate.SeasonKey;
					obj4[2] = seasonKey.Substring(1, seasonKey.Length - 1);
					obj4[3] = " ";
					obj4[4] = spouse.WeddingDate.DayOfMonth.ToString();
					monitor2.Log(string.Concat(obj4), LogLevel.Info);
				}
			}
		}
		int numberOfChildren = Game1.player.getNumberOfChildren();
		if (numberOfChildren > 0)
		{
			for (int i = 0; i < numberOfChildren; i++)
			{
				WorldDate worldDate = CalendarPatch.ChildBirthday(i);
				IMonitor monitor3 = base.Monitor;
				string[] obj5 = new string[9]
				{
					"Child ",
					(i + 1).ToString(),
					": ",
					Game1.player.getChildren()[i].Name,
					" | Birthday: ",
					worldDate.SeasonKey.ToUpper()[0].ToString(),
					null,
					null,
					null
				};
				string seasonKey = worldDate.SeasonKey;
				obj5[6] = seasonKey.Substring(1, seasonKey.Length - 1);
				obj5[7] = " ";
				obj5[8] = worldDate.DayOfMonth.ToString();
				monitor3.Log(string.Concat(obj5), LogLevel.Info);
			}
		}
	}

	private void HB_GameLaunched(object sender, GameLaunchedEventArgs e)
	{
		hbAPI = base.Helper.ModRegistry.GetApi("Omegasis.HappyBirthday");
	}

	private void HB_OnMenuChanged(object sender, MenuChangedEventArgs e)
	{
		if (e.NewMenu == null || !((CalendarPatch.showAnni | CalendarPatch.showBday) & (e.NewMenu.GetType().Name == "Billboard")))
		{
			return;
		}
		string text = "";
		try
		{
			if (Game1.player != null)
			{
				Type type = hbAPI.GetType().Assembly.GetType("Omegasis.HappyBirthday.HappyBirthdayModCore");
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
			base.Monitor.LogOnce($"Failed in HappyBirthday Patch (1):\n{value4}", LogLevel.Error);
		}
		if (text.ToLower() != Game1.currentSeason)
		{
			return;
		}
		try
		{
			Billboard billboard = (Billboard)e.NewMenu;
			FieldInfo field = typeof(Billboard).GetField("dailyQuestBoard", BindingFlags.Instance | BindingFlags.NonPublic);
			if ((bool)field.GetValue(billboard))
			{
				return;
			}
			Texture2D texture2D = new Texture2D(Game1.graphics.GraphicsDevice, 1, 1);
			texture2D.SetData(new Color[1]
			{
				new Color(0, 0, 0, 1)
			});
			if (CalendarPatch.showAnni & Game1.player.isMarriedOrRoommates())
			{
				foreach (MultiSpousePatch.SpouseInfo spouse in MultiSpousePatch.GetSpouses(Game1.player))
				{
					if (Game1.season == spouse.WeddingDate.Season)
					{
						int dayOfMonth = spouse.WeddingDate.DayOfMonth;
						string text2 = ((CalendarPatch.platonicKrobus & (spouse.SpouseName == "Krobus")) ? RoomieText : AnniText_);
						if (MultiSpousePatch.GetSpouses(Game1.player).Count > 1)
						{
							text2 = text2 + " (" + spouse.SpouseDisplayName + ")";
						}
						Rectangle bounds = new Rectangle(Game1.activeClickableMenu.xPositionOnScreen + 152 + (dayOfMonth - 1) % 7 * 32 * 4, Game1.activeClickableMenu.yPositionOnScreen + 200 + (dayOfMonth - 1) / 7 * 32 * 4, 124, 124);
						billboard.calendarDays.Add(new ClickableTextureComponent("", bounds, "", text2, texture2D, new Rectangle(0, 0, 124, 124), 1f));
					}
				}
			}
			if (!CalendarPatch.showBday)
			{
				return;
			}
			int numberOfChildren = Game1.player.getNumberOfChildren();
			if (numberOfChildren <= 0)
			{
				return;
			}
			for (int i = 0; i < numberOfChildren; i++)
			{
				WorldDate worldDate = CalendarPatch.ChildBirthday(i);
				if (worldDate.Season.Equals(Game1.currentSeason))
				{
					string name = Game1.player.getChildren()[i].Name;
					string hoverText = ((name.Last() == 's' || (LocalizedContentManager.CurrentLanguageCode == LocalizedContentManager.LanguageCode.de && (name.Last() == 'x' || name.Last() == 'ß' || name.Last() == 'z'))) ? Game1.content.LoadString("Strings\\UI:Billboard_SBirthday", name) : Game1.content.LoadString("Strings\\UI:Billboard_Birthday", name));
					Rectangle bounds2 = new Rectangle(Game1.activeClickableMenu.xPositionOnScreen + 152 + (worldDate.DayOfMonth - 1) % 7 * 32 * 4, Game1.activeClickableMenu.yPositionOnScreen + 200 + (worldDate.DayOfMonth - 1) / 7 * 32 * 4, 124, 124);
					billboard.calendarDays.Add(new ClickableTextureComponent("", bounds2, "", hoverText, texture2D, new Rectangle(0, 0, 124, 124), 1f));
				}
			}
		}
		catch (Exception value5)
		{
			base.Monitor.LogOnce($"Failed in HappyBirthday Patch (2):\n{value5}", LogLevel.Error);
		}
	}
}
