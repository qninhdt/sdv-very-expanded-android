using System.Collections.Generic;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public class CharacterPack
{
	public string Name { get; set; } = string.Empty;

	public string Author { get; set; } = string.Empty;

	public string Version { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public List<CharacterData> Characters { get; set; } = new List<CharacterData>();

	public List<RelationshipData> Relationships { get; set; } = new List<RelationshipData>();

	public List<FriendshipData> Friendships { get; set; } = new List<FriendshipData>();
}
