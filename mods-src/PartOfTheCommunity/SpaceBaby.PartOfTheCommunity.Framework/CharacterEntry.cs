using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public class CharacterEntry
{
	public string DisplayName { get; set; } = string.Empty;

	public string Gender { get; set; } = string.Empty;

	public string Type { get; set; } = "Villager";

	public string UnlockCondition { get; set; } = string.Empty;

	public Dictionary<string, string> Relationships { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> RelationshipConditions { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	[JsonConverter(typeof(FriendDictionaryJsonConverter))]
	public Dictionary<string, bool> Friends { get; set; } = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> FriendConditions { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
