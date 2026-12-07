using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Common.Integrations;
using Common.Utilities;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SocialPageOrderRedux.UI;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Menus;

namespace SocialPageOrderRedux;

public class ModEntry : Mod
{
	public static ModConfig Config;

	public static IMonitor SMonitor;

	public static IModHelper SHelper;

	public static readonly Rectangle buttonTextureSource = new Rectangle(162, 440, 16, 16);

	private const int buttonXOffset = -16;

	private const int talkedXOffset = -36;

	private const int talkedYOffset = 80;

	private const int dropdownYOffset = -28;

	private const int buttonId = 231445356;

	private const int MobileToolbarHeight = 68;

	private static bool IsAndroid => Constants.TargetPlatform == GamePlatform.Android;

	private static readonly PerScreen<int> androidDropdownX = new PerScreen<int>(() => 0);

	private static readonly PerScreen<int> androidDropdownY = new PerScreen<int>(() => 0);

	private static readonly PerScreen<Rectangle> clearSearchBounds = new PerScreen<Rectangle>(() => Rectangle.Empty);

	private static readonly FieldInfo socialMainBoxField = AccessTools.Field(typeof(SocialPage), "mainBox");

	private static readonly FieldInfo socialSlotsYStartField = AccessTools.Field(typeof(SocialPage), "slotsYStart");

	private static readonly FieldInfo socialSlotHeightField = AccessTools.Field(typeof(SocialPage), "slotHeight");

	private static readonly FieldInfo socialNewScrollbarField = AccessTools.Field(typeof(SocialPage), "newScrollbar");

	private static readonly FieldInfo socialScrollAreaField = AccessTools.Field(typeof(SocialPage), "scrollArea");

	private static readonly FieldInfo socialHoverTextField = AccessTools.Field(typeof(SocialPage), "hoverText");

	public static readonly PerScreen<MyOptionsDropDown> dropDown = new PerScreen<MyOptionsDropDown>();

	public static readonly PerScreen<ClickableTextureComponent> button = new PerScreen<ClickableTextureComponent>();

	private static readonly PerScreen<string> lastFilterString = new PerScreen<string>(() => "");

	private static readonly PerScreen<TextBox> filterField = new PerScreen<TextBox>();

	private static SocialPageFilter talkedFilter;

	private static SocialPageFilter giftedFilter;

	private static SocialPageFilter maxFriendFilter;

	private static SocialPageFilter unmetFilter;

	internal static readonly List<SocialPageFilter> filters = new List<SocialPageFilter>();

	private static readonly PerScreen<List<SocialPage.SocialEntry>> allEntries = new PerScreen<List<SocialPage.SocialEntry>>(() => new List<SocialPage.SocialEntry>());

	private static bool WasModEnabled = false;

	private static readonly PerScreen<bool> isInGameMenuLeftClick = new PerScreen<bool>(() => false);

	private static IBetterGameMenuApi BetterGameMenuAPI;

	public static int CurrentSort
	{
		get
		{
			return PerPlayerConfig.LoadConfigOption(Game1.player, "FlyingTNT.SocialPageOrderRedux.CurrentSort", 0);
		}
		set
		{
			PerPlayerConfig.SaveConfigOption(Game1.player, "FlyingTNT.SocialPageOrderRedux.CurrentSort", value);
		}
	}

	public override void Entry(IModHelper helper)
	{
		Config = base.Helper.ReadConfig<ModConfig>();
		WasModEnabled = Config.EnableMod;
		helper.Events.GameLoop.GameLaunched += GameLoop_GameLaunched;
		if (Config.EnableMod)
		{
			SMonitor = base.Monitor;
			SHelper = base.Helper;
			helper.Events.Input.ButtonsChanged += Input_ButtonsChanged;
			helper.Events.Display.MenuChanged += Display_MenuChanged;
			helper.Events.Content.LocaleChanged += Content_LocaleChanged;
			helper.Events.Content.AssetRequested += Content_AssetRequested;
			Harmony harmony = new Harmony(base.ModManifest.UniqueID);
			harmony.Patch(AccessTools.Constructor(typeof(SocialPage), new Type[4]
			{
				typeof(int),
				typeof(int),
				typeof(int),
				typeof(int)
			}), null, new HarmonyMethod(typeof(ModEntry), "SocialPage_Constructor_Postfix"));
			harmony.Patch(AccessTools.Method(typeof(IClickableMenu), "receiveKeyPress"), new HarmonyMethod(typeof(ModEntry), "SocialPage_recieveKeyPress_Prefix"));
			harmony.Patch(AccessTools.Method(typeof(GameMenu), "receiveKeyPress"), new HarmonyMethod(typeof(ModEntry), "GameMenu_recieveKeyPress_Prefix"));
			harmony.Patch(AccessTools.Method(typeof(SocialPage), "receiveLeftClick"), new HarmonyMethod(typeof(ModEntry), "SocialPage_receiveLeftClick_Prefix"));
			harmony.Patch(AccessTools.Method(typeof(SocialPage), "leftClickHeld"), new HarmonyMethod(typeof(ModEntry), "SocialPage_leftClickHeld_Prefix"));
			harmony.Patch(AccessTools.Method(typeof(SocialPage), "releaseLeftClick"), new HarmonyMethod(typeof(ModEntry), "SocialPage_releaseLeftClick_Prefix"));
			harmony.Patch(AccessTools.Method(typeof(SocialPage), "performHoverAction"), null, new HarmonyMethod(typeof(ModEntry), "SocialPage_performHoverAction_Postfix"));
			harmony.Patch(AccessTools.Method(typeof(SocialPage), "FindSocialCharacters"), null, new HarmonyMethod(typeof(ModEntry), "SocialPage_FindSocialCharacters_Postfix"));
			if (IsAndroid)
			{
				harmony.Patch(AccessTools.Method(typeof(SocialPage), "draw", new Type[1] { typeof(SpriteBatch) }), new HarmonyMethod(typeof(ModEntry), "SocialPage_draw_Prefix"), new HarmonyMethod(typeof(ModEntry), "SocialPage_draw_Postfix"));
			}
			else
			{
				harmony.Patch(AccessTools.Method(typeof(SocialPage), "draw", new Type[1] { typeof(SpriteBatch) }), null, null, new HarmonyMethod(typeof(ModEntry), "SocialPage_draw_Transpiler"));
			}
			harmony.Patch(AccessTools.Method(typeof(IClickableMenu), "populateClickableComponentList"), null, new HarmonyMethod(typeof(ModEntry), "IClickableMenu_populateClickableComponentList_Postfix"));
			harmony.Patch(AccessTools.Method(typeof(IClickableMenu), "gameWindowSizeChanged"), null, new HarmonyMethod(typeof(ModEntry), "ICLickableMenu_gameWindowSizeChanged_Postfix"));
			harmony.Patch(AccessTools.Method(typeof(IClickableMenu), "readyToClose"), null, new HarmonyMethod(typeof(ModEntry), "IClickableMenu_readyToClose_Postfix"));
			harmony.Patch(AccessTools.Method(typeof(GameMenu), "changeTab"), null, new HarmonyMethod(typeof(ModEntry), "GameMenu_changeTab_Postfix"));
			harmony.Patch(AccessTools.Method(typeof(GameMenu), "receiveLeftClick"), new HarmonyMethod(typeof(ModEntry), "GameMenu_receiveLeftClick_Prefix"), new HarmonyMethod(typeof(ModEntry), "GameMenu_receiveLeftClick_Postfix"));
		}
	}

	private void GameLoop_GameLaunched(object sender, GameLaunchedEventArgs e)
	{
		talkedFilter = new SocialPageFilter(0, 0, new Filters.TalkedFilter(), OnFilterClicked);
		giftedFilter = new SocialPageFilter(0, 0, new Filters.GiftedFilter(), OnFilterClicked);
		maxFriendFilter = new SocialPageFilter(0, 0, new Filters.MaxedFriendshipFilter(), OnFilterClicked);
		unmetFilter = new SocialPageFilter(0, 0, new Filters.UnmetFilter(), OnFilterClicked);
		filters.Add(talkedFilter);
		filters.Add(giftedFilter);
		filters.Add(maxFriendFilter);
		filters.Add(unmetFilter);
		BetterGameMenuAPI = SHelper.ModRegistry.GetApi<IBetterGameMenuApi>("leclair.bettergamemenu");
		if (BetterGameMenuAPI != null)
		{
			BetterGameMenuAPI.OnTabChanged(BetterGameMenuChangeTab);
			BetterGameMenuAPI.OnMenuCreated(BetterGameMenuMenuCreated);
			BetterGameMenuAPI.OnPageReadyToClose(BetterGameMenuPageReadyToClose);
			BetterGameMenuAPI.OnPageCreated(BetterGameMenuPageCreated);
		}
		IGenericModConfigMenuApi api = base.Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
		if (api != null)
		{
			api.Register(base.ModManifest, delegate
			{
				Config = new ModConfig();
			}, delegate
			{
				base.Helper.WriteConfig(Config);
			});
			api.AddBoolOption(base.ModManifest, () => Config.EnableMod, delegate(bool value)
			{
				Config.EnableMod = value;
			}, () => SHelper.Translation.Get("GMCM-EnableMod"));
			api.AddKeybindList(base.ModManifest, () => Config.prevButton, delegate(KeybindList value)
			{
				Config.prevButton = value;
			}, () => SHelper.Translation.Get("GMCM-PreviousSortKey"));
			api.AddKeybindList(base.ModManifest, () => Config.nextButton, delegate(KeybindList value)
			{
				Config.nextButton = value;
			}, () => SHelper.Translation.Get("GMCM-NextSortKey"));
			api.AddKeybindList(base.ModManifest, () => Config.toggleShowTalked, delegate(KeybindList value)
			{
				Config.toggleShowTalked = value;
			}, () => SHelper.Translation.Get("GMCM-ToggleShowTalkedKey"));
			api.AddKeybindList(base.ModManifest, () => Config.toggleShowGifted, delegate(KeybindList value)
			{
				Config.toggleShowGifted = value;
			}, () => SHelper.Translation.Get("GMCM-ToggleShowGiftedKey"));
			api.AddKeybindList(base.ModManifest, () => Config.toggleShowMaxFriendship, delegate(KeybindList value)
			{
				Config.toggleShowMaxFriendship = value;
			}, () => SHelper.Translation.Get("GMCM-ToggleShowMaxFriendshipKey"));
			api.AddKeybindList(base.ModManifest, () => Config.toggleShowUnmet, delegate(KeybindList value)
			{
				Config.toggleShowUnmet = value;
			}, () => SHelper.Translation.Get("GMCM-ToggleShowUnmetKey"));
			api.AddBoolOption(base.ModManifest, () => Config.UseFilter, delegate(bool value)
			{
				Config.UseFilter = value;
				InitElements();
			}, () => SHelper.Translation.Get("GMCM-UseFilter"));
			api.AddBoolOption(base.ModManifest, () => Config.UseButton, delegate(bool value)
			{
				Config.UseButton = value;
				InitElements();
			}, () => SHelper.Translation.Get("GMCM-UseButton"));
			api.AddBoolOption(base.ModManifest, () => Config.UseDropdown, delegate(bool value)
			{
				Config.UseDropdown = value;
				InitElements();
			}, () => SHelper.Translation.Get("GMCM-UseDropdown"));
			api.AddBoolOption(base.ModManifest, () => Config.UseShowTalked, delegate(bool value)
			{
				Config.UseShowTalked = value;
				InitElements();
			}, () => SHelper.Translation.Get("GMCM-UseShowTalked"));
			api.AddBoolOption(base.ModManifest, () => Config.UseShowGifted, delegate(bool value)
			{
				Config.UseShowGifted = value;
				InitElements();
			}, () => SHelper.Translation.Get("GMCM-UseShowGifted"));
			api.AddBoolOption(base.ModManifest, () => Config.UseShowMaxFriendship, delegate(bool value)
			{
				Config.UseShowMaxFriendship = value;
				InitElements();
			}, () => SHelper.Translation.Get("GMCM-UseShowMaxFriendship"));
			api.AddBoolOption(base.ModManifest, () => Config.UseShowUnmet, delegate(bool value)
			{
				Config.UseShowUnmet = value;
				InitElements();
			}, () => SHelper.Translation.Get("GMCM-UseShowUnmet"));
			api.AddBoolOption(base.ModManifest, () => Config.SearchBarAutoFocus, delegate(bool value)
			{
				Config.SearchBarAutoFocus = value;
			}, () => SHelper.Translation.Get("GMCM-AutoFocusSearch"));
			api.AddNumberOption(base.ModManifest, () => Config.ButtonOffsetX, delegate(int value)
			{
				Config.ButtonOffsetX = value;
			}, () => SHelper.Translation.Get("GMCM-ButtonOffsetX"));
			api.AddNumberOption(base.ModManifest, () => Config.ButtonOffsetY, delegate(int value)
			{
				Config.ButtonOffsetY = value;
			}, () => SHelper.Translation.Get("GMCM-ButtonOffsetY"));
			api.AddNumberOption(base.ModManifest, () => Config.DropdownOffsetX, delegate(int value)
			{
				Config.DropdownOffsetX = value;
			}, () => SHelper.Translation.Get("GMCM-DropdownOffsetX"));
			api.AddNumberOption(base.ModManifest, () => Config.DropdownOffsetY, delegate(int value)
			{
				Config.DropdownOffsetY = value;
			}, () => SHelper.Translation.Get("GMCM-DropdownOffsetY"));
			api.AddNumberOption(base.ModManifest, () => Config.FilterOffsetX, delegate(int value)
			{
				Config.FilterOffsetX = value;
			}, () => SHelper.Translation.Get("GMCM-FilterOffsetX"));
			api.AddNumberOption(base.ModManifest, () => Config.FilterOffsetY, delegate(int value)
			{
				Config.FilterOffsetY = value;
			}, () => SHelper.Translation.Get("GMCM-FilterOffsetY"));
			api.AddNumberOption(base.ModManifest, () => Config.TalkedOffsetX, delegate(int value)
			{
				Config.TalkedOffsetX = value;
			}, () => SHelper.Translation.Get("GMCM-TalkedOffsetX"));
			api.AddNumberOption(base.ModManifest, () => Config.TalkedOffsetY, delegate(int value)
			{
				Config.TalkedOffsetY = value;
			}, () => SHelper.Translation.Get("GMCM-TalkedOffsetY"));
		}
	}

	private void Input_ButtonsChanged(object sender, ButtonsChangedEventArgs e)
	{
		if (!WasModEnabled || !(GetGameMenuPage(Game1.activeClickableMenu) is SocialPage socialPage))
		{
			return;
		}
		if (Config.prevButton.JustPressed())
		{
			DecrementSort();
		}
		else if (Config.nextButton.JustPressed())
		{
			IncrementSort();
		}
		if (!Config.UseFilter || !filterField.Value.Selected)
		{
			if (Config.UseShowGifted && Config.toggleShowGifted.JustPressed())
			{
				giftedFilter.IsFiltering = !giftedFilter.IsFiltering;
				ApplyFilter(socialPage, keepPosition: true);
			}
			if (Config.UseShowTalked && Config.toggleShowTalked.JustPressed())
			{
				talkedFilter.IsFiltering = !talkedFilter.IsFiltering;
				ApplyFilter(socialPage, keepPosition: true);
			}
			if (Config.UseShowMaxFriendship && Config.toggleShowMaxFriendship.JustPressed())
			{
				maxFriendFilter.IsFiltering = !maxFriendFilter.IsFiltering;
				ApplyFilter(socialPage, keepPosition: true);
			}
			if (Config.UseShowUnmet && Config.toggleShowUnmet.JustPressed())
			{
				unmetFilter.IsFiltering = !unmetFilter.IsFiltering;
				ApplyFilter(socialPage, keepPosition: true);
			}
		}
	}

	private void Display_MenuChanged(object sender, MenuChangedEventArgs e)
	{
		if (Config.UseFilter && filterField.Value != null && !(e.OldMenu is ProfileMenu) && !(e.NewMenu is ProfileMenu) && (!(e.OldMenu is GameMenu) || !(e.NewMenu is GameMenu)))
		{
			SMonitor.Log("Clearing the filter field.");
			filterField.Value.Text = "";
		}
	}

	public static void Content_LocaleChanged(object sender, LocaleChangedEventArgs args)
	{
		if (dropDown.Value != null)
		{
			dropDown.Value.dropDownDisplayOptions.Clear();
			dropDown.Value.dropDownOptions.Clear();
			for (int i = 0; i < 4; i++)
			{
				dropDown.Value.dropDownDisplayOptions.Add(SHelper.Translation.Get($"sort-{i}"));
				dropDown.Value.dropDownOptions.Add(SHelper.Translation.Get($"sort-{i}"));
			}
			dropDown.Value.RecalculateBounds();
		}
	}

	public static void Content_AssetRequested(object sender, AssetRequestedEventArgs args)
	{
		if (args.NameWithoutLocale.IsEquivalentTo("Mods/FlyingTNT.SocialPageOrderRedux/MaxHeartsIcon"))
		{
			args.LoadFromModFile<Texture2D>("assets/MaxHeartsIcon.png", AssetLoadPriority.Medium);
		}
		else if (args.NameWithoutLocale.IsEquivalentTo("Mods/FlyingTNT.SocialPageOrderRedux/UnmetIcon"))
		{
			args.LoadFromModFile<Texture2D>("assets/UnmetIcon.png", AssetLoadPriority.Medium);
		}
	}

	public static void BetterGameMenuMenuCreated(IClickableMenu menu)
	{
		try
		{
			InitElements();
		}
		catch (Exception value)
		{
			SMonitor.Log($"Failed in {"BetterGameMenuMenuCreated"}: {value}", LogLevel.Error);
		}
	}

	public static void SocialPage_Constructor_Postfix(SocialPage __instance)
	{
		if (Config.EnableMod)
		{
			InitElements();
			if (IsAndroid)
			{
				ApplyAndroidToolbarLayout(__instance);
			}
			UpdateElementPositions(__instance);
		}
	}

	private static void ApplyAndroidToolbarLayout(SocialPage page)
	{
		try
		{
			if (socialMainBoxField == null || socialSlotsYStartField == null || socialSlotHeightField == null || socialNewScrollbarField == null || socialScrollAreaField == null)
			{
				return;
			}
			Rectangle mainBox = (Rectangle)socialMainBoxField.GetValue(page);
			int contentTopY = mainBox.Y + 16 + MobileToolbarHeight;
			int contentHeight = Math.Max(140, mainBox.Height - 28 - MobileToolbarHeight);
			int newSlotsOnPage = Math.Max(1, contentHeight / 108);
			int newSlotHeight = Math.Max(96, contentHeight / newSlotsOnPage);
			int newSlotsYStart = 16 + MobileToolbarHeight + Math.Max(24, (newSlotHeight - 68) / 2);

			SocialPage.slotsOnPage = newSlotsOnPage;
			socialSlotHeightField.SetValue(page, newSlotHeight);
			socialSlotsYStartField.SetValue(page, newSlotsYStart);

			int scrollbarHeight = Math.Max(80, mainBox.Height - 32 - MobileToolbarHeight - 4);
			MobileScrollbar newSb = new MobileScrollbar(mainBox.X + mainBox.Width - 60, contentTopY + 4, 96, scrollbarHeight);
			int maxY = Math.Max(0, (page.sprites.Count - newSlotsOnPage) * newSlotHeight);
			Rectangle clipRect = new Rectangle(mainBox.X + 16, contentTopY, mainBox.Width - 32, contentHeight);
			MobileScrollbox newSa = new MobileScrollbox(mainBox.X, contentTopY, mainBox.Width - 64, contentHeight, maxY, clipRect, newSb);

			socialNewScrollbarField.SetValue(page, newSb);
			socialScrollAreaField.SetValue(page, newSa);
			page.updateSlots();
		}
		catch (Exception ex)
		{
			SMonitor.Log($"Failed in ApplyAndroidToolbarLayout: {ex}", LogLevel.Error);
		}
	}

	private static void SyncAndroidScrollBounds(SocialPage page, bool resetToTop)
	{
		try
		{
			if (!IsAndroid || socialScrollAreaField == null || socialSlotHeightField == null)
			{
				return;
			}
			MobileScrollbox scrollArea = socialScrollAreaField.GetValue(page) as MobileScrollbox;
			if (scrollArea == null)
			{
				return;
			}
			int slotHeight = (int)socialSlotHeightField.GetValue(page);
			int maxY = Math.Max(0, (page.sprites.Count - SocialPage.slotsOnPage) * slotHeight);
			scrollArea.setMaxYOffset(maxY);
			if (resetToTop || scrollArea.yOffsetForScroll < -maxY)
			{
				scrollArea.setYOffsetForScroll(0);
			}
		}
		catch (Exception ex)
		{
			SMonitor.Log($"Failed in SyncAndroidScrollBounds: {ex}", LogLevel.Error);
		}
	}

	public static void SocialPage_FindSocialCharacters_Postfix(List<SocialPage.SocialEntry> __result)
	{
		allEntries.Value.Clear();
		allEntries.Value.AddRange(__result);
		ApplyFilter(__result);
		__result.Sort(GetSort());
	}

	public static void IClickableMenu_populateClickableComponentList_Postfix(IClickableMenu __instance)
	{
		if (Config.EnableMod && __instance is SocialPage)
		{
			if (Config.UseButton)
			{
				__instance.allClickableComponents.Add(button.Value);
			}
			__instance.allClickableComponents.AddRange(filters.Where((SocialPageFilter filter) => filter.IsEnabled));
		}
	}

	public static void ICLickableMenu_gameWindowSizeChanged_Postfix(IClickableMenu __instance)
	{
		if (__instance is SocialPage page)
		{
			UpdateElementPositions(page);
		}
	}

	public static IEnumerable<CodeInstruction> SocialPage_draw_Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		SMonitor.Log("Transpiling SocialPage.draw");
		List<CodeInstruction> list = new List<CodeInstruction>(instructions);
		int num = list.FindLastIndex((CodeInstruction ci) => ci.opcode == OpCodes.Call && (MethodInfo)ci.operand == AccessTools.Method(typeof(IClickableMenu), "drawTextureBox", new Type[11]
		{
			typeof(SpriteBatch),
			typeof(Texture2D),
			typeof(Rectangle),
			typeof(int),
			typeof(int),
			typeof(int),
			typeof(int),
			typeof(Color),
			typeof(float),
			typeof(bool),
			typeof(float)
		}));
		if (num > -1)
		{
			SMonitor.Log("Inserting dropdown draw method");
			list.Insert(num + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ModEntry), "DrawDropDown")));
			list.Insert(num + 1, new CodeInstruction(OpCodes.Ldarg_1));
			list.Insert(num + 1, new CodeInstruction(OpCodes.Ldarg_0));
		}
		return list.AsEnumerable();
	}

	public static bool SocialPage_draw_Prefix(SocialPage __instance, SpriteBatch b)
	{
		if (!Config.EnableMod)
		{
			return true;
		}
		try
		{
			if (Config.UseFilter && filterField.Value != null)
			{
				string currentText = filterField.Value.Text ?? "";
				if (currentText != lastFilterString.Value)
				{
					ApplyFilter(__instance);
				}
			}
			if (__instance.sprites.Count == 0)
			{
				Rectangle mainBox = socialMainBoxField != null
					? (Rectangle)socialMainBoxField.GetValue(__instance)
					: new Rectangle(__instance.xPositionOnScreen, __instance.yPositionOnScreen, __instance.width, __instance.height);
				IClickableMenu.drawTextureBox(b, mainBox.X, mainBox.Y, mainBox.Width, mainBox.Height, Color.White);
				string emptyMsg = "No matching villagers";
				Vector2 msgSize = Game1.dialogueFont.MeasureString(emptyMsg);
				Utility.drawTextWithShadow(
					b,
					emptyMsg,
					Game1.dialogueFont,
					new Vector2(mainBox.X + (mainBox.Width - msgSize.X) / 2f, mainBox.Y + MobileToolbarHeight + (mainBox.Height - MobileToolbarHeight - msgSize.Y) / 2f),
					Game1.textColor * 0.7f);
				DrawDropDown(__instance, b);
				return false;
			}
			if (__instance.slotPosition < 0 || __instance.slotPosition >= __instance.sprites.Count)
			{
				__instance.slotPosition = 0;
			}
		}
		catch (Exception ex)
		{
			SMonitor.Log($"Failed in SocialPage_draw_Prefix: {ex}", LogLevel.Error);
		}
		return true;
	}

	public static void SocialPage_draw_Postfix(SocialPage __instance, SpriteBatch b)
	{
		if (Config.EnableMod)
		{
			DrawDropDown(__instance, b);
		}
	}

	public static void DrawDropDown(SocialPage page, SpriteBatch b)
	{
		if (!Config.EnableMod)
		{
			return;
		}
		try
		{
			if (IsAndroid)
			{
				int dividerY = page.yPositionOnScreen + 16 + MobileToolbarHeight - 6;
				b.Draw(Game1.staminaRect, new Rectangle(page.xPositionOnScreen + 16, dividerY, page.width - 32, 4), new Color(185, 114, 59));
				b.Draw(Game1.staminaRect, new Rectangle(page.xPositionOnScreen + 16, dividerY + 4, page.width - 32, 2), new Color(252, 210, 140) * 0.65f);
			}
			if (Config.UseButton && button.Value != null)
			{
				if (IsAndroid)
				{
					Rectangle br = button.Value.bounds;
					IClickableMenu.drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), br.X, br.Y, br.Width, br.Height, Color.White, 3f, drawShadow: false);
					int iconSize = 36;
					b.Draw(Game1.mouseCursors, new Rectangle(br.X + (br.Width - iconSize) / 2, br.Y + (br.Height - iconSize) / 2, iconSize, iconSize), buttonTextureSource, Color.White);
				}
				else
				{
					button.Value.draw(b);
				}
			}
			if (Config.UseFilter && filterField.Value != null)
			{
				filterField.Value.Draw(b);
				if (IsAndroid)
				{
					if (string.IsNullOrEmpty(filterField.Value.Text))
					{
						float phH = Game1.smallFont.MeasureString("Search...").Y;
						b.DrawString(Game1.smallFont, "Search...", new Vector2(filterField.Value.X + 16, filterField.Value.Y + (filterField.Value.Height - phH) / 2f), Game1.textColor * 0.45f);
					}
					else if (!clearSearchBounds.Value.IsEmpty)
					{
						Rectangle cr = clearSearchBounds.Value;
						b.Draw(Game1.mouseCursors, new Rectangle(cr.X + 6, cr.Y + 6, 24, 24), new Rectangle(337, 494, 12, 12), Color.White);
					}
				}
			}
			foreach (SocialPageFilter filter in filters)
			{
				if (filter.IsEnabled)
				{
					filter.draw(b);
				}
			}
			if (Config.UseDropdown && dropDown.Value != null)
			{
				dropDown.Value.draw(b, GetDropdownX(page), GetDropdownY(page));
			}
		}
		catch (Exception value)
		{
			SMonitor.Log($"Failed in {"DrawDropDown"}: {value}", LogLevel.Error);
		}
	}

	public static void GameMenu_receiveLeftClick_Prefix()
	{
		isInGameMenuLeftClick.Value = true;
	}

	public static void GameMenu_receiveLeftClick_Postfix()
	{
		isInGameMenuLeftClick.Value = false;
	}

	public static void IClickableMenu_readyToClose_Postfix(IClickableMenu __instance, ref bool __result)
	{
		if (Config.EnableMod && __instance is SocialPage && filterField.Value != null && !isInGameMenuLeftClick.Value && BetterGameMenuAPI == null)
		{
			__result &= !filterField.Value.Selected;
		}
	}

	public static void BetterGameMenuPageReadyToClose(IPageReadyToCloseEvent readyToCloseEvent)
	{
		try
		{
			if (filterField.Value != null && readyToCloseEvent.Page is SocialPage && !SHelper.Input.IsDown(SButton.Escape) && !readyToCloseEvent.Menu.upperRightCloseButton.bounds.Contains(Game1.getMousePosition(ui_scale: true)))
			{
				PageReadyToCloseReason reason = readyToCloseEvent.Reason;
				if ((uint)(reason - 2) > 1u)
				{
					readyToCloseEvent.ReadyToClose &= !filterField.Value.Selected;
				}
			}
		}
		catch (Exception value)
		{
			SMonitor.Log($"Failed in {"BetterGameMenuPageReadyToClose"}: {value}", LogLevel.Error);
		}
	}

	public static void SocialPage_performHoverAction_Postfix(SocialPage __instance, int x, int y)
	{
		if (!Config.EnableMod)
		{
			return;
		}
		if (Config.UseFilter && filterField.Value != null)
		{
			filterField.Value.Hover(x, y);
		}
		if (Config.UseButton && button.Value != null && button.Value.bounds.Contains(x, y))
		{
			socialHoverTextField?.SetValue(__instance, string.Concat(SHelper.Translation.Get("sort-by"), SHelper.Translation.Get($"sort-{CurrentSort}")));
		}
		foreach (SocialPageFilter filter in filters)
		{
			if (filter.IsEnabled && filter.bounds.Contains(x, y))
			{
				socialHoverTextField?.SetValue(__instance, filter.HoverText);
			}
		}
	}

	public static bool SocialPage_receiveLeftClick_Prefix(SocialPage __instance, int x, int y)
	{
		if (!Config.EnableMod)
		{
			return true;
		}
		if (Config.UseDropdown && dropDown.Value != null)
		{
			int relX = x - GetDropdownX(__instance);
			int relY = y - GetDropdownY(__instance);
			if (dropDown.Value.IsOpen)
			{
				dropDown.Value.HandleTap(relX, relY);
				return false;
			}
			if (dropDown.Value.HandleTap(relX, relY))
			{
				return false;
			}
		}
		if (Config.UseButton && button.Value != null && button.Value.bounds.Contains(x, y))
		{
			Game1.playSound("drumkit6");
			IncrementSort();
			return false;
		}
		if (Config.UseFilter && filterField.Value != null)
		{
			if (IsAndroid && !string.IsNullOrEmpty(filterField.Value.Text) && clearSearchBounds.Value.Contains(x, y))
			{
				Game1.playSound("smallSelect");
				filterField.Value.Text = "";
				filterField.Value.Selected = false;
				ApplyFilter(__instance);
				return false;
			}
			Rectangle searchRect = new Rectangle(filterField.Value.X, filterField.Value.Y, filterField.Value.Width, filterField.Value.Height);
			if (searchRect.Contains(x, y))
			{
				filterField.Value.Update();
				return false;
			}
			filterField.Value.Selected = false;
		}
		foreach (SocialPageFilter filter in filters)
		{
			if (filter.IsEnabled && filter.bounds.Contains(x, y))
			{
				filter.receiveLeftClick(x, y);
				return false;
			}
		}
		if (IsAndroid && y < __instance.yPositionOnScreen + 16 + MobileToolbarHeight)
		{
			return false;
		}
		return true;
	}

	public static bool SocialPage_leftClickHeld_Prefix(SocialPage __instance, int x, int y)
	{
		if (!Config.EnableMod)
		{
			return true;
		}
		if (Config.UseDropdown && dropDown.Value != null && dropDown.Value.IsOpen)
		{
			return false;
		}
		return true;
	}

	public static bool SocialPage_releaseLeftClick_Prefix(SocialPage __instance, int x, int y)
	{
		if (!Config.EnableMod || !Config.UseDropdown || dropDown.Value == null)
		{
			return true;
		}
		if (dropDown.Value.IsOpen)
		{
			return false;
		}
		return true;
	}

	public static bool SocialPage_recieveKeyPress_Prefix(IClickableMenu __instance, Keys key)
	{
		if (!Config.EnableMod || !(__instance is SocialPage socialPage) || !Config.UseFilter || filterField.Value == null || !filterField.Value.Selected || Game1.options.gamepadControls)
		{
			return true;
		}
		if (key == Keys.Escape)
		{
			filterField.Value.Selected = false;
			return true;
		}
		ApplyFilter(socialPage);
		return false;
	}

	public static bool GameMenu_recieveKeyPress_Prefix(GameMenu __instance, Keys key)
	{
		if (!Config.EnableMod || !(__instance.GetCurrentPage() is SocialPage socialPage) || !Config.UseFilter || filterField.Value == null || !filterField.Value.Selected || Game1.options.gamepadControls)
		{
			return true;
		}
		if (key == Keys.Escape)
		{
			filterField.Value.Selected = false;
			return true;
		}
		ApplyFilter(socialPage);
		return false;
	}

	public static void GameMenu_changeTab_Postfix(GameMenu __instance)
	{
		if (!Config.EnableMod)
		{
			return;
		}
		if (__instance.GetCurrentPage() is SocialPage socialPage)
		{
			if (dropDown.Value != null)
			{
				dropDown.Value.IsOpen = false;
			}
			if (Config.UseButton)
			{
				__instance.tabs[GameMenu.inventoryTab].leftNeighborID = 231445356;
			}
			if (Config.UseFilter && filterField.Value != null && !Game1.options.gamepadControls && !IsAndroid)
			{
				filterField.Value.Selected = Config.SearchBarAutoFocus;
			}
			ApplyFilter(socialPage);
			if (Game1.options.SnappyMenus)
			{
				__instance.snapToDefaultClickableComponent();
			}
		}
		else
		{
			if (dropDown.Value != null)
			{
				dropDown.Value.IsOpen = false;
			}
			if (filterField.Value != null)
			{
				filterField.Value.Selected = false;
			}
		}
	}

	public static void BetterGameMenuChangeTab(ITabChangedEvent e)
	{
		try
		{
			if (BetterGameMenuAPI.ActivePage is SocialPage socialPage)
			{
				if (dropDown.Value != null)
				{
					dropDown.Value.IsOpen = false;
				}
				if (Config.UseFilter && filterField.Value != null && !Game1.options.gamepadControls && !IsAndroid)
				{
					filterField.Value.Selected = Config.SearchBarAutoFocus;
				}
				UpdateElementPositions(socialPage);
				ApplyFilter(socialPage);
				if (Game1.options.SnappyMenus)
				{
					socialPage.snapToDefaultClickableComponent();
				}
			}
			else
			{
				if (dropDown.Value != null)
				{
					dropDown.Value.IsOpen = false;
				}
				if (filterField.Value != null)
				{
					filterField.Value.Selected = false;
				}
			}
		}
		catch (Exception value)
		{
			SMonitor.Log($"Failed in {"BetterGameMenuChangeTab"}: {value}", LogLevel.Error);
		}
	}

	public static void BetterGameMenuPageCreated(IPageCreatedEvent e)
	{
		if (e.Page is SocialPage && Config.UseFilter && filterField.Value != null && !Game1.options.gamepadControls && !IsAndroid)
		{
			filterField.Value.Selected = Config.SearchBarAutoFocus;
		}
	}

	public static void ResortSocialList(SocialPage page = null)
	{
		if (page == null)
		{
			if (!(GetGameMenuPage(Game1.activeClickableMenu) is SocialPage socialPage))
			{
				SMonitor.Log("Skipping sort.");
				return;
			}
			page = socialPage;
		}
		List<NameSpriteSlot> list = new List<NameSpriteSlot>();
		int num = page.SocialEntries.Count;
		if (num != page.sprites.Count || num != page.characterSlots.Count)
		{
			SMonitor.Log($"The Social Entry, sprites, and character slot counts are not equal ({page.SocialEntries.Count} vs {page.sprites.Count} vs {page.characterSlots.Count}).");
			num = Math.Min(Math.Min(num, page.SocialEntries.Count), page.characterSlots.Count);
		}
		for (int i = 0; i < num; i++)
		{
			list.Add(new NameSpriteSlot(page.SocialEntries[i], page.sprites[i], page.characterSlots[i]));
		}
		Comparison<SocialPage.SocialEntry> sort = GetSort();
		list.Sort((NameSpriteSlot x, NameSpriteSlot y) => sort(x.entry, y.entry));
		List<Rectangle> list2 = page.characterSlots.Select((ClickableTextureComponent slot) => slot.bounds).ToList();
		for (int num2 = 0; num2 < num; num2++)
		{
			NameSpriteSlot nameSpriteSlot = list[num2];
			nameSpriteSlot.slot.myID = num2;
			nameSpriteSlot.slot.downNeighborID = num2 + 1;
			nameSpriteSlot.slot.upNeighborID = num2 - 1;
			if (nameSpriteSlot.slot.upNeighborID < 0)
			{
				nameSpriteSlot.slot.upNeighborID = 12342;
			}
			if (Config.UseButton)
			{
				nameSpriteSlot.slot.leftNeighborID = 231445356;
			}
			nameSpriteSlot.slot.bounds = list2[num2];
			page.sprites[num2] = nameSpriteSlot.sprite;
			page.characterSlots[num2] = nameSpriteSlot.slot;
			page.SocialEntries[num2] = nameSpriteSlot.entry;
		}
		page.updateSlots();
	}

	private static Comparison<SocialPage.SocialEntry> GetSort()
	{
		switch (CurrentSort)
		{
		case 0:
			SMonitor.Log("sorting by friend asc");
			return delegate(SocialPage.SocialEntry x, SocialPage.SocialEntry y)
			{
				if (x.IsPlayer && y.IsPlayer)
				{
					return 0;
				}
				if (x.IsPlayer)
				{
					return -1;
				}
				if (y.IsPlayer)
				{
					return 1;
				}
				bool flag = x.Friendship == null || x.IsChild;
				bool flag2 = y.Friendship == null || y.IsChild;
				if (flag && flag2)
				{
					return 0;
				}
				if (flag)
				{
					return 1;
				}
				if (flag2)
				{
					return -1;
				}
				int num = x.Friendship.Points.CompareTo(y.Friendship.Points);
				if (num == 0)
				{
					num = x.DisplayName.CompareTo(y.DisplayName);
				}
				return num;
			};
		case 1:
			SMonitor.Log("sorting by friend desc");
			return delegate(SocialPage.SocialEntry x, SocialPage.SocialEntry y)
			{
				if (x.IsPlayer && y.IsPlayer)
				{
					return 0;
				}
				if (x.IsPlayer)
				{
					return -1;
				}
				if (y.IsPlayer)
				{
					return 1;
				}
				bool flag = x.Friendship == null || x.IsChild;
				bool flag2 = y.Friendship == null || y.IsChild;
				if (flag && flag2)
				{
					return 0;
				}
				if (flag)
				{
					return 1;
				}
				if (flag2)
				{
					return -1;
				}
				int num = -x.Friendship.Points.CompareTo(y.Friendship.Points);
				if (num == 0)
				{
					num = x.DisplayName.CompareTo(y.DisplayName);
				}
				return num;
			};
		default:
			SMonitor.Log("sorting by alpha asc");
			return delegate(SocialPage.SocialEntry x, SocialPage.SocialEntry y)
			{
				if (x.IsPlayer && y.IsPlayer)
				{
					return 0;
				}
				if (x.IsPlayer)
				{
					return -1;
				}
				if (y.IsPlayer)
				{
					return 1;
				}
				if (!x.IsMet && !y.IsMet)
				{
					return 0;
				}
				if (!x.IsMet)
				{
					return 1;
				}
				return (!y.IsMet) ? (-1) : x.DisplayName.CompareTo(y.DisplayName);
			};
		case 3:
			SMonitor.Log("sorting by alpha desc");
			return delegate(SocialPage.SocialEntry x, SocialPage.SocialEntry y)
			{
				if (x.IsPlayer && y.IsPlayer)
				{
					return 0;
				}
				if (x.IsPlayer)
				{
					return -1;
				}
				if (y.IsPlayer)
				{
					return 1;
				}
				if (!x.IsMet && !y.IsMet)
				{
					return 0;
				}
				if (!x.IsMet)
				{
					return 1;
				}
				return (!y.IsMet) ? (-1) : (-x.DisplayName.CompareTo(y.DisplayName));
			};
		}
	}

	public static void IncrementSort()
	{
		CurrentSort++;
		CurrentSort %= 4;
		ResortSocialList();
		if (Config.UseDropdown)
		{
			dropDown.Value.selectedOption = CurrentSort;
		}
	}

	public static void DecrementSort()
	{
		CurrentSort--;
		if (CurrentSort < 0)
		{
			CurrentSort = 3;
		}
		ResortSocialList();
		if (Config.UseDropdown)
		{
			dropDown.Value.selectedOption = CurrentSort;
		}
	}

	private static void ApplyFilter(SocialPage socialPage, bool keepPosition = false)
	{
		if (!Config.EnableMod)
		{
			return;
		}
		ApplyFilter(socialPage.SocialEntries);
		socialPage.numFarmers = socialPage.SocialEntries.Count((SocialPage.SocialEntry p) => p.IsPlayer);
		if (!keepPosition)
		{
			for (int num = 0; num < socialPage.SocialEntries.Count; num++)
			{
				if (!socialPage.SocialEntries[num].IsPlayer)
				{
					socialPage.slotPosition = num;
					break;
				}
			}
		}
		else
		{
			socialPage.slotPosition = Math.Max(0, Math.Min(socialPage.SocialEntries.Count - 5, socialPage.slotPosition));
		}
		socialPage.CreateComponents();
		ResortSocialList(socialPage);
		SyncAndroidScrollBounds(socialPage, resetToTop: !keepPosition);
		SHelper.Reflection.GetMethod(socialPage, "setScrollBarToCurrentIndex").Invoke();
		socialPage.updateSlots();
	}

	private static void ApplyFilter(List<SocialPage.SocialEntry> entries)
	{
		string filterString = ((!Config.UseFilter) ? "" : (filterField.Value?.Text ?? ""));
		entries.Clear();
		IEnumerable<SocialPage.SocialEntry> collection;
		if (!(filterString == ""))
		{
			collection = allEntries.Value.Where((SocialPage.SocialEntry entry) => entry.DisplayName.ToLower().StartsWith(filterString.ToLower()));
		}
		else
		{
			IEnumerable<SocialPage.SocialEntry> value = allEntries.Value;
			collection = value;
		}
		entries.AddRange(collection);
		foreach (SocialPageFilter filter in filters)
		{
			if (filter.IsEnabled && filter.IsFiltering)
			{
				entries.RemoveAll((SocialPage.SocialEntry entry) => filter.Filter.ShouldFilter(entry));
			}
		}
		lastFilterString.Value = filterString;
	}

	internal static void OnFilterClicked(bool _)
	{
		if (GetGameMenuPage(Game1.activeClickableMenu) is SocialPage socialPage)
		{
			ApplyFilter(socialPage, keepPosition: true);
		}
	}

	private static IClickableMenu GetGameMenuPage(IClickableMenu menu)
	{
		if (menu is GameMenu gameMenu)
		{
			return gameMenu.GetCurrentPage();
		}
		if (BetterGameMenuAPI != null && menu != null)
		{
			return BetterGameMenuAPI.GetCurrentPage(menu);
		}
		return null;
	}

	private static void UpdateElementPositions(SocialPage page)
	{
		if (IsAndroid)
		{
			int ctrlH = 48;
			int ctrlY = page.yPositionOnScreen + 16 + (MobileToolbarHeight - 6 - ctrlH) / 2;
			int leftX = page.xPositionOnScreen + 24;
			int rightEdge = page.xPositionOnScreen + page.width - 28;
			int gap = 10;

			int enabledFilterCount = filters.Count((SocialPageFilter f) => f.IsEnabled);
			int filterBtnSize = 48;
			int filterGap = 8;
			int filtersTotalW = enabledFilterCount > 0 ? enabledFilterCount * filterBtnSize + (enabledFilterCount - 1) * filterGap : 0;
			int filtersStartX = rightEdge - filtersTotalW;

			int fx = filtersStartX;
			foreach (SocialPageFilter filter in filters)
			{
				if (filter.IsEnabled)
				{
					filter.bounds = new Rectangle(fx, ctrlY, filterBtnSize, ctrlH);
					fx += filterBtnSize + filterGap;
				}
			}

			int curX = leftX;
			if (Config.UseButton && button.Value != null)
			{
				button.Value.bounds = new Rectangle(curX, ctrlY, 48, ctrlH);
				curX += 48 + gap;
			}

			int availBetween = (enabledFilterCount > 0 ? filtersStartX - gap : rightEdge) - curX;
			if (Config.UseDropdown && dropDown.Value != null)
			{
				dropDown.Value.RecalculateBounds();
				int ddMaxW = Config.UseFilter ? Math.Min(dropDown.Value.bounds.Width, Math.Max(180, availBetween / 2)) : Math.Min(dropDown.Value.bounds.Width, Math.Max(180, availBetween));
				dropDown.Value.SetWidth(ddMaxW);
				androidDropdownX.Value = curX;
				androidDropdownY.Value = ctrlY;
				curX += dropDown.Value.bounds.Width + gap;
			}

			if (Config.UseFilter && filterField.Value != null)
			{
				int searchRight = enabledFilterCount > 0 ? filtersStartX - gap : rightEdge;
				int searchW = Math.Clamp(searchRight - curX, 140, 360);
				filterField.Value.X = curX;
				filterField.Value.Y = ctrlY;
				filterField.Value.Width = searchW;
				filterField.Value.Height = ctrlH;
				clearSearchBounds.Value = new Rectangle(curX + searchW - 40, ctrlY + 6, 36, 36);
			}
			else
			{
				clearSearchBounds.Value = Rectangle.Empty;
			}
			return;
		}

		if (Config.UseButton)
		{
			button.Value.bounds = GetButtonRectangle(page);
		}
		if (Config.UseFilter)
		{
			filterField.Value.X = page.xPositionOnScreen + page.width / 2 - filterField.Value.Width / 2 + Config.FilterOffsetX;
			filterField.Value.Y = page.yPositionOnScreen + page.height + (Config.UseDropdown ? (dropDown.Value.bounds.Height + -28 + 20) : 0) + Config.FilterOffsetY;
		}
		int num = page.xPositionOnScreen + -36 + Config.TalkedOffsetX;
		int num2 = page.yPositionOnScreen + 80 + Config.TalkedOffsetY;
		foreach (SocialPageFilter filter in filters)
		{
			if (filter.IsEnabled)
			{
				filter.bounds.X = num + filter.Filter.OffsetX;
				filter.bounds.Y = num2 + filter.Filter.OffsetY;
				num2 += filter.bounds.Height + 4;
			}
		}
	}

	public static int GetDropdownX(SocialPage page)
	{
		if (IsAndroid)
		{
			return androidDropdownX.Value;
		}
		return page.xPositionOnScreen + page.width / 2 - dropDown.Value.bounds.Width / 2 + Config.DropdownOffsetX;
	}

	public static int GetDropdownY(SocialPage page)
	{
		if (IsAndroid)
		{
			return androidDropdownY.Value;
		}
		return page.yPositionOnScreen + page.height + Config.DropdownOffsetY + -28;
	}

	public static int GetButtonX(SocialPage page)
	{
		return page.xPositionOnScreen + -16 + Config.ButtonOffsetX + ((BetterGameMenuAPI != null) ? (-16) : 0);
	}

	public static int GetButtonY(SocialPage page)
	{
		return page.yPositionOnScreen + Config.ButtonOffsetY;
	}

	public static Rectangle GetButtonRectangle(SocialPage page)
	{
		return new Rectangle(GetButtonX(page), GetButtonY(page), buttonTextureSource.Width * 4, buttonTextureSource.Height * 4);
	}

	public static void InitElements()
	{
		if (!WasModEnabled)
		{
			return;
		}
		if (filterField.Value == null)
		{
			filterField.Value = new TextBox(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), (Texture2D)null, Game1.smallFont, Game1.textColor, drawBackground: !IsAndroid)
			{
				Text = ""
			};
			filterField.Value.OnEnterPressed += delegate(TextBox sender)
			{
				sender.Selected = false;
			};
			filterField.Value.OnTabPressed += delegate(TextBox sender)
			{
				sender.Selected = false;
			};
		}
		if (dropDown.Value == null)
		{
			dropDown.Value = new MyOptionsDropDown("");
			for (int num = 0; num < 4; num++)
			{
				dropDown.Value.dropDownDisplayOptions.Add(SHelper.Translation.Get($"sort-{num}"));
				dropDown.Value.dropDownOptions.Add(SHelper.Translation.Get($"sort-{num}"));
			}
			dropDown.Value.RecalculateBounds();
			dropDown.Value.selectedOption = CurrentSort;
		}
		PerScreen<ClickableTextureComponent> perScreen = button;
		if (perScreen.Value == null)
		{
			ClickableTextureComponent obj = new ClickableTextureComponent(Rectangle.Empty, Game1.mouseCursors, buttonTextureSource, 4f)
			{
				rightNeighborID = -99998,
				rightNeighborImmutable = true,
				myID = 231445356
			};
			ClickableTextureComponent clickableTextureComponent = obj;
			perScreen.Value = obj;
		}
		SetupFilterNeighbors();
	}

	public static void SetupFilterNeighbors()
	{
		ClickableComponent clickableComponent = (Config.UseButton ? button.Value : null);
		int num = 231445356;
		foreach (SocialPageFilter filter in filters)
		{
			if (filter.IsEnabled)
			{
				num = (filter.myID = num + 1);
				filter.rightNeighborID = 0;
				if (clickableComponent != null)
				{
					filter.upNeighborID = clickableComponent.myID;
					clickableComponent.downNeighborID = filter.myID;
				}
				clickableComponent = filter;
			}
		}
	}

	public override object GetApi()
	{
		return new SocialPageOrderAPI();
	}
}
