namespace SpaceBaby.PartOfTheCommunity.Framework;

public class CharacterData
{
	public string Name { get; set; }

	public bool IsMale { get; set; }

	public CharacterType Type { get; set; }

	public string UnlockCondition { get; set; } = string.Empty;
}
