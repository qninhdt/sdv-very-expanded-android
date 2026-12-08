namespace SpaceBaby.PartOfTheCommunity.Framework;

public class RelationshipData
{
	public string CharacterA { get; set; }

	public Relationship RelationshipA { get; set; }

	public string CharacterB { get; set; }

	public Relationship RelationshipB { get; set; }

	public string UnlockCondition { get; set; } = string.Empty;
}
