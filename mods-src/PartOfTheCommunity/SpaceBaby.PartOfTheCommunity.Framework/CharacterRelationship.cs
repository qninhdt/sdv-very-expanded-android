using System;
using StardewValley;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public sealed class CharacterRelationship
{
	public CharacterInfo Character { get; }

	public Relationship Relationship { get; }

	public string UnlockCondition { get; }

	public bool IsFriend => Relationship == Relationship.Friend;

	public bool IsFamily
	{
		get
		{
			if (!IsFriend)
			{
				return Relationship != Relationship.WarTorn;
			}
			return false;
		}
	}

	internal CharacterRelationship(Relationship relationship, CharacterInfo character, string unlockCondition = null)
	{
		ArgumentNullException.ThrowIfNull(character, "character");
		Relationship = relationship;
		Character = character;
		UnlockCondition = unlockCondition?.Trim() ?? string.Empty;
	}

	internal bool IsUnlocked()
	{
		return IsUnlockedFor();
	}

	internal bool IsUnlockedFor(Farmer player = null, GameLocation location = null)
	{
		if (Character.IsUnlockedFor(player, location))
		{
			return UnlockConditionHelper.IsUnlocked(UnlockCondition, player, location);
		}
		return false;
	}
}
