using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using SpaceBaby.PartOfTheCommunity.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Characters;
using StardewValley.Locations;
using StardewValley.Menus;

namespace SpaceBaby.PartOfTheCommunity;

public class ModEntry : Mod
{
	private readonly IDictionary<string, string> Shops = new Dictionary<string, string>
	{
		["SeedShop"] = "Pierre",
		["AnimalShop"] = "Marnie",
		["Blacksmith"] = "Clint",
		["FishShop"] = "Willy",
		["ScienceHouse"] = "Robin",
		["Saloon"] = "Gus",
		["Mine"] = "Dwarf",
		["SandyHouse"] = "Sandy",
		["Sewer"] = "Krobus"
	};

	private IDictionary<string, CharacterInfo> Characters;

	private readonly Dictionary<long, IDictionary<string, CharacterInfo>> FarmerCharacters = new Dictionary<long, IDictionary<string, CharacterInfo>>();

	private CharacterManager CharacterManager;

	private int CurrentNumberOfCompletedBundles;

	private uint CurrentNumberOfCompletedDailyQuests;

	private bool IsReady;

	private ModConfig Config;

	private IDictionary<long, PlayerData> PlayerData;

	public override void Entry(IModHelper helper)
	{
		CharacterManager = new CharacterManager(helper, base.Monitor);
		CharacterManager.LoadCharacters();
		Config = base.Helper.Data.ReadJsonFile<ModConfig>("config.json") ?? new ModConfig();
		base.Helper.Data.WriteJsonFile("config.json", Config);
		helper.Events.GameLoop.GameLaunched += OnGameLaunched;
		helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
		helper.Events.GameLoop.DayStarted += OnDayStarted;
		helper.Events.GameLoop.ReturnedToTitle += OnReturnedToTitle;
		helper.Events.GameLoop.Saving += OnSaving;
		helper.Events.GameLoop.Saved += OnSaved;
	}

	public override object GetApi()
	{
		return CharacterManager;
	}

	private void OnGameLaunched(object sender, GameLaunchedEventArgs e)
	{
		IGenericModConfigMenuApi api = base.Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
		if (api != null)
		{
			api.Register(base.ModManifest, delegate
			{
				Config = new ModConfig();
			}, delegate
			{
				base.Helper.WriteConfig(Config);
			});
			api.AddParagraph(base.ModManifest, () => base.Helper.Translation.Get("config.credits"));
			api.AddSectionTitle(base.ModManifest, () => base.Helper.Translation.Get("config.section.bonus-points"));
			api.AddParagraph(base.ModManifest, () => base.Helper.Translation.Get("config.section.bonus-points.desc"));
			api.AddNumberOption(base.ModManifest, () => Config.WitnessBonus, delegate(int value)
			{
				Config.WitnessBonus = value;
			}, () => base.Helper.Translation.Get("config.witness-bonus.name"), () => base.Helper.Translation.Get("config.witness-bonus.desc"));
			api.AddNumberOption(base.ModManifest, () => Config.StorytellerBonus, delegate(int value)
			{
				Config.StorytellerBonus = value;
			}, () => base.Helper.Translation.Get("config.storyteller-bonus.name"), () => base.Helper.Translation.Get("config.storyteller-bonus.desc"));
			api.AddNumberOption(base.ModManifest, () => Config.UjamaaBonus, delegate(int value)
			{
				Config.UjamaaBonus = value;
			}, () => base.Helper.Translation.Get("config.shop-bonus.name"), () => base.Helper.Translation.Get("config.shop-bonus.desc"));
			api.AddNumberOption(base.ModManifest, () => Config.UmojaBonusFestival, delegate(int value)
			{
				Config.UmojaBonusFestival = value;
			}, () => base.Helper.Translation.Get("config.festivities-bonus.name"), () => base.Helper.Translation.Get("config.festivities-bonus.desc"));
			api.AddNumberOption(base.ModManifest, () => Config.UmojaBonusMarry, delegate(int value)
			{
				Config.UmojaBonusMarry = value;
			}, () => base.Helper.Translation.Get("config.marry-bonus.name"), () => base.Helper.Translation.Get("config.marry-bonus.desc"));
			api.AddNumberOption(base.ModManifest, () => Config.UmojaBonus, delegate(int value)
			{
				Config.UmojaBonus = value;
			}, () => base.Helper.Translation.Get("config.in-law-bonus.name"), () => base.Helper.Translation.Get("config.in-law-bonus.desc"));
			api.AddNumberOption(base.ModManifest, () => Config.UjimaBonusStore, delegate(int value)
			{
				Config.UjimaBonusStore = value;
			}, () => base.Helper.Translation.Get("config.cc-store-bonus.name"), () => base.Helper.Translation.Get("config.cc-store-bonus.desc"));
			api.AddNumberOption(base.ModManifest, () => Config.UjimaBonus, delegate(int value)
			{
				Config.UjimaBonus = value;
			}, () => base.Helper.Translation.Get("config.quest-bonus.name"), () => base.Helper.Translation.Get("config.quest-bonus.desc"));
			api.AddNumberOption(base.ModManifest, () => Config.KuumbaBonus, delegate(int value)
			{
				Config.KuumbaBonus = value;
			}, () => base.Helper.Translation.Get("config.shipping-bonus.name"), () => base.Helper.Translation.Get("config.shipping-bonus.desc"));
		}
	}

	private void OnSaved(object sender, SavedEventArgs e)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(base.Helper.DirectoryPath, Constants.SaveFolderName ?? ""));
		if (directoryInfo.Exists)
		{
			directoryInfo.Delete(recursive: true);
		}
	}

	private void OnDayStarted(object sender, DayStartedEventArgs e)
	{
		FarmerCharacters.Clear();
		Characters = GetFarmerCharacters(Game1.player);
		CurrentNumberOfCompletedBundles = ((CommunityCenter)Game1.getLocationFromName("CommunityCenter")).numberOfCompleteBundles();
		CurrentNumberOfCompletedDailyQuests = Game1.stats.QuestsCompleted;
		if (PlayerData == null)
		{
			PlayerData = LoadPlayerData();
		}
		foreach (Farmer allFarmer in Game1.getAllFarmers())
		{
			PlayerSession.GetSession(allFarmer);
			PlayerData playerData = GetPlayerData(allFarmer);
		}
		PlayerSession.ResetAllSessions();
		PlayerSession.IncrementDailyQuestCounter();
		foreach (Farmer allFarmer2 in Game1.getAllFarmers())
		{
			PlayerData playerData2 = GetPlayerData(allFarmer2);
			playerData2.LastKnownQuestCount = allFarmer2.stats.QuestsCompleted;
			if (playerData2.HasGottenInitialKuumbaBonus && playerData2.LastKnownUniqueItemsShipped == 0)
			{
				playerData2.LastKnownUniqueItemsShipped = allFarmer2.basicShipped.Count();
			}
		}
		if (IsReady)
		{
			return;
		}
		IsReady = true;
		foreach (Farmer allFarmer3 in Game1.getAllFarmers())
		{
			PlayerData playerData3 = GetPlayerData(allFarmer3);
			if (!playerData3.HasGottenInitialUjimaBonus)
			{
				Characters = GetFarmerCharacters(allFarmer3);
				int bundleBonus = MultiplayerRewardLogic.GetBundleBonus(CurrentNumberOfCompletedBundles, Config);
				foreach (CharacterInfo item in Characters.Values.Where((CharacterInfo p) => p.IsShopOwner))
				{
					if (item.TryGetNpc(out var npc))
					{
						AddFriendshipPoints(allFarmer3, npc, bundleBonus);
					}
				}
				base.Monitor.Log($"{allFarmer3.Name}: Gained {bundleBonus} friendship from all store owners for completing {CurrentNumberOfCompletedBundles} {((CurrentNumberOfCompletedBundles > 1) ? "Bundles" : "Bundle")}: {allFarmer3.Name}", LogLevel.Info);
				playerData3.HasGottenInitialUjimaBonus = true;
			}
			if (!playerData3.HasGottenInitialKuumbaBonus)
			{
				int num = allFarmer3.basicShipped.Count();
				int num2 = MultiplayerRewardLogic.ClaimInitialShippingBonus(playerData3, num, Config.KuumbaBonus, Context.IsMainPlayer);
				if (num2 > 0)
				{
					Utility.improveFriendshipWithEveryoneInRegion(allFarmer3, num2, "Town");
					base.Monitor.Log($"Gained {num2} friendship for shipping {num} unique {((num != 1) ? "items" : "item")}: {allFarmer3.Name}", LogLevel.Info);
				}
			}
		}
	}

	private void OnReturnedToTitle(object sender, ReturnedToTitleEventArgs e)
	{
		IsReady = false;
		PlayerData = null;
		Characters = null;
		FarmerCharacters.Clear();
		CurrentNumberOfCompletedBundles = 0;
		CurrentNumberOfCompletedDailyQuests = 0u;
		PlayerSession.ClearAll();
	}

	private static List<Character> AreThereCharactersWithinDistance(Vector2 tile, int tilesAway, GameLocation location)
	{
		List<Character> list = new List<Character>();
		if (location == null)
		{
			return list;
		}
		foreach (NPC character in location.characters)
		{
			if (character != null && Vector2.Distance(character.Tile, tile) <= (float)tilesAway)
			{
				list.Add(character);
			}
		}
		return list;
	}

	private void OnUpdateTicked(object sender, UpdateTickedEventArgs e)
	{
		if (!Context.IsWorldReady || !IsReady)
		{
			return;
		}
		foreach (Farmer farmer in Game1.getAllFarmers())
		{
			Characters = GetFarmerCharacters(farmer);
			FarmerSession session = PlayerSession.GetSession(farmer);
			PlayerData playerData = GetPlayerData(farmer);
			if (session.DaysSinceDailyQuest == 0 && !session.HasTrackedDailyQuest)
			{
				session.DaysSinceDailyQuest = 1;
			}
			foreach (KeyValuePair<string, Friendship> pair in farmer.friendshipData.Pairs)
			{
				if (pair.Key == null || !Characters.TryGetValue(pair.Key, out var value))
				{
					continue;
				}
				Friendship value2 = pair.Value;
				if (value2.IsDivorced())
				{
					continue;
				}
				if (value2.GiftsToday == 1)
				{
					session.ReceivedGift = true;
				}
				if (!farmer.hasTalkedToFriendToday(value.Name))
				{
					continue;
				}
				string text = $"{farmer.UniqueMultiplayerID}_{value.Name}";
				if (session.NearbyTalksSeen.Contains("processed_" + text))
				{
					continue;
				}
				List<Character> list = AreThereCharactersWithinDistance(farmer.Tile, 20, farmer.currentLocation);
				foreach (Character item2 in list)
				{
					if (item2 == null || item2.Name == value.Name || !Characters.TryGetValue(item2.Name, out var _) || !farmer.friendshipData.TryGetValue(item2.Name, out var value4))
					{
						continue;
					}
					if (value4.IsDivorced())
					{
						item2.doEmote(12);
						continue;
					}
					string item = item2.Name + "_" + value.Name;
					session.NearbyTalksSeen.Add(item);
					if (!session.WitnessCount.ContainsKey(item2.Name))
					{
						session.WitnessCount[item2.Name] = 0;
					}
					session.WitnessCount[item2.Name]++;
					int num = session.WitnessCount[item2.Name];
					if ((num & (num - 1)) == 0)
					{
						item2.doEmote(32);
						AddFriendshipPoints(farmer, item2 as NPC, Config.WitnessBonus);
						base.Monitor.Log($"{farmer.Name}: {item2.Name} saw you talking to {value.Name}. +{Config.WitnessBonus} friendship: {item2.Name}", LogLevel.Info);
					}
					else
					{
						base.Monitor.Log($"{farmer.Name}: {item2.Name} saw you talking to {value.Name}. {item2.Name} has seen {num} talks", LogLevel.Info);
					}
				}
				session.NearbyTalksSeen.Add("processed_" + text);
				session.HasTalked = true;
			}
			if (Game1.activeClickableMenu is ShopMenu obj && MultiplayerRewardLogic.TryClaimShopBonus(Game1.player.UniqueMultiplayerID, farmer.UniqueMultiplayerID, Game1.currentLocation?.Name, hasOpenShopMenu: true, base.Helper.Reflection.GetField<Item>(obj, "heldItem").GetValue() != null, (IReadOnlyDictionary<string, string>)Shops, session, out var shopOwnerName))
			{
				if (!Characters.TryGetValue(shopOwnerName, out var value5))
				{
					continue;
				}
				if (value5.TryGetNpc(out var npc))
				{
					AddFriendshipPoints(farmer, npc, Config.UjamaaBonus);
					base.Monitor.Log(shopOwnerName + ": Pleasure doing business with you!", LogLevel.Info);
				}
			}
			long uniqueMultiplayerID = Game1.player.UniqueMultiplayerID;
			long uniqueMultiplayerID2 = farmer.UniqueMultiplayerID;
			GameLocation currentLocation = Game1.currentLocation;
			if (MultiplayerRewardLogic.TryClaimFestivalBonus(uniqueMultiplayerID, uniqueMultiplayerID2, currentLocation != null && currentLocation.currentEvent?.isFestival == true, session))
			{
				Utility.improveFriendshipWithEveryoneInRegion(farmer, Config.UmojaBonusFestival, "Town");
				foreach (KeyValuePair<string, Friendship> pair2 in farmer.friendshipData.Pairs)
				{
					if (pair2.Key != null)
					{
						string key = pair2.Key;
						Friendship value6 = pair2.Value;
						if (Characters.TryGetValue(key, out var value7) && value7.TryGetNpc(out var npc2) && npc2.currentLocation == Game1.currentLocation)
						{
							npc2.doEmote(value6.IsDivorced() ? 12 : 32);
						}
					}
				}
				base.Monitor.Log("The villagers are glad you came, " + farmer.Name + "!", LogLevel.Info);
				session.HasEnteredFestival = true;
			}
			Friendship value8;
			bool marriedToday = !string.IsNullOrWhiteSpace(farmer.spouse) && farmer.friendshipData.TryGetValue(farmer.spouse, out value8) && value8.IsMarried() && value8.WeddingDate?.TotalDays == Game1.Date.TotalDays;
			if (MultiplayerRewardLogic.ClaimFamilyEvent(playerData, Game1.Date.TotalDays, marriedToday, farmer.getChildren().Count) && !string.IsNullOrWhiteSpace(farmer.spouse))
			{
				IDictionary<string, CharacterInfo> characters = (FarmerCharacters[farmer.UniqueMultiplayerID] = GetCharacters(farmer));
				Characters = characters;
				if (Characters.TryGetValue(farmer.spouse, out var value9) && value9 != null)
				{
					foreach (CharacterRelationship item3 in value9.Relationships.Where((CharacterRelationship p) => p.IsUnlockedFor(farmer)))
					{
						if (item3.Character.TryGetNpc(out var npc3))
						{
							if (item3.IsFamily)
							{
								AddFriendshipPoints(farmer, npc3, Config.UmojaBonusMarry);
								base.Monitor.Log($"{item3}: {farmer.Name} married into the family, received +{Config.UmojaBonusMarry} friendship", LogLevel.Info);
							}
							else
							{
								AddFriendshipPoints(farmer, npc3, Config.UmojaBonusMarry / 2);
								base.Monitor.Log($"{item3}: {farmer.Name} married a friend, received +{Config.UmojaBonusMarry / 2} friendship", LogLevel.Info);
							}
						}
					}
				}
				session.HasProcessedWeddingOrBirth = true;
			}
			uint num2 = farmer.stats.Get("BillboardQuestsDone");
			uint num3 = playerData.LastKnownBillboardQuestCount ?? num2;
			if (num2 > num3)
			{
				session.DaysSinceDailyQuest = 0;
				session.HasTrackedDailyQuest = true;
				playerData.LastDailyQuestDay = Game1.Date.TotalDays;
			}
			playerData.LastKnownBillboardQuestCount = num2;
		}
	}

	private void OnSaving(object sender, SavingEventArgs e)
	{
		foreach (Farmer farmer in Game1.getAllFarmers())
		{
			IDictionary<string, CharacterInfo> characters = (FarmerCharacters[farmer.UniqueMultiplayerID] = GetCharacters(farmer));
			Characters = characters;
			FarmerSession session = PlayerSession.GetSession(farmer);
			foreach (CharacterInfo value3 in Characters.Values)
			{
				if (value3.IsUnlockedFor(farmer) && value3.TryGetNpc(out var npc))
				{
					int num = value3.Relationships.Count((CharacterRelationship p) => p.IsUnlockedFor(farmer) && farmer.friendshipData.ContainsKey(p.Character.Name) && farmer.friendshipData[p.Character.Name].GiftsToday > 0);
					if (num > 0)
					{
						AddFriendshipPoints(farmer, npc, Config.StorytellerBonus * num);
						base.Monitor.Log($"{farmer.Name}: {value3.Name}'s friendship raised {Config.StorytellerBonus * num} for gifting to someone they love.", LogLevel.Info);
					}
				}
			}
			if (!string.IsNullOrWhiteSpace(farmer.spouse) && Characters.TryGetValue(GetFarmerCharacterKey(farmer), out var value) && Characters.TryGetValue(farmer.spouse, out var value2))
			{
				bool flag = false;
				foreach (CharacterRelationship relationship in value.Relationships)
				{
					if (relationship.IsFamily && relationship.IsUnlockedFor(farmer) && farmer.friendshipData.ContainsKey(relationship.Character.Name) && farmer.friendshipData[relationship.Character.Name].GiftsToday > 0)
					{
						flag = true;
						break;
					}
				}
				if (flag)
				{
					foreach (CharacterRelationship relationship2 in value2.Relationships)
					{
						if (relationship2.IsFamily && relationship2.IsUnlockedFor(farmer) && relationship2.Character.TryGetNpc(out var npc2))
						{
							AddFriendshipPoints(farmer, npc2, Config.UmojaBonus);
							base.Monitor.Log($"{farmer.Name}: {relationship2}'s Friendship raised {Config.UmojaBonus} for loving your family.", LogLevel.Info);
						}
					}
				}
			}
			CommunityCenter communityCenter = (CommunityCenter)Game1.getLocationFromName("CommunityCenter");
			int num2 = communityCenter.numberOfCompleteBundles();
			if (CurrentNumberOfCompletedBundles < num2)
			{
				int num3 = num2 - CurrentNumberOfCompletedBundles;
				int bundleBonus = MultiplayerRewardLogic.GetBundleBonus(num3, Config);
				foreach (CharacterInfo item in Characters.Values.Where((CharacterInfo p) => p.IsShopOwner))
				{
					if (item.TryGetNpc(out var npc3))
					{
						AddFriendshipPoints(farmer, npc3, bundleBonus);
					}
				}
				base.Monitor.Log($"{farmer.Name} Gained {bundleBonus} friendship with all store owners for completing {num3} bundles today.", LogLevel.Info);
			}
			int num4 = MultiplayerRewardLogic.ClaimPersistentQuestBonus(GetPlayerData(farmer), Game1.Date.TotalDays, Config.UjimaBonus);
			if (num4 > 0)
			{
				Utility.improveFriendshipWithEveryoneInRegion(farmer, num4, "Town");
				base.Monitor.Log($"Gained {num4} friendship with everyone for completing a daily quest.", LogLevel.Info);
			}
			else if (session.DaysSinceDailyQuest >= 3)
			{
				session.HasTrackedDailyQuest = false;
			}
			PlayerData playerData = GetPlayerData(farmer);
			int num5 = MultiplayerRewardLogic.ClaimShippingDeltaBonus(playerData, farmer.basicShipped.Count(), Config.KuumbaBonus, Context.IsMainPlayer);
			if (num5 > 0)
			{
				Utility.improveFriendshipWithEveryoneInRegion(farmer, num5, "Town");
				base.Monitor.Log($"Gained {num5} friendship with everyone for shipping new items.", LogLevel.Info);
			}
			if (Context.IsMainPlayer && PlayerData != null)
			{
				base.Helper.Data.WriteSaveData("data", PlayerData);
			}
		}
	}

	private static string GetFarmerCharacterKey(Farmer farmer)
	{
		return $"PotC/Farmer/{farmer.UniqueMultiplayerID}";
	}

	private IDictionary<string, CharacterInfo> GetFarmerCharacters(Farmer farmer)
	{
		if (!FarmerCharacters.TryGetValue(farmer.UniqueMultiplayerID, out var value))
		{
			value = (FarmerCharacters[farmer.UniqueMultiplayerID] = GetCharacters(farmer));
		}
		return value;
	}

	private IDictionary<string, CharacterInfo> GetCharacters(Farmer farmer)
	{
		IDictionary<string, CharacterInfo> dictionary = CharacterManager.CreateRuntimeCharacters();
		HashSet<string> hashSet = new HashSet<string>(Shops.Values);
		foreach (CharacterInfo value3 in dictionary.Values)
		{
			value3.IsShopOwner = hashSet.Contains(value3.Name);
		}
		CharacterInfo characterInfo = new CharacterInfo(GetFarmerCharacterKey(farmer), farmer.IsMale, CharacterType.Player)
		{
			OwnerFarmerId = farmer.UniqueMultiplayerID
		};
		dictionary[characterInfo.Name] = characterInfo;
		CharacterInfo value = null;
		if (farmer.spouse != null && farmer.friendshipData.TryGetValue(farmer.spouse, out var value2) && value2.IsMarried())
		{
			if (!dictionary.TryGetValue(farmer.spouse, out value))
			{
				value = new CharacterInfo(farmer.spouse, Utility.isMale(farmer.spouse));
				dictionary[value.Name] = value;
			}
			AddRelationship(characterInfo, characterInfo.IsMale ? Relationship.Husband : Relationship.Wife, value, value.IsMale ? Relationship.Husband : Relationship.Wife);
			foreach (CharacterRelationship item in value.Relationships.ToList())
			{
				if (item.Relationship.TryGetMarriageDerivedRelationship(characterInfo.IsMale, out var playerToRelative, out var relativeToPlayer))
				{
					AddRelationship(characterInfo, relativeToPlayer, item.Character, playerToRelative);
				}
			}
		}
		List<NPC> allVillagers = Utility.getAllVillagers();
		List<NPC> allCharacters = Utility.getAllCharacters();
		foreach (NPC allCharacter in Utility.getAllCharacters())
		{
			if (allCharacter.IsVillager && !dictionary.ContainsKey(allCharacter.Name))
			{
				dictionary[allCharacter.Name] = new CharacterInfo(allCharacter.Name, allCharacter.Gender == Gender.Male);
			}
		}
		foreach (Child child in farmer.getChildren())
		{
			CharacterInfo characterInfo2 = new CharacterInfo(child.Name, child.Gender == Gender.Male, CharacterType.Child)
			{
				OwnerFarmerId = farmer.UniqueMultiplayerID
			};
			dictionary[characterInfo2.Name] = characterInfo2;
			AddRelationship(characterInfo, characterInfo.IsMale ? Relationship.Father : Relationship.Mother, characterInfo2, characterInfo2.IsMale ? Relationship.Son : Relationship.Daughter);
			if (value == null)
			{
				continue;
			}
			foreach (CharacterRelationship relationship in value.Relationships)
			{
				switch (relationship.Relationship)
				{
				case Relationship.Grandfather:
				case Relationship.Grandmother:
					AddRelationship(characterInfo2, characterInfo2.IsMale ? Relationship.GreatGrandson : Relationship.GreatGranddaughter, relationship.Character, relationship.Character.IsMale ? Relationship.GreatGrandfather : Relationship.GreatGrandmother);
					break;
				case Relationship.Father:
				case Relationship.Mother:
				case Relationship.StepFather:
				case Relationship.StepMother:
					AddRelationship(characterInfo2, characterInfo2.IsMale ? Relationship.Grandson : Relationship.Granddaughter, relationship.Character, relationship.Character.IsMale ? Relationship.Grandfather : Relationship.Grandmother);
					break;
				case Relationship.Brother:
				case Relationship.Sister:
				case Relationship.HalfBrother:
				case Relationship.HalfSister:
					AddRelationship(characterInfo2, characterInfo2.IsMale ? Relationship.Nephew : Relationship.Niece, relationship.Character, relationship.Character.IsMale ? Relationship.Uncle : Relationship.Aunt);
					break;
				case Relationship.Niece:
				case Relationship.Nephew:
					AddRelationship(characterInfo2, Relationship.Cousin, relationship.Character, Relationship.Cousin);
					break;
				case Relationship.Son:
				case Relationship.Daughter:
					AddRelationship(characterInfo2, (!characterInfo2.IsMale) ? Relationship.Sister : Relationship.Brother, relationship.Character, (!relationship.Character.IsMale) ? Relationship.Sister : Relationship.Brother);
					break;
				}
			}
			AddRelationship(value, value.IsMale ? Relationship.Father : Relationship.Mother, characterInfo2, characterInfo2.IsMale ? Relationship.Son : Relationship.Daughter);
		}
		return dictionary;
	}

	private void AddRelationship(CharacterInfo left, Relationship leftType, CharacterInfo right, Relationship rightType)
	{
		left.AddRelationship(rightType, right);
		right.AddRelationship(leftType, left);
	}

	private void AddFriend(CharacterInfo left, CharacterInfo right)
	{
		AddRelationship(left, Relationship.Friend, right, Relationship.Friend);
	}

	private void AddFriendshipPoints(Farmer farmer, NPC npc, int points)
	{
		if (npc != null && farmer != null && (Characters == null || !Characters.TryGetValue(npc.Name, out var value) || value.IsUnlockedFor(farmer, npc.currentLocation)))
		{
			farmer.changeFriendship(points, npc);
		}
	}

	private static int GetCurrentDayKey()
	{
		int num = Game1.currentSeason switch
		{
			"spring" => 0, 
			"summer" => 100, 
			"fall" => 200, 
			"winter" => 300, 
			_ => 400, 
		};
		return Game1.year * 1000 + num + Game1.dayOfMonth;
	}

	private PlayerData GetPlayerData(Farmer farmer)
	{
		long key = farmer?.UniqueMultiplayerID ?? 0;
		if (!PlayerData.TryGetValue(key, out var value))
		{
			value = new PlayerData();
			PlayerData[key] = value;
		}
		if (!value.LastKnownQuestCount.HasValue)
		{
			value.LastKnownQuestCount = farmer.stats.QuestsCompleted;
		}
		PlayerData playerData = value;
		uint? lastKnownBillboardQuestCount = playerData.LastKnownBillboardQuestCount;
		uint valueOrDefault = lastKnownBillboardQuestCount.GetValueOrDefault();
		if (!lastKnownBillboardQuestCount.HasValue)
		{
			valueOrDefault = farmer.stats.Get("BillboardQuestsDone");
			uint? lastKnownBillboardQuestCount2 = valueOrDefault;
			playerData.LastKnownBillboardQuestCount = lastKnownBillboardQuestCount2;
		}
		return value;
	}

	private IDictionary<long, PlayerData> LoadPlayerData()
	{
		List<string> list = new List<string>();
		IDictionary<long, PlayerData> dictionary = TryReadPlayerDataFormat<Dictionary<long, PlayerData>>(list);
		if (dictionary != null)
		{
			return dictionary;
		}
		Dictionary<string, PlayerData> dictionary2 = TryReadPlayerDataFormat<Dictionary<string, PlayerData>>(list);
		if (dictionary2 != null)
		{
			return PlayerDataMigration.ConvertStringKeyed(dictionary2, Game1.player.UniqueMultiplayerID);
		}
		Dictionary<string, bool> legacyFlags = TryReadPlayerDataFormat<Dictionary<string, bool>>(list);
		if (PlayerDataMigration.TryConvertLegacyFlagMap(legacyFlags, Game1.player.UniqueMultiplayerID, out var migratedData))
		{
			return migratedData;
		}
		PlayerData playerData = TryReadPlayerDataFormat<PlayerData>(list);
		if (playerData != null)
		{
			return PlayerDataMigration.WrapLegacyPlayerData(playerData, Game1.player.UniqueMultiplayerID);
		}
		if (list.Count > 0)
		{
			base.Monitor.Log("LoadPlayerData: couldn't read known formats (" + string.Join(" | ", list) + "). Falling back to empty data.", LogLevel.Warn);
		}
		return new Dictionary<long, PlayerData>();
	}

	private T TryReadPlayerDataFormat<T>(ICollection<string> errors) where T : class
	{
		try
		{
			return base.Helper.Data.ReadSaveData<T>("data") ?? base.Helper.Data.ReadJsonFile<T>(Constants.SaveFolderName + "/config.json");
		}
		catch (Exception ex)
		{
			errors.Add(typeof(T).Name + ": " + ex.Message);
			return null;
		}
	}
}
