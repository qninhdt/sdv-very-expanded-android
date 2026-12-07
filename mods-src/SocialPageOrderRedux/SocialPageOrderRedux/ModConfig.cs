using StardewModdingAPI.Utilities;

namespace SocialPageOrderRedux;

public class ModConfig
{
	public bool EnableMod { get; set; } = true;

	public KeybindList prevButton { get; set; } = KeybindList.Parse($"{40}, {2004}");

	public KeybindList nextButton { get; set; } = KeybindList.Parse($"{38}, {2008}");

	public KeybindList toggleShowGifted { get; set; } = KeybindList.Parse($"{71}");

	public KeybindList toggleShowTalked { get; set; } = KeybindList.Parse($"{72}");

	public KeybindList toggleShowMaxFriendship { get; set; } = KeybindList.Parse("");

	public KeybindList toggleShowUnmet { get; set; } = KeybindList.Parse("");

	public bool UseButton { get; set; } = true;

	public bool UseDropdown { get; set; } = true;

	public bool UseFilter { get; set; } = true;

	public bool UseShowTalked { get; set; } = true;

	public bool UseShowGifted { get; set; } = true;

	public bool UseShowMaxFriendship { get; set; } = true;

	public bool UseShowUnmet { get; set; } = true;

	public int ButtonOffsetX { get; set; }

	public int ButtonOffsetY { get; set; }

	public int DropdownOffsetX { get; set; }

	public int DropdownOffsetY { get; set; }

	public int FilterOffsetX { get; set; }

	public int FilterOffsetY { get; set; }

	public int TalkedOffsetX { get; set; }

	public int TalkedOffsetY { get; set; }

	public bool SearchBarAutoFocus { get; set; } = true;
}
