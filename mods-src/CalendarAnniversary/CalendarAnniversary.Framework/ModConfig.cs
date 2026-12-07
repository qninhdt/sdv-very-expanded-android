namespace CalendarAnniversary.Framework;

internal class ModConfig
{
	public bool LogDatesToConsole { get; set; }

	public bool ShowAnniversaryOnCal { get; set; } = true;

	public bool ShowChildrenBirthdaysOnCal { get; set; } = true;

	public bool ShowPlayerBirthdaysOnCal { get; set; }

	public string PlayerBirthdaySeason { get; set; } = "spring";

	public int PlayerBirthdayDay { get; set; } = 1;

	public bool FutureCalOn { get; set; } = true;

	public bool PlatonicKrobus { get; set; } = true;

	public bool MultiplayerRing { get; set; } = true;
}
