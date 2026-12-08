using System;
using System.Collections.Generic;
using System.Linq;
using StardewValley;
using StardewValley.Characters;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public sealed class CharacterInfo
{
	private readonly List<CharacterRelationship> relationships = new List<CharacterRelationship>();

	public CharacterType Type { get; }

	public string Name { get; }

	public bool IsMale { get; }

	public string UnlockCondition { get; internal set; }

	public bool IsShopOwner { get; internal set; }

	internal long? OwnerFarmerId { get; set; }

	public IReadOnlyList<CharacterRelationship> Relationships => relationships.AsReadOnly();

	public CharacterInfo(string name, bool isMale, CharacterType type = CharacterType.Villager, string unlockCondition = null)
	{
		Name = name;
		IsMale = isMale;
		Type = type;
		UnlockCondition = unlockCondition?.Trim() ?? string.Empty;
	}

	internal bool TryAddRelationship(Relationship relationship, CharacterInfo character, string unlockCondition = null)
	{
		ArgumentNullException.ThrowIfNull(character, "character");
		CharacterRelationship characterRelationship = relationships.FirstOrDefault((CharacterRelationship p) => p.Relationship == relationship && string.Equals(p.Character.Name, character.Name, StringComparison.OrdinalIgnoreCase));
		if (characterRelationship != null)
		{
			if (string.IsNullOrWhiteSpace(characterRelationship.UnlockCondition) || string.Equals(characterRelationship.UnlockCondition, unlockCondition?.Trim(), StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			if (!string.IsNullOrWhiteSpace(unlockCondition))
			{
				return false;
			}
			relationships.Remove(characterRelationship);
		}
		relationships.Add(new CharacterRelationship(relationship, character, unlockCondition));
		return true;
	}

	internal void AddRelationship(Relationship relationship, CharacterInfo character, string unlockCondition = null)
	{
		TryAddRelationship(relationship, character, unlockCondition);
	}

	internal bool IsUnlocked()
	{
		return IsUnlockedFor();
	}

	internal bool IsUnlockedFor(Farmer player = null, GameLocation location = null)
	{
		return UnlockConditionHelper.IsUnlocked(UnlockCondition, player, location);
	}

	internal bool TryGetInstance(out Character npc)
	{
		switch (Type)
		{
		case CharacterType.Villager:
			npc = Game1.getCharacterFromName(Name);
			return npc != null;
		case CharacterType.Player:
			npc = Game1.getAllFarmers().FirstOrDefault((Farmer p) => p.UniqueMultiplayerID == OwnerFarmerId);
			return npc != null;
		case CharacterType.Child:
			npc = (OwnerFarmerId.HasValue ? Game1.getAllFarmers().FirstOrDefault((Farmer p) => p.UniqueMultiplayerID == OwnerFarmerId) : Game1.player)?.getChildren().FirstOrDefault((Child p) => p.Name == Name);
			return npc != null;
		default:
			throw new NotSupportedException($"Unknown character type {Type} for NPC {Name}.");
		}
	}

	internal bool TryGetNpc(out NPC npc)
	{
		if (TryGetInstance(out var npc2) && npc2 is NPC nPC)
		{
			npc = nPC;
			return true;
		}
		npc = null;
		return false;
	}
}
