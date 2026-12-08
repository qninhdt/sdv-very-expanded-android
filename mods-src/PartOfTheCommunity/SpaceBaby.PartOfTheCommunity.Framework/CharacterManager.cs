using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StardewModdingAPI;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public class CharacterManager : IPartOfTheCommunityApi
{
	private readonly IModHelper Helper;

	private readonly IMonitor Monitor;

	private readonly Dictionary<string, CharacterInfo> Characters = new Dictionary<string, CharacterInfo>(StringComparer.OrdinalIgnoreCase);

	private bool IsLoaded;

	public CharacterManager(IModHelper helper, IMonitor monitor)
	{
		Helper = helper;
		Monitor = monitor;
		UnlockConditionHelper.Monitor = monitor;
	}

	public void LoadCharacters()
	{
		if (IsLoaded)
		{
			return;
		}
		Characters.Clear();
		LoadCharacterPack("Data/default_characters.json", isRequired: true);
		string path = Path.Combine(Helper.DirectoryPath, "Data");
		if (Directory.Exists(path))
		{
			string[] files = Directory.GetFiles(path, "*.json");
			foreach (string path2 in files)
			{
				if (Path.GetFileName(path2) != "default_characters.json")
				{
					LoadCharacterPack(Path.GetRelativePath(Helper.DirectoryPath, path2), isRequired: false);
				}
			}
		}
		IsLoaded = true;
		Monitor.Log($"Loaded {Characters.Count} characters from data files.", LogLevel.Info);
	}

	public bool TryRegisterCharacter(string name, bool isMale, CharacterType type = CharacterType.Villager)
	{
		return TryRegisterCharacter(name, isMale, type, null);
	}

	public bool TryRegisterCharacter(string name, bool isMale, CharacterType type, string unlockCondition = null)
	{
		name = name?.Trim();
		unlockCondition = unlockCondition?.Trim();
		if (string.IsNullOrWhiteSpace(name))
		{
			Monitor.Log("Cannot register character with null or empty name.", LogLevel.Warn);
			return false;
		}
		if (Characters.TryGetValue(name, out var value))
		{
			if (string.IsNullOrWhiteSpace(value.UnlockCondition) && !string.IsNullOrWhiteSpace(unlockCondition))
			{
				value.UnlockCondition = unlockCondition;
				Monitor.Log("Updated unlock condition for already-registered character '" + name + "'.");
				return true;
			}
			Monitor.Log("Character '" + name + "' is already registered. Skipping duplicate registration.", LogLevel.Debug);
			return false;
		}
		CharacterInfo value2 = new CharacterInfo(name, isMale, type, unlockCondition);
		Characters[name] = value2;
		Monitor.Log("Registered character '" + name + "' via API.");
		return true;
	}

	public void RegisterCharacter(string name, bool isMale, CharacterType type = CharacterType.Villager)
	{
		TryRegisterCharacter(name, isMale, type, null);
	}

	public void RegisterCharacter(string name, bool isMale, CharacterType type, string unlockCondition = null)
	{
		TryRegisterCharacter(name, isMale, type, unlockCondition);
	}

	public bool TryAddRelationship(string characterA, Relationship relationshipA, string characterB, Relationship relationshipB)
	{
		return TryAddRelationship(characterA, relationshipA, characterB, relationshipB, null);
	}

	public bool TryAddRelationship(string characterA, Relationship relationshipA, string characterB, Relationship relationshipB, string unlockCondition = null)
	{
		characterA = characterA?.Trim();
		characterB = characterB?.Trim();
		unlockCondition = unlockCondition?.Trim();
		if (string.IsNullOrWhiteSpace(characterA) || string.IsNullOrWhiteSpace(characterB))
		{
			Monitor.Log("Cannot add relationship: character names must not be null or empty.", LogLevel.Warn);
			return false;
		}
		if (string.Equals(characterA, characterB, StringComparison.OrdinalIgnoreCase))
		{
			Monitor.Log("Cannot add relationship: '" + characterA + "' cannot have a relationship with itself.", LogLevel.Warn);
			return false;
		}
		if (!Characters.TryGetValue(characterA, out var value))
		{
			Monitor.Log("Cannot add relationship: character '" + characterA + "' is not registered.", LogLevel.Warn);
			return false;
		}
		if (!Characters.TryGetValue(characterB, out var value2))
		{
			Monitor.Log("Cannot add relationship: character '" + characterB + "' is not registered.", LogLevel.Warn);
			return false;
		}
		bool flag = value.TryAddRelationship(relationshipA, value2, unlockCondition);
		bool flag2 = value2.TryAddRelationship(relationshipB, value, unlockCondition);
		if (!flag && !flag2)
		{
			Monitor.Log($"Relationship already exists: {characterA} ({relationshipA}) <-> {characterB} ({relationshipB})", LogLevel.Debug);
			return false;
		}
		Monitor.Log($"Added relationship: {characterA} ({relationshipA}) <-> {characterB} ({relationshipB})");
		return true;
	}

	public void AddRelationship(string characterA, Relationship relationshipA, string characterB, Relationship relationshipB)
	{
		TryAddRelationship(characterA, relationshipA, characterB, relationshipB, null);
	}

	public void AddRelationship(string characterA, Relationship relationshipA, string characterB, Relationship relationshipB, string unlockCondition = null)
	{
		TryAddRelationship(characterA, relationshipA, characterB, relationshipB, unlockCondition);
	}

	public bool TryAddFriendship(string characterA, string characterB)
	{
		return TryAddFriendship(characterA, characterB, null);
	}

	public bool TryAddFriendship(string characterA, string characterB, string unlockCondition)
	{
		return TryAddRelationship(characterA, Relationship.Friend, characterB, Relationship.Friend, unlockCondition);
	}

	public void AddFriendship(string characterA, string characterB)
	{
		TryAddFriendship(characterA, characterB, null);
	}

	public void AddFriendship(string characterA, string characterB, string unlockCondition)
	{
		TryAddFriendship(characterA, characterB, unlockCondition);
	}

	public IReadOnlyDictionary<string, CharacterInfo> GetAllCharacters()
	{
		return new Dictionary<string, CharacterInfo>(Characters, StringComparer.OrdinalIgnoreCase);
	}

	public bool IsCharacterRegistered(string name)
	{
		if (!string.IsNullOrWhiteSpace(name))
		{
			return Characters.ContainsKey(name.Trim());
		}
		return false;
	}

	internal Dictionary<string, CharacterInfo> GetCharactersDictionary()
	{
		return Characters;
	}

	internal Dictionary<string, CharacterInfo> CreateRuntimeCharacters()
	{
		Dictionary<string, CharacterInfo> dictionary = Characters.ToDictionary<KeyValuePair<string, CharacterInfo>, string, CharacterInfo>((KeyValuePair<string, CharacterInfo> p) => p.Key, (KeyValuePair<string, CharacterInfo> p) => new CharacterInfo(p.Value.Name, p.Value.IsMale, p.Value.Type, p.Value.UnlockCondition), StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, CharacterInfo> character in Characters)
		{
			foreach (CharacterRelationship relationship in character.Value.Relationships)
			{
				dictionary[character.Key].AddRelationship(relationship.Relationship, dictionary[relationship.Character.Name], relationship.UnlockCondition);
			}
		}
		return dictionary;
	}

	private void LoadCharacterPack(string relativePath, bool isRequired)
	{
		try
		{
			CharacterPackFlat characterPackFlat = Helper.Data.ReadJsonFile<CharacterPackFlat>(relativePath);
			if (characterPackFlat?.Characters != null)
			{
				LoadFlatCharacterPack(characterPackFlat, relativePath);
				return;
			}
			CharacterPack characterPack = Helper.Data.ReadJsonFile<CharacterPack>(relativePath);
			if (characterPack == null)
			{
				if (isRequired)
				{
					string message = "Required character pack file '" + relativePath + "' not found.";
					Monitor.Log(message, LogLevel.Error);
					throw new InvalidOperationException(message);
				}
				Monitor.Log("Character pack file '" + relativePath + "' not found, skipping.", LogLevel.Debug);
			}
			else
			{
				LoadLegacyCharacterPack(characterPack, relativePath);
			}
		}
		catch (Exception ex)
		{
			Monitor.Log("Error loading character pack '" + relativePath + "': " + ex.Message, LogLevel.Error);
			if (isRequired)
			{
				throw;
			}
		}
	}

	private void LoadFlatCharacterPack(CharacterPackFlat pack, string relativePath)
	{
		Monitor.Log("Loading flat character pack from '" + relativePath + "'", LogLevel.Info);
		foreach (KeyValuePair<string, CharacterEntry> character3 in pack.Characters)
		{
			string key = character3.Key;
			CharacterEntry value = character3.Value;
			if (string.IsNullOrWhiteSpace(value.DisplayName))
			{
				Monitor.Log("Skipping character '" + key + "' with null or empty display name", LogLevel.Warn);
			}
			else if (!Characters.ContainsKey(value.DisplayName))
			{
				bool isMale = string.Equals(value.Gender, "M", StringComparison.OrdinalIgnoreCase);
				CharacterType result;
				CharacterType type = (Enum.TryParse<CharacterType>(value.Type, out result) ? result : CharacterType.Villager);
				CharacterInfo value2 = new CharacterInfo(value.DisplayName, isMale, type, value.UnlockCondition);
				Characters[value.DisplayName] = value2;
			}
			else
			{
				CharacterInfo characterInfo = Characters[value.DisplayName];
				if (string.IsNullOrWhiteSpace(characterInfo.UnlockCondition) && !string.IsNullOrWhiteSpace(value.UnlockCondition))
				{
					characterInfo.UnlockCondition = value.UnlockCondition.Trim();
				}
			}
		}
		foreach (KeyValuePair<string, CharacterEntry> character4 in pack.Characters)
		{
			string key2 = character4.Key;
			CharacterEntry value3 = character4.Value;
			if (string.IsNullOrWhiteSpace(value3.DisplayName) || !Characters.TryGetValue(value3.DisplayName, out var value4))
			{
				continue;
			}
			foreach (KeyValuePair<string, string> item in value3.Relationships ?? new Dictionary<string, string>())
			{
				string key3 = item.Key;
				string value5 = item.Value;
				if (TryResolveCharacter(pack, key3, out var character))
				{
					if (Enum.TryParse<Relationship>(value5, ignoreCase: true, out var result2))
					{
						string value6 = null;
						value3.RelationshipConditions?.TryGetValue(key3, out value6);
						value4.AddRelationship(result2, character, value6);
						character.AddRelationship(result2.GetInverse(value4.IsMale), value4, value6);
					}
					else
					{
						Monitor.Log($"Unknown relationship type '{value5}' for {value3.DisplayName} -> {character.Name}", LogLevel.Warn);
					}
				}
				else
				{
					Monitor.Log("Skipping relationship: character '" + key3 + "' not found for " + value3.DisplayName, LogLevel.Warn);
				}
			}
			foreach (KeyValuePair<string, bool> item2 in value3.Friends ?? new Dictionary<string, bool>())
			{
				string key4 = item2.Key;
				if (item2.Value)
				{
					if (TryResolveCharacter(pack, key4, out var character2))
					{
						string value7 = null;
						value3.FriendConditions?.TryGetValue(key4, out value7);
						value4.AddRelationship(Relationship.Friend, character2, value7);
						character2.AddRelationship(Relationship.Friend, value4, value7);
					}
					else
					{
						Monitor.Log("Skipping friendship: character '" + key4 + "' not found for " + value3.DisplayName, LogLevel.Warn);
					}
				}
			}
		}
		Monitor.Log($"Loaded {pack.Characters.Count} characters from flat format in '{relativePath}'", LogLevel.Debug);
	}

	private bool TryResolveCharacter(CharacterPackFlat pack, string characterId, out CharacterInfo character)
	{
		character = null;
		if (string.IsNullOrWhiteSpace(characterId))
		{
			return false;
		}
		if (pack.Characters.TryGetValue(characterId, out var value) && !string.IsNullOrWhiteSpace(value.DisplayName) && Characters.TryGetValue(value.DisplayName, out character))
		{
			return true;
		}
		if (Characters.TryGetValue(characterId, out character))
		{
			return true;
		}
		character = Characters.Values.FirstOrDefault((CharacterInfo p) => string.Equals(p.Name, characterId, StringComparison.OrdinalIgnoreCase));
		return character != null;
	}

	private void LoadLegacyCharacterPack(CharacterPack pack, string relativePath)
	{
		Monitor.Log($"Loading legacy character pack: {pack.Name} v{pack.Version} by {pack.Author}", LogLevel.Info);
		foreach (CharacterData item in pack.Characters ?? new List<CharacterData>())
		{
			CharacterInfo value;
			if (string.IsNullOrWhiteSpace(item.Name))
			{
				Monitor.Log("Skipping character with null or empty name in pack '" + pack.Name + "'", LogLevel.Warn);
			}
			else if (Characters.TryGetValue(item.Name, out value))
			{
				if (string.IsNullOrWhiteSpace(value.UnlockCondition) && !string.IsNullOrWhiteSpace(item.UnlockCondition))
				{
					value.UnlockCondition = item.UnlockCondition.Trim();
				}
			}
			else
			{
				CharacterInfo value2 = new CharacterInfo(item.Name, item.IsMale, item.Type, item.UnlockCondition);
				Characters[item.Name] = value2;
			}
		}
		foreach (RelationshipData item2 in pack.Relationships ?? new List<RelationshipData>())
		{
			if (Characters.TryGetValue(item2.CharacterA, out var value3) && Characters.TryGetValue(item2.CharacterB, out var value4))
			{
				value3.AddRelationship(item2.RelationshipA, value4, item2.UnlockCondition);
				value4.AddRelationship(item2.RelationshipB, value3, item2.UnlockCondition);
				continue;
			}
			Monitor.Log($"Skipping relationship between '{item2.CharacterA}' and '{item2.CharacterB}': one or both characters not found", LogLevel.Warn);
		}
		foreach (FriendshipData item3 in pack.Friendships ?? new List<FriendshipData>())
		{
			if (Characters.TryGetValue(item3.CharacterA, out var value5) && Characters.TryGetValue(item3.CharacterB, out var value6))
			{
				value5.AddRelationship(Relationship.Friend, value6, item3.UnlockCondition);
				value6.AddRelationship(Relationship.Friend, value5, item3.UnlockCondition);
				continue;
			}
			Monitor.Log($"Skipping friendship between '{item3.CharacterA}' and '{item3.CharacterB}': one or both characters not found", LogLevel.Warn);
		}
		Monitor.Log($"Loaded {pack.Characters?.Count ?? 0} characters, {pack.Relationships?.Count ?? 0} relationships, and {pack.Friendships?.Count ?? 0} friendships from '{relativePath}'", LogLevel.Debug);
	}
}
