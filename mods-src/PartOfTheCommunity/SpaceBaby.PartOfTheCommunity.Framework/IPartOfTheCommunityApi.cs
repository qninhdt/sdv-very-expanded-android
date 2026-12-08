using System.Collections.Generic;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public interface IPartOfTheCommunityApi
{
	bool TryRegisterCharacter(string name, bool isMale, CharacterType type = CharacterType.Villager);

	void RegisterCharacter(string name, bool isMale, CharacterType type = CharacterType.Villager);

	bool TryRegisterCharacter(string name, bool isMale, CharacterType type, string unlockCondition = null);

	void RegisterCharacter(string name, bool isMale, CharacterType type, string unlockCondition = null);

	bool TryAddRelationship(string characterA, Relationship relationshipA, string characterB, Relationship relationshipB);

	void AddRelationship(string characterA, Relationship relationshipA, string characterB, Relationship relationshipB);

	bool TryAddRelationship(string characterA, Relationship relationshipA, string characterB, Relationship relationshipB, string unlockCondition = null);

	void AddRelationship(string characterA, Relationship relationshipA, string characterB, Relationship relationshipB, string unlockCondition = null);

	bool TryAddFriendship(string characterA, string characterB);

	void AddFriendship(string characterA, string characterB);

	bool TryAddFriendship(string characterA, string characterB, string unlockCondition);

	void AddFriendship(string characterA, string characterB, string unlockCondition);

	IReadOnlyDictionary<string, CharacterInfo> GetAllCharacters();

	bool IsCharacterRegistered(string name);
}
