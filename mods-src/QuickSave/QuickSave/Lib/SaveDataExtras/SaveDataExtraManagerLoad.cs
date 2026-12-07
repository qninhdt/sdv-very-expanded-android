using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Netcode;
using QuickSave.Lib.SaveDataExtras.Location;
using QuickSave.Lib.SaveDataExtras.Npc;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Buffs;
using StardewValley.Extensions;
using StardewValley.Inventories;
using StardewValley.Locations;
using StardewValley.Monsters;
using StardewValley.Network;
using StardewValley.Objects;
using StardewValley.Pathfinding;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using static QuickSave.ModEntry;

namespace QuickSave.Lib.SaveDataExtras
{
    internal partial class SaveDataExtraManager
    {
        private static void ApplyMineShaftData(GameStateExtra extraData)
        {
            foreach (var mine in extraData.ActiveMines) {
                try {
                    MineShaft.activeMines.Add(mine.DeserializeXML<MineShaft>());
                } catch (Exception ex) {
                    ModEntry.Monitor.Log("Unable to parse MineShaft.activeMines:\n" + ex.Message, LogLevel.Error);
                }
            }

            foreach (var mine in MineShaft.activeMines) {
                if (!extraData.Mines.TryGetValue(mine.NameOrUniqueName, out var extra))
                    return;

                var overlap = Game1.getOnlineFarmers().FirstOrDefault(farmer => farmer.currentLocation?.NameOrUniqueName == mine.NameOrUniqueName);
                if (overlap is not null)
                    Game1.currentLocation = mine; //TODO: Multiplayer not supported

                if (extra.RecentlyActivatedCalicoStatue != Point.Zero) {
                    mine.recentlyActivatedCalicoStatue.fieldChangeEvent -= mine.calicoStatueActivated;
                    mine.recentlyActivatedCalicoStatue.Value = extra.RecentlyActivatedCalicoStatue;
                }

                FieldRef_Mine_lifespan.SetValue(mine, extra.Lifespan);
                ((NetBool)FieldRef_Mine_elevatorShouldDing.GetValue(mine)).Value = extra.ElevatorShouldDing;
                ((NetInt)FieldRef_Mine_netMineLevel.GetValue(mine)).Value = extra.NetMineLevel;
                ((NetIntDelta)FieldRef_Mine_netStonesLeftOnThisLevel.GetValue(mine)).Value = extra.NetStonesLeftOnThisLevel;
                ((NetVector2)FieldRef_Mine_netTileBeneathLadder.GetValue(mine)).Value = extra.NetTileBeneathLadder;
                ((NetVector2)FieldRef_Mine_netTileBeneathElevator.GetValue(mine)).Value = extra.NetTileBeneathElevator;
                mine.calicoStatueSpot.Value = extra.CalicoStatueSpot;
                ((NetPoint)FieldRef_Mine_netElevatorLightSpot.GetValue(mine)).Value = extra.NetElevatorLightSpot;
                ((NetBool)FieldRef_Mine_netIsSlimeArea.GetValue(mine)).Value = extra.NetIsSlimeArea;
                ((NetBool)FieldRef_Mine_netIsMonsterArea.GetValue(mine)).Value = extra.NetIsMonsterArea;
                ((NetBool)FieldRef_Mine_netIsTreasureRoom.GetValue(mine)).Value = extra.NetIsTreasureRoom;
                ((NetBool)FieldRef_Mine_netIsDinoArea.GetValue(mine)).Value = extra.NetIsDinoArea;
                ((NetBool)FieldRef_Mine_netIsQuarryArea.GetValue(mine)).Value = extra.NetIsQuarryArea;
                ((NetBool)FieldRef_Mine_netAmbientFog.GetValue(mine)).Value = extra.NetAmbientFog;
                ((NetColor)FieldRef_Mine_netLighting.GetValue(mine)).Value = extra.NetLighting;
                ((NetColor)FieldRef_Mine_netFogColor.GetValue(mine)).Value = extra.NetFogColor;

                mine.rainbowLights.Value = extra.RainbowLights;
                mine.isLightingDark.Value = extra.IsLightingDark;

                ApplyGameLocationData(mine, extra);
                mine.reloadMap(); //In theory in SP only the currenlocation has to be reloaded, if it is a mineshaft
                Helper.Reflection.GetMethod(mine, "resetLocalState").Invoke();

                mine.mapImageSource.Value = extra.MapImageSource;

                var createLadderAt = (NetVector2Dictionary<bool, NetBool>)FieldRef_Mine_createLadderAtEvent.GetValue(mine);
                foreach (var ladder in extra.CreateLadderAtEvent)
                    createLadderAt.TryAdd(ladder.Key, ladder.Value);

                var createLaddersDown = (NetPointDictionary<bool, NetBool>)FieldRef_Mine_createLadderDownEvent.GetValue(mine);
                foreach (var kvp in extra.CreateLadderDownEvent)
                    createLaddersDown.TryAdd(kvp.Key.ToPoint(), kvp.Value); //This must happen after reloadMap!

                //Prevent CoalCarts from being always filled after reload
                if (mine.mineLevel % 10 != 0) {
                    var backLayer = mine.map.RequireLayer("Back");
                    for (int i = 0; i < backLayer.LayerWidth; i++)
                        for (int j = 0; j < backLayer.LayerHeight; j++)
                            mine.checkForMapAlterations(i, j);
                }
            }
        }

        private static void ApplyAdditonalObjectData(GameLocation location, Dictionary<Vector2, ObjectExtra> objectData)
        {
            foreach (var extraKVP in objectData) {
                var extra = extraKVP.Value;
                var obj = location.getObjectAtTile((int)extraKVP.Key.X, (int)extraKVP.Key.Y);
                if (obj is null)
                    continue;

                if (obj is BreakableContainer container) {
                    ((NetInt)FieldRef_BreakableContainer_debris.GetValue(container)).Value = extra.Container_Debris;
                    ((NetInt)FieldRef_BreakableContainer_health.GetValue(container)).Value = extra.Container_Health;
                    ((NetString)FieldRef_BreakableContainer_hitSound.GetValue(container)).Value = extra.Container_HitSound;
                    ((NetString)FieldRef_BreakableContainer_breakSound.GetValue(container)).Value = extra.Container_BreakSound;
                    ((NetRectangle)FieldRef_BreakableContainer_breakDebrisSource.GetValue(container)).Value = extra.Container_BreakDebrisSource;
                    ((NetRectangle)FieldRef_BreakableContainer_breakDebrisSource2.GetValue(container)).Value = extra.Container_BreakDebrisSource2;
                    continue;
                }
            }
        }

        private static void ApplyVolcanoDungeonData(GameStateExtra extraData)
        {
            //VolcanoDungeon.activeLevels = extraData.ActiveVolcanoDungeons.DeserializeXML<List<VolcanoDungeon>>();
            foreach (var dungeon in VolcanoDungeon.activeLevels) {
                if (!extraData.VolcanoDungeons.TryGetValue(dungeon.NameOrUniqueName, out var extra))
                    return;

                var overlap = Game1.getOnlineFarmers().FirstOrDefault(farmer => farmer.currentLocation?.NameOrUniqueName == dungeon.NameOrUniqueName);
                if (overlap is not null)
                    Game1.currentLocation = dungeon; //TODO: Multiplayer not supported

                if (!string.IsNullOrEmpty(extra.Characters)) {
                    try {
                        var characters = extra.Characters.DeserializeXML<List<NPC>>();
                        dungeon.characters.Clear();
                        foreach (var character in characters)
                            dungeon.characters.Add(character);
                    } catch (Exception ex) {
                        ModEntry.Monitor.LogOnce($"Unable to deserialize characters for {dungeon.NameOrUniqueName}: {ex.Message}", LogLevel.Warn);
                    }
                }

                var couldntFullyParse = false;
                dungeon.Objects.Clear();
                foreach (var objKVP in extra.Objects) {
                    try {
                        var obj = objKVP.Value.DeserializeXML<ParsableObject>();
                        dungeon.Objects.Add(objKVP.Key, obj);

                    } catch (Exception ex) {
                        ModEntry.Monitor.Log($"Unable to deserialize object for {dungeon.NameOrUniqueName}: {ex.Message}", DebugLogLevel);
                    }
                }
                if (couldntFullyParse)
                    ModEntry.Monitor.LogOnce($"Failed to deserialize some objects for {dungeon.NameOrUniqueName}", LogLevel.Warn);

                ApplyGameLocationData(dungeon, extra);
                dungeon.reloadMap(); //In theory in SP only the currenlocation has to be reloaded, if it is a volcano dungeon

                foreach (var tile in dungeon.cooledLavaTiles.Pairs.Where(e => e.Value))
                    dungeon.removeTileProperty((int)tile.Key.X, (int)tile.Key.Y, "Buildings", "Passable");

                dungeon.cooledLavaTiles.Clear();
                dungeon.localCooledLavaTiles.Clear();
                foreach (var cooledLavaTile in extra.CooledLavaTiles) {
                    dungeon.cooledLavaTiles.Add(cooledLavaTile.Key, cooledLavaTile.Value);
                    dungeon.UpdateLavaNeighbor((int)cooledLavaTile.Key.X, (int)cooledLavaTile.Key.Y);
                }

                dungeon.generationSeed.Value = extra.GenerationSeed;
                dungeon.layoutIndex.Value = extra.LayoutIndex;
            }
        }

        private static void ApplyGameLocationData(GameStateExtra extraData)
        {
            MineShaft.activeMines.Clear();
            Utility.ForEachLocation(location => {
                if (!extraData.GameLocations.TryGetValue(location.NameOrUniqueName, out var extra))
                    return true;

                ApplyGameLocationData(location, extra);

                return true;
            }, true, true);

            ApplyMineShaftData(extraData);
            ApplyVolcanoDungeonData(extraData);
        }

        private static void ApplyGameLocationData(GameLocation location, GameLocationExtra extra)
        {
            location.mapPath.Value = extra.MapPath;
            location.debris.Clear();
            foreach (var itemKVP in extra.FloatingItems) {
                Item item = itemKVP.Value.DeserializeXML<ParsableItem>();
                if (item is null)
                    continue;
                var debris = new Debris();
                debris.item = item;
                debris.item.resetState();
                debris.InitializeItem(item.QualifiedItemId);
                Chunk chunk = new(itemKVP.Key, 0f, 0f, 0) { bounces = 3 };
                chunk.hasPassedRestingLineOnce.Value = true;

                debris.Chunks.Add(chunk);
                location.debris.Add(debris);
            }

            try {
                ApplyInteriorDoors(location, extra.InteriorDoors);
            } catch (Exception ex) {
                ModEntry.Monitor.Log($"Error while trying to apply interior doors to {location.NameOrUniqueName}:\n {ex}", LogLevel.Error);
            }


            if (location.lightGlows.Count == 0)
                location.addLightGlows();

            ApplyAdditonalObjectData(location, extra.ObjectExtras);

            if (location is Submarine submarine && extra is SubmarineExtra submarineExtra)
                ApplySubmarineLocationData(submarine, submarineExtra);

            location.fishSplashPoint.Value = extra.FishSplashPoint.ToPoint();
            FieldRef_GameLocation_fishSplashPointTime.SetValue(location, extra.FishSplashPointTime);
        }

        private static void ApplySubmarineLocationData(Submarine submarine, SubmarineExtra extra)
        {
            submarine.submerged.Value = extra.Submerged;
            submarine.ascending.Value = extra.Ascending;
            FieldRef_Submarine_curtainMovement.SetValue(submarine, extra.CurtainMovement);
            FieldRef_Submarine_curtainOpenPercent.SetValue(submarine, extra.CurtainOpenPercent);
            FieldRef_Submarine_submergeTimer.SetValue(submarine, extra.SubmergeTimer);
            FieldRef_Submarine_ambientLightTargetColor.SetValue(submarine, extra.AmbientLightTargetColor);
            FieldRef_Submarine_hasLitSubmergeLight.SetValue(submarine, extra.HasLitSubmergeLight);
            FieldRef_Submarine_hasLitAscendLight.SetValue(submarine, extra.HasLitAscendingLight);
            FieldRef_Submarine_doneUntilReset.SetValue(submarine, extra.DoneUntilReset);
            FieldRef_Submarine_localAscending.SetValue(submarine, extra.LocalAscending);
        }

        private static void ApplyInteriorDoors(GameLocation location, Dictionary<Vector2, InteriorDoorExtra> extraDict)
        {
            location.interiorDoors.ResetSharedState(); //Fills internal array of doors

            foreach (var door in location.interiorDoors.Doors) {
                if (extraDict.TryGetValue(door.Position.ToVector2(), out var extra)) {

                    if (door.Tile is null) {
                        var layer = location.Map.RequireLayer("Buildings");
                        var tile = layer.Tiles[new(door.Position.X, door.Position.Y)]
                            ?? new xTile.Tiles.StaticTile(layer, location.Map.TileSheets.First(), xTile.Tiles.BlendMode.Alpha, 120);
                        if (layer.Tiles.Array.GetLength(0) <= door.Position.X || layer.Tiles.Array.GetLength(1) <= door.Position.Y)
                            continue; //Doors were configured out of bounds by mod author. Just ignore

                        layer.Tiles[new(door.Position.X, door.Position.Y)] = tile;
                        door.Tile = tile;

                        if (extra.HadTile) {
                            foreach (var property in extra.DoorTileProperties)
                                tile.Properties.TryAdd(property.Key, property.Value);

                            tile.TileIndex = extra.DoorTileIndex;
                        }
                    }

                    door.Value = extra.IsOpen;
                    door.ResetLocalState();

                    if (extra.HadSprite) {
                        door.Sprite = new TemporaryAnimatedSprite("LooseSprites\\Cursors", extra.SourceRectangle, 100f, 4, 1, new Vector2(door.Position.X, door.Position.Y - 2) * 64f, flicker: false, extra.Flipped, (float)((door.Position.Y + 1) * 64 - 12) / 10000f, 0f, Color.White, 4f, 0f, 0f, 0f);
                        door.Sprite.animationLength = extra.IsOpen ? 1 : 4;
                        door.Sprite.paused = extra.AnimationPaused;
                        door.Sprite.holdLastFrame = true;
                    }

                    door.ApplyMapModifications();
                } else {
                    //ModEntry.Monitor.Log($"InteriorDoor without extraData after quickload: {door.Location?.Name} - {door.Position} - SpriteIsNull: {door.Sprite is null}", DebugLogLevel);
                }
            }
        }

        private static void ApplyShippingBinData(GameStateExtra extraData)
        {
            var farm = Game1.getFarm();
            foreach (var entry in extraData.ShippingBins) {
                var farmer = Game1.getFarmer(entry.Key);
                var inventory = entry.Value.DeserializeXML<Inventory>();

                if (inventory?.Any() == false)
                    continue;

                var bin = farm.getShippingBin(farmer);
                bin.Clear(); //Should be empty anyway
                bin.AddRange(inventory);
                farm.lastItemShipped = bin.Last();
            }
        }

        private static void ApplyNetWorldStateData(NetWorldStateExtra extraData)
        {
            var net = Game1.netWorldState.Value;

            net.IsSubmarineLocked = extraData.IsSubmarineLocked;
        }
        private static void ApplyFarmerData(GameStateExtra extraData)
        {
            foreach (var farmerDataKVP in extraData.Farmers) {
                var farmerData = farmerDataKVP.Value;

                if (Game1.GetPlayer(farmerDataKVP.Key) is not Farmer farmer)
                    continue;

                farmer.FacingDirection = farmerData.FacingDirection;
                farmer.CurrentToolIndex = farmerData.CurrentToolIndex;

                farmer.swimming.Value = farmerData.Swimming;
                farmer.swimTimer = farmerData.SwimTimer;
                farmer.bathingClothes.Value = farmerData.BathingClothes;
                farmer.canOnlyWalk = farmerData.CanOnlyWalk;

                ApplyFarmerTeam(farmer, farmerData.FarmerTeamExtra);
                ApplyFarmerBuffs(farmer, farmerData.AppliedBuffs);
                ApplyFarmerMount(farmer, farmerData.Mount);
                ApplyFarmerLocation(farmer, farmerData);
                continue;
            }
        }

        private static void ApplyFarmerLocation(Farmer farmer, FarmerExtra farmerData)
        {

            if (farmer.currentLocation.NameOrUniqueName != farmerData.Location && Game1.getLocationFromName(farmerData.Location) is GameLocation location) {
                farmer.warpFarmer(new Warp(0, 0, farmerData.Location, (int)farmerData.Position.X / 64, (int)farmerData.Position.Y / 64, false));
                Game1.fadeToBlackAlpha = 1f;

            } else
                farmer.Position = farmerData.Position;
        }


        /// <summary>
        /// Removed temporarily.
        /// Might solve the issue of players being teleported back to bed.
        /// At least for the volcano dungeons it can happen that the map bounds don't
        /// get updated in time.
        /// </summary>
        private static void CheckFarmerOutOfBounds(Farmer farmer, Vector2 position)
        {
            var loc = farmer.currentLocation;
            var map = loc.Map;

            if (map.DisplayWidth > farmer.Position.X && map.DisplayHeight > farmer.Position.Y) {
                farmer.Position = position;
                return;
            }

            var defaultArrival = GameLocation.GetData(loc.Name)?.DefaultArrivalTile;

            if (defaultArrival.HasValue)
                farmer.Position = new(defaultArrival.Value.X * 64, defaultArrival.Value.Y * 64);
            else {
                var bed = loc.furniture.FirstOrDefault(el => el is BedFurniture);

                if (bed is null)
                    BedFurniture.ApplyWakeUpPosition(farmer);
                else
                    farmer.Position = new Vector2(bed.TileLocation.X * 64, (bed.TileLocation.Y + 1) * 64);
            }
        }


        private static Dictionary<NPC, NPCExtra> _npcsWithChangedLocations = new();
        private static void ApplyNPCData(GameStateExtra extraData)
        {
            _npcsWithChangedLocations.Clear();

            Utility.ForEachCharacter(npc => {
                if (npc is Monster monster)
                    ApplyMonsterData(monster, extraData.Monsters);

                else {
                    if (!extraData.NPCs.TryGetValue(npc.Name, out var npcData))
                        return true;

                    if (npc is null or Monster)
                        return true;

                    ApplyNPCData(npc, npcData);
                }

                if (npc.Sprite?.Texture is null)
                    return true;

                return true;
            }, true);

            ApplyNPCDataOutsideOfCollection();
        }

        private static void ApplyNPCDataOutsideOfCollection()
        {
            foreach (var npcKvp in _npcsWithChangedLocations) {
                ApplyNPCData(npcKvp.Key, npcKvp.Value, true);
            }

            _npcsWithChangedLocations.Clear();
        }

        private static FieldInfo? FieldRef_Monster_onCollision = typeof(Monster).GetField("onCollision", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static MethodInfo? MethodRef_Bug_collide = typeof(Bug).GetMethod("collide", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static TypeInfo? TypeRef_Monster_collisionBehavior = typeof(Monster).GetNestedType("collisionBehavior", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetTypeInfo();
        private static void ApplyMonsterData(Monster monster, List<KeyValuePair<string, KeyValuePair<string, MonsterExtra>>> monsterData)
        {
            if (monster.Sprite?.Texture is null) {
                var spriteName = "Characters\\Monsters\\" + monster.Name;
                if (Game1.content.DoesAssetExist<Texture2D>(spriteName))
                    monster.Sprite = new AnimatedSprite(spriteName);
                else
                    monster.reloadSprite();
            }

            if (monster.modData.TryGetValue(Guid_ModData, out var guid)) {
                foreach (var data in monsterData) {
                    if (data.Value.Key != guid)
                        continue;

                    var location = Game1.getLocationFromName(data.Key);
                    if (location is null)
                        continue;

                    ApplyMonsterData(monster, data.Value.Value, location);
                    break;
                }
            }
        }

        private static void ApplyMonsterData(Monster monster, MonsterExtra extra, GameLocation location)
        {
            ApplyNPCData(monster, extra);

            if (location is MineShaft mine)
                mine.BuffMonsterIfNecessary(monster);

            if (monster is Bug bug)
                ApplyBugData(bug, extra);

            else if (monster is Bat bat) {
                ((NetInt)FieldRef_Bat_wasHitCounter.GetValue(bat)).Value = extra.Bat_WasHitCounter;
                ((NetBool)FieldRef_Bat_turningRight.GetValue(bat)).Value = extra.Bat_TurningRight;
                ((NetBool)FieldRef_Bat_seenPlayer.GetValue(bat)).Value = extra.Bat_SeenPlayer;
                bat.cursedDoll.Value = extra.Bat_CursedDoll;
                bat.hauntedSkull.Value = extra.Bat_HauntedSkull;
                bat.magmaSprite.Value = extra.Bat_MagmaSprite;
                bat.canLunge.Value = extra.Bat_CanLunge;

            } else if (monster is BigSlime bigSlime) {
                bigSlime.c.Value = extra.BigSlime_Color;
                bigSlime.heldItem.Value = extra.BigSlime_HeldItem.DeserializeXML<ParsableItem>();

            } else if (monster is Ghost ghost) {
                ghost.currentState.Value = extra.Ghost_CurrentState;
                ghost.variant.Value = extra.Ghost_Variant;

            } else if (monster is GreenSlime slime) {
                slime.prismatic.Value = extra.Slime_Prismatic;

            } else if (monster is Grub grub) {
                ((NetBool)FieldRef_Grub_pupating.GetValue(grub)).Value = extra.Grub_Pupating;
                ((NetFloat)FieldRef_Grub_targetRotation.GetValue(grub)).Value = extra.Grub_TargetRotation;

            } else if (monster is MetalHead metalHead) {
                metalHead.c.Value = extra.MetalHead_Color;

            } else if (monster is Mummy mummy) {
                mummy.reviveTimer.Value = extra.Mummy_ReviveTimer;

            } else if (monster is RockCrab rockCrab) {
                ((NetBool)FieldRef_RockCrab_shellGone.GetValue(rockCrab)).Value = extra.RockCrab_ShellGone;
                ((NetInt)FieldRef_RockCrab_shellHealth.GetValue(rockCrab)).Value = extra.RockCrab_ShellHealth;
                ((NetBool)FieldRef_RockCrab_isStickBug.GetValue(rockCrab)).Value = extra.RockCrab_IsStickBug;

            } else if (monster is Serpent serpent) {
                serpent.segmentCount.Value = extra.Serpent_SegmentCount;

            } else if (monster is Skeleton skeleton) {
                skeleton.isMage.Value = extra.Skeleton_IsMage;

            } else if (monster is Spiker spiker) {
                spiker.targetDirection = extra.Spiker_TargetDirection;
                spiker.moving.Value = extra.Spiker_Moving;
                spiker.nextMoveCheck = extra.Spiker_NextMoveCheck;

            }


            monster.MaxHealth = extra.MaxHealth;
            monster.Health = extra.Health;
            monster.DamageToFarmer = extra.DamageToFarmer;
            monster.Slipperiness = extra.Sliperiness;
            monster.resilience.Value = extra.Resilience;
            monster.ExperienceGained = extra.ExperienceGained;
            monster.jitteriness.Value = extra.Jitteriness;
            monster.missChance.Value = extra.MissCHance;
            monster.isGlider.Value = extra.IsGlider;
            monster.mineMonster.Value = extra.MineMonster;
            monster.hasSpecialItem.Value = extra.HasSpecialItem;
            monster.objectsToDrop.Clear();
            monster.objectsToDrop.AddRange(extra.ObjectsToDrop);
            monster.stunTime.Value = extra.StunTime;
            monster.focusedOnFarmers = extra.FocusedOnFarmer;
            monster.wildernessFarmMonster = extra.WildernessFarmMonster;
            monster.isHardModeMonster.Value = extra.IsHardModeMonster;
        }

        private static void ApplyBugData(Bug bug, MonsterExtra monsterData)
        {
            var collide = Delegate.CreateDelegate(TypeRef_Monster_collisionBehavior, bug, MethodRef_Bug_collide);
            FieldRef_Monster_onCollision.SetValue(bug, collide);
            bug.isArmoredBug.Value = monsterData.Bug_IsArmored;
        }

        public static void ApplyNPCData(NPC npc, NPCExtra npcData, bool applyingOutsideOfCollection = false)
        {
            var location = Game1.getLocationFromName(npcData.Location);
            if (location is not null) {
                if (npc.currentLocation?.NameOrUniqueName != location.NameOrUniqueName) {
                    if (!applyingOutsideOfCollection) {
                        _npcsWithChangedLocations.Add(npc, npcData);
                        return;
                    }

                    npc.currentLocation?.characters.Remove(npc);
                    npc.currentLocation = location;
                    if (!location.characters.Contains(npc))
                        location.characters.Add(npc);
                }
                npc.lastPosition = npcData.LastPosition;
                npc.Position = npcData.Position;
            }

            ApplyNPCSchedule(npc, npcData);
            ApplyNPCSquareWalking(npc, npcData);
            ApplyNPCMoving(npc, npcData);

            if (!string.IsNullOrEmpty(npcData.StartedEndOfRouteBehavior))
                npc.StartActivityRouteEndBehavior(npcData.StartedEndOfRouteBehavior, "");

            npc.faceDirection(npcData.FacingDirection);
            npc.updatedDialogueYet = npcData.UpdatedDialogueYet;
            npc.shouldWearIslandAttire.Value = npcData.ShouldWearIslandAttire;
            npc.HideShadow = npcData.HideShadow;

            if (npcData.LoadedSpriteTexture is not null) {
                if (npc.Sprite?.Texture is not null
                        && !string.IsNullOrWhiteSpace(npcData.LoadedSpriteTexture)
                        && Game1.content.DoesAssetExist<Texture2D>(npcData.LoadedSpriteTexture)
                        && npc.Sprite.loadedTexture != npcData.LoadedSpriteTexture)
                    npc.Sprite.LoadTexture(npcData.LoadedSpriteTexture);

                if (npc.Sprite?.Texture is null && !string.IsNullOrWhiteSpace(npcData.LoadedSpriteTexture) && Game1.content.DoesAssetExist<Texture2D>(npcData.LoadedSpriteTexture))
                    npc.Sprite = new AnimatedSprite(npcData.LoadedSpriteTexture);

                if (npc.Sprite?.Texture is null) {
                    Monitor.Log($"Unable to determine Sprite, using default to avoid crash - {{{npc.Name}}}:{npc.Position} {location.NameOrUniqueName}", LogLevel.Warn);
                    npc.Sprite = new AnimatedSprite("Characters\\Monsters\\Big Slime");
                    return;
                }

                npc.Sprite.SpriteWidth = npcData.SpriteWidth;
                npc.Sprite.SpriteHeight = npcData.SpriteHeight;
                npc.Sprite.SourceRect = npcData.SpriteSourceRectangle;
                npc.Sprite.ignoreStopAnimation = npcData.SpriteIgnoreStopAnimation;
                if (npc.Sprite.Texture is null)
                    return;
            }
        }

        private static void ApplyNPCSquareWalking(NPC npc, NPCExtra npcData)
        {
            npc.IsWalkingInSquare = npcData.IsWalkingInSquare;
            FieldRef_NPC_lengthOfWalkingSquareX.SetValue(npc, npcData.LengthOfWalkingSquareX);
            FieldRef_NPC_lengthOfWalkingSquareY.SetValue(npc, npcData.LengthOfWalkingSquareY);
            FieldRef_NPC_squarePauseAccumulation.SetValue(npc, npcData.SquarePauseAccumulation);
            FieldRef_NPC_squarePauseTotal.SetValue(npc, npcData.SquarePauseTotal);
            FieldRef_NPC_squarePauseOffset.SetValue(npc, npcData.SquarePauseOffset);
            FieldRef_NPC_lastCrossroad.SetValue(npc, npcData.LastCrossroad);
            FieldRef_NPC_nextSquarePosition.SetValue(npc, npcData.NextSquarePosition);
        }

        private static void ApplyNPCSchedule(NPC npc, NPCExtra npcData)
        {
            if (npcData.DirectionsToNewLocation is not null)
                npc.checkSchedule(npcData.DirectionsToNewLocation.time);

            npc.DirectionsToNewLocation = npcData.DirectionsToNewLocation;
            npc.queuedSchedulePaths = npcData.QueuedSchedulePaths;
            npc.currentScheduleDelay = npcData.CurrentScheduleDelay;
            npc.lastAttemptedSchedule = npcData.LastAttemptedSchedule;
            npc.previousEndPoint = npcData.PreviousEndPoint;
            npc.isCharging = npcData.IsCharging;
            npc.farmerPassesThrough = npcData.FarmerPassesThrough;
            npc.swimming.Value = npcData.Swimming;

            ApplyPathFinder(npc.controller, npcData.PathFindController);
            ApplyPathFinder(npc.temporaryController, npcData.TemporaryController);
        }

        private static void ApplyNPCMoving(NPC npc, NPCExtra npcData)
        {
            FieldRef_NPC_moveUp.SetValue(npc, npcData.MoveUp);
            FieldRef_NPC_moveRight.SetValue(npc, npcData.MoveRight);
            FieldRef_NPC_moveDown.SetValue(npc, npcData.MoveDown);
            FieldRef_NPC_moveLeft.SetValue(npc, npcData.MoveLeft);
            FieldRef_NPC_freezeMotion.SetValue(npc, npcData.FreezeMotion);
            npc.Speed = npcData.Speed;
            FieldRef_NPC_ignoreMovementAnimations.SetValue(npc, npcData.IgnoreMovementAnimations);
        }

        private static void ApplyPathFinder(PathFindController? controller, PathFindControllerExtra? extra)
        {
            if (controller is null || extra is null)
                return;

            extra.PathToEndPoint.Reverse(); //Stack constructor reverses order too :)

            controller.pathToEndPoint = new(extra.PathToEndPoint);
            controller.timerSinceLastCheckPoint = extra.TimerSinceLastCheckPoint;
            controller.pausedTimer = extra.PausedTimer;
            controller.nonDestructivePathing = extra.NonDestructivePathing;
            controller.finalFacingDirection = extra.FinalFacingDirection;
        }

        private static void ApplyFarmerTeam(Farmer farmer, FarmerTeamExtra extra)
        {
            farmer.team.calicoEggSkullCavernRating.Value = extra.CalicoEggSkullCavernRating;
            farmer.team.highestCalicoEggRatingToday.Value = extra.HighestCalicoEggRatingToday;

            _FarmerTeam.DisableOnCalicoStatueEffectAdded = true;
            foreach (var calicoStatueEffect in extra.CalicoStatueEffects)
                farmer.team.calicoStatueEffects.TryAdd(calicoStatueEffect.Key, calicoStatueEffect.Value);
            _FarmerTeam.DisableOnCalicoStatueEffectAdded = false;
        }


        public static void ApplyFarmerMount(Farmer farmer, Guid? mount)
        {
            if (mount is null || !mount.HasValue)
                return;

            var horse = Utility.findHorse((Guid)mount);
            if (horse is null) {
                ModEntry.Monitor.Log($"Excpected a horse for farmer {farmer.UniqueMultiplayerID}, but a horse with the guid {mount.Value} doesn't exist", LogLevel.Warn);
                return;
            }

            horse.currentLocation.characters.Remove(horse);
            farmer.mount = horse;
            horse.rider = farmer;
            farmer.showRiding();
        }

        private static void ApplyFarmerBuffs(Farmer farmer, IDictionary<string, ParsableBuff> parsableBuffs)
        {
            foreach (var parsedBuff in parsableBuffs) {
                var buff = parsedBuff.Value;

                Texture2D? iconTexture = null;
                int iconSheetIndex = buff.IconSheetIndex;
                if (buff.IconTexture is not null)
                    iconTexture = parsedBuff.Value.IconTexture == "TileSheets\\BuffsIcons" ? Game1.buffsIcons : Game1.content.Load<Texture2D>(parsedBuff.Value.IconTexture);

                else if (buff.IconTextureData is not null) {
                    iconTexture = Utilities.createTexture(buff.IconTextureData, new Rectangle(0, 0, 16, 16));
                    iconSheetIndex = 0;
                }

                Buff actualBuff = new(
                    buff.Id,
                    buff.Source,
                    buff.DisplaySource,
                    buff.Duration,
                    iconTexture,
                    iconSheetIndex,
                    new BuffEffects(),
                    false,
                    buff.DisplayName,
                    buff.Description
                );

                actualBuff.actionsOnApply = Array.Empty<string>();
                actualBuff.effects.Clear();

                if (buff.Effect is not null)
                {
                    actualBuff.effects.Add((BuffEffects)buff.Effect);
                }

                farmer.buffs.Apply(actualBuff);
            }
        }
    }
}
