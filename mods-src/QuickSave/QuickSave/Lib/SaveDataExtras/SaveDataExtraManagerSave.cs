using Microsoft.Xna.Framework;
using Netcode;
using QuickSave.Lib.SaveDataExtras.Location;
using QuickSave.Lib.SaveDataExtras.Npc;
using StardewValley;
using StardewValley.Characters;
using StardewValley.Extensions;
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

        //FieldRefs were 3x faster than Helper.Reflection in my testing
        private static FieldInfo? FieldRef_Mine_lifespan = typeof(MineShaft).GetField("lifespan", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_elevatorShouldDing = typeof(MineShaft).GetField("elevatorShouldDing", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netMineLevel = typeof(MineShaft).GetField("netMineLevel", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netStonesLeftOnThisLevel = typeof(MineShaft).GetField("netStonesLeftOnThisLevel", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netTileBeneathLadder = typeof(MineShaft).GetField("netTileBeneathLadder", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netTileBeneathElevator = typeof(MineShaft).GetField("netTileBeneathElevator", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netElevatorLightSpot = typeof(MineShaft).GetField("netElevatorLightSpot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netIsSlimeArea = typeof(MineShaft).GetField("netIsSlimeArea", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netIsMonsterArea = typeof(MineShaft).GetField("netIsMonsterArea", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netIsTreasureRoom = typeof(MineShaft).GetField("netIsTreasureRoom", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netIsDinoArea = typeof(MineShaft).GetField("netIsDinoArea", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netIsQuarryArea = typeof(MineShaft).GetField("netIsQuarryArea", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netAmbientFog = typeof(MineShaft).GetField("netAmbientFog", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netLighting = typeof(MineShaft).GetField("netLighting", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_netFogColor = typeof(MineShaft).GetField("netFogColor", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_createLadderAtEvent = typeof(MineShaft).GetField("createLadderAtEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Mine_createLadderDownEvent = typeof(MineShaft).GetField("createLadderDownEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static void SaveMineShaftData(GameStateExtra saveDataExtra, MineShaft mine)
        {
            var extra = new MineShaftExtra();

            //MapImageSource can be a bit arse when trying to deserialize if it isn't null, due to special handling for MineShafts
            extra.MapImageSource = mine.mapImageSource.Value;
            mine.mapImageSource.Value = null;

            //If recentlyActivatedCalicoStatue is not null in the XML it will fire a fieldChangedEvent which runs into an error
            if (mine.recentlyActivatedCalicoStatue.Value != Point.Zero) {
                extra.RecentlyActivatedCalicoStatue = mine.recentlyActivatedCalicoStatue.Value;
                mine.recentlyActivatedCalicoStatue.fieldChangeEvent -= mine.calicoStatueActivated;
                mine.recentlyActivatedCalicoStatue.Value = Point.Zero;
            }

            saveDataExtra.ActiveMines.Add(mine.SerializeXML());
            mine.mapImageSource.Value = extra.MapImageSource;

            extra.Lifespan = (int)FieldRef_Mine_lifespan.GetValue(mine);
            extra.ElevatorShouldDing = ((NetBool)FieldRef_Mine_elevatorShouldDing.GetValue(mine)).Value;
            extra.NetMineLevel = ((NetInt)FieldRef_Mine_netMineLevel.GetValue(mine)).Value;
            extra.NetStonesLeftOnThisLevel = ((NetIntDelta)FieldRef_Mine_netStonesLeftOnThisLevel.GetValue(mine)).Value;
            extra.NetTileBeneathLadder = ((NetVector2)FieldRef_Mine_netTileBeneathLadder.GetValue(mine)).Value;
            extra.NetTileBeneathElevator = ((NetVector2)FieldRef_Mine_netTileBeneathElevator.GetValue(mine)).Value;
            extra.CalicoStatueSpot = mine.calicoStatueSpot.Value;
            extra.NetElevatorLightSpot = ((NetPoint)FieldRef_Mine_netElevatorLightSpot.GetValue(mine)).Value;
            extra.NetIsSlimeArea = ((NetBool)FieldRef_Mine_netIsSlimeArea.GetValue(mine)).Value;
            extra.NetIsMonsterArea = ((NetBool)FieldRef_Mine_netIsMonsterArea.GetValue(mine)).Value;
            extra.NetIsTreasureRoom = ((NetBool)FieldRef_Mine_netIsTreasureRoom.GetValue(mine)).Value;
            extra.NetIsDinoArea = ((NetBool)FieldRef_Mine_netIsDinoArea.GetValue(mine)).Value;
            extra.NetIsQuarryArea = ((NetBool)FieldRef_Mine_netIsQuarryArea.GetValue(mine)).Value;
            extra.NetAmbientFog = ((NetBool)FieldRef_Mine_netAmbientFog.GetValue(mine)).Value;
            extra.NetLighting = ((NetColor)FieldRef_Mine_netLighting.GetValue(mine)).Value;
            extra.NetFogColor = ((NetColor)FieldRef_Mine_netFogColor.GetValue(mine)).Value;
            extra.CreateLadderAtEvent = ((NetVector2Dictionary<bool, NetBool>)FieldRef_Mine_createLadderAtEvent.GetValue(mine)).Pairs.ToDictionary(v => v.Key, b => b.Value);
            extra.CreateLadderDownEvent = ((NetPointDictionary<bool, NetBool>)FieldRef_Mine_createLadderDownEvent.GetValue(mine)).Pairs.ToDictionary(v => v.Key.ToVector2(), b => b.Value);
            extra.RainbowLights = mine.rainbowLights.Value;
            extra.IsLightingDark = mine.isLightingDark.Value;

            SaveGameLocationData(mine, extra);

            saveDataExtra.Mines.Add(mine.NameOrUniqueName, extra);
        }

        private static FieldInfo? FieldRef_BreakableContainer_health = typeof(BreakableContainer).GetField("health", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_BreakableContainer_debris = typeof(BreakableContainer).GetField("debris", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_BreakableContainer_hitSound = typeof(BreakableContainer).GetField("hitSound", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_BreakableContainer_breakSound = typeof(BreakableContainer).GetField("breakSound", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_BreakableContainer_breakDebrisSource = typeof(BreakableContainer).GetField("breakDebrisSource", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_BreakableContainer_breakDebrisSource2 = typeof(BreakableContainer).GetField("breakDebrisSource2", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static void SaveAdditonalObjectData(GameLocation location, Dictionary<Vector2, ObjectExtra> objectData)
        {
            foreach (var obj in location.Objects.Pairs) {
                var extra = new ObjectExtra();

                if (obj.Value is BreakableContainer container) {
                    extra.Container_Debris = ((NetInt)FieldRef_BreakableContainer_debris.GetValue(container)).Value;
                    extra.Container_Health = container.getHealth();
                    extra.Container_HitSound = ((NetString)FieldRef_BreakableContainer_hitSound.GetValue(container)).Value;
                    extra.Container_BreakSound = ((NetString)FieldRef_BreakableContainer_breakSound.GetValue(container)).Value;
                    extra.Container_BreakDebrisSource = ((NetRectangle)FieldRef_BreakableContainer_breakDebrisSource.GetValue(container)).Value;
                    extra.Container_BreakDebrisSource2 = ((NetRectangle)FieldRef_BreakableContainer_breakDebrisSource2.GetValue(container)).Value;
                }

                objectData.Add(obj.Key, extra);
            }
        }

        private static void SaveVolcanoDungeonData(GameStateExtra saveDataExtra, VolcanoDungeon dungeon)
        {
            //saveDataExtra.ActiveVolcanoDungeons = VolcanoDungeon.activeLevels.ToList<GameLocation>().SerializeXML();
            var extra = new VolcanoDungeonExtra();

            extra.CooledLavaTiles = dungeon.cooledLavaTiles.Pairs.ToDictionary(v => v.Key, b => b.Value);
            extra.GenerationSeed = dungeon.generationSeed.Value;
            extra.LayoutIndex = dungeon.layoutIndex.Value;

            SaveGameLocationData(dungeon, extra);

            try {
                extra.Characters = dungeon.characters.ToList().SerializeXML();
            } catch (Exception ex) {
                ModEntry.Monitor.LogOnce($"Unable to serialize characters for {dungeon.NameOrUniqueName}: {ex.Message}", StardewModdingAPI.LogLevel.Warn);
            }

            try {
                foreach (var obj in dungeon.Objects.Pairs)
                    extra.Objects.Add(obj.Key, ((ParsableObject)obj.Value).SerializeXML());
            } catch (Exception ex) {
                ModEntry.Monitor.LogOnce($"Unable to serialize objects for {dungeon.NameOrUniqueName}: {ex.Message}", StardewModdingAPI.LogLevel.Warn);
            }

            saveDataExtra.VolcanoDungeons.Add(dungeon.NameOrUniqueName, extra);
        }

        private static void SaveGameLocationData(GameStateExtra saveDataExta)
        {
            Utility.ForEachLocation(location => {
                if (location is MineShaft mine)
                    SaveMineShaftData(saveDataExta, mine);

                else if (location is VolcanoDungeon dungeon)
                    SaveVolcanoDungeonData(saveDataExta, dungeon);

                else {
                    var extra = GameLocationExtra.Create(location);
                    SaveGameLocationData(location, extra);
                    saveDataExta.GameLocations.Add(location.NameOrUniqueName, extra);
                }

                return true;
            }, true, true);
        }

        private static FieldInfo? FieldRef_GameLocation_fishSplashPointTime = typeof(GameLocation).GetField("fishSplashPointTime", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static void SaveGameLocationData(GameLocation location, GameLocationExtra extra)
        {
            extra.MapPath = location.mapPath.Value;

            foreach (var itemDebris in location.debris.Where(d => (d.item is not null || d.itemId.Value is not null) && d.Chunks.Any())) {
                var item = itemDebris.item is not null ? itemDebris.item : ItemRegistry.Create(itemDebris.itemId.Value);
                foreach (var chunk in itemDebris.Chunks)
                    extra.FloatingItems.Add(new(chunk.position.Value, ((ParsableItem)item).SerializeXML()));
            }

            SaveAdditonalObjectData(location, extra.ObjectExtras);
            SaveInteriorDoors(location, extra.InteriorDoors);

            //Note to future self: If special cases increase it might make more sense to just refactor all save/apply functions to their specific classes
            //Instead of having an all purpose manager class. Was very efficient at first but doesn't scale well.
            if (location is Submarine submarine && extra is SubmarineExtra submarineExtra)
                SaveSubmarineLocationData(submarine, submarineExtra);   

            extra.FishSplashPoint = location.fishSplashPoint.Value.ToVector2();
            extra.FishSplashPointTime = (int)FieldRef_GameLocation_fishSplashPointTime.GetValue(location);
        }


        private static FieldInfo? FieldRef_Submarine_curtainMovement = typeof(Submarine).GetField("curtainMovement", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Submarine_curtainOpenPercent = typeof(Submarine).GetField("curtainOpenPercent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Submarine_submergeTimer = typeof(Submarine).GetField("submergeTimer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Submarine_ambientLightTargetColor = typeof(Submarine).GetField("ambientLightTargetColor", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Submarine_hasLitSubmergeLight = typeof(Submarine).GetField("hasLitSubmergeLight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Submarine_hasLitAscendLight = typeof(Submarine).GetField("hasLitAscendLight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Submarine_doneUntilReset = typeof(Submarine).GetField("doneUntilReset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Submarine_localAscending = typeof(Submarine).GetField("localAscending", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static void SaveSubmarineLocationData(Submarine submarine, SubmarineExtra extra)
        {
            extra.Submerged = submarine.submerged.Value;
            extra.Ascending = submarine.ascending.Value;
            extra.CurtainMovement = (float)FieldRef_Submarine_curtainMovement.GetValue(submarine);
            extra.CurtainOpenPercent = (float)FieldRef_Submarine_curtainOpenPercent.GetValue(submarine);
            extra.SubmergeTimer = (float)FieldRef_Submarine_submergeTimer.GetValue(submarine);
            extra.AmbientLightTargetColor = (Color)FieldRef_Submarine_ambientLightTargetColor.GetValue(submarine);
            extra.HasLitSubmergeLight = (bool)FieldRef_Submarine_hasLitSubmergeLight.GetValue(submarine);
            extra.HasLitAscendingLight = (bool)FieldRef_Submarine_hasLitAscendLight.GetValue(submarine);
            extra.DoneUntilReset = (bool)FieldRef_Submarine_doneUntilReset.GetValue(submarine);
            extra.LocalAscending = (bool)FieldRef_Submarine_localAscending.GetValue(submarine);
        }

        private static void SaveInteriorDoors(GameLocation location, Dictionary<Vector2, InteriorDoorExtra> extra)
        {
            if (!location.interiorDoors.Doors.Any())
                return;

            var layer = location.Map.RequireLayer("Buildings");
            foreach (var door in location.interiorDoors.Doors) {

                var doorExtra = new InteriorDoorExtra();

                doorExtra.IsOpen = door.Value;

                if (door.Sprite is not null) {
                    doorExtra.HadSprite = true;
                    doorExtra.SourceRectangle = door.Sprite.sourceRect;
                    doorExtra.Flipped = door.Sprite.flipped;
                    doorExtra.AnimationPaused = door.Sprite.paused;
                }

                var tile = layer.Tiles[new(door.Position.X, door.Position.Y)] ?? door.Tile;
                if (tile is not null) {
                    doorExtra.HadTile = true;
                    foreach (var property in tile.Properties)
                        doorExtra.DoorTileProperties.Add(property.Key, property.Value);

                    doorExtra.DoorTileIndex = tile.TileIndex;
                }

                extra.Add(door.Position.ToVector2(), doorExtra);
            }
        }

        private static void SaveShippingBinData(GameStateExtra saveDataExtra)
        {
            if (Game1.player.team.useSeparateWallets.Value)
                foreach (var farmer in Game1.getAllFarmers())
                    saveDataExtra.ShippingBins.Add(farmer.UniqueMultiplayerID, farmer.personalShippingBin.Value.SerializeXML());
            else
                saveDataExtra.ShippingBins.Add(Game1.player.UniqueMultiplayerID, Game1.getFarm().getShippingBin(Game1.player).SerializeXML());
        }

        private static void SaveNetWorldStateData(NetWorldStateExtra extraData)
        {
            var net = Game1.netWorldState.Value;

            extraData.IsSubmarineLocked = net.IsSubmarineLocked;
        }

        private static void SaveFarmerData(GameStateExtra saveDataExtra)
        {
            foreach (var farmer in Game1.getOnlineFarmers()) {
                var farmerData = new FarmerExtra() {
                    Location = farmer.currentLocation.NameOrUniqueName,
                    Position = farmer.Position,
                    FacingDirection = farmer.FacingDirection,
                    CurrentToolIndex = farmer.CurrentToolIndex,

                    AppliedBuffs = new Dictionary<string, ParsableBuff>(),

                    Swimming = farmer.swimming.Value,
                    SwimTimer = farmer.swimTimer,
                    BathingClothes = farmer.bathingClothes.Value,
                    CanOnlyWalk = farmer.canOnlyWalk,
                };

                SaveFarmerTeam(farmer, farmerData.FarmerTeamExtra);
                SaveFarmerBuffs(farmer, farmerData);
                SaveFarmerMount(farmer, farmerData);

                saveDataExtra.Farmers.Add(farmer.UniqueMultiplayerID, farmerData);
            }
        }

        private static void SaveNPCData(GameStateExtra saveDataExtra)
        {
            Utility.ForEachCharacter(npc => {
                if (npc is Monster monster) {
                    if (npc.currentLocation is null)
                        return true;

                    SaveMonsterData(monster, saveDataExtra.Monsters);
                } else {
                    var npcData = new NPCExtra();
                    SaveNPCData(npc, npcData);
                    saveDataExtra.NPCs.TryAdd(npc.Name, npcData);
                }

                return true;
            }, true);
        }

        private static void SaveNPCData(NPC npc, NPCExtra npcData)
        {
            npcData.Location = npc.currentLocation.NameOrUniqueName;
            npcData.LastPosition = npc.lastPosition;
            npcData.Position = npc.Position;
            npcData.FacingDirection = npc.FacingDirection;
            npcData.UpdatedDialogueYet = npc.updatedDialogueYet;
            npcData.ShouldWearIslandAttire = npc.shouldWearIslandAttire.Value;
            npcData.HideShadow = npc.HideShadow;

            SaveNPCSchedule(npc, npcData);
            SaveNPCSquareWalking(npc, npcData);
            SaveNPCMoving(npc, npcData);

            if (npc.Sprite is not null) {
                npcData.LoadedSpriteTexture = npc.Sprite.loadedTexture;
                npcData.SpriteWidth = npc.Sprite.SpriteWidth;
                npcData.SpriteHeight = npc.Sprite.SpriteHeight;
                npcData.SpriteSourceRectangle = npc.Sprite.SourceRect;
                npcData.SpriteIgnoreStopAnimation = npc.Sprite.ignoreStopAnimation;
            }
        }

        private static FieldInfo? FieldRef_Bat_wasHitCounter = typeof(Bat).GetField("wasHitCounter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Bat_turningRight = typeof(Bat).GetField("turningRight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Bat_seenPlayer = typeof(Bat).GetField("seenPlayer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Grub_pupating = typeof(Grub).GetField("pupating", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_Grub_targetRotation = typeof(Grub).GetField("targetRotation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_RockCrab_shellGone = typeof(RockCrab).GetField("shellGone", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_RockCrab_shellHealth = typeof(RockCrab).GetField("shellHealth", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_RockCrab_isStickBug = typeof(RockCrab).GetField("isStickBug", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static void SaveMonsterData(Monster monster, List<KeyValuePair<string, KeyValuePair<string, MonsterExtra>>> monsterData)
        {
            var extra = new MonsterExtra();

            SaveNPCData(monster, extra);
            var guid = Guid.NewGuid().ToString();
            monster.modData[Guid_ModData] = guid;

            extra.MaxHealth = monster.MaxHealth;
            extra.Health = monster.Health;
            extra.DamageToFarmer = monster.DamageToFarmer;
            extra.Sliperiness = monster.Slipperiness;
            extra.Resilience = monster.resilience.Value;
            extra.ExperienceGained = monster.ExperienceGained;
            extra.Jitteriness = monster.jitteriness.Value;
            extra.MissCHance = monster.missChance.Value;
            extra.IsGlider = monster.isGlider.Value;
            extra.MineMonster = monster.mineMonster.Value;
            extra.HasSpecialItem = monster.hasSpecialItem.Value;
            extra.ObjectsToDrop = monster.objectsToDrop.ToList();
            extra.StunTime = monster.stunTime.Value;
            extra.FocusedOnFarmer = monster.focusedOnFarmers;
            extra.WildernessFarmMonster = monster.wildernessFarmMonster;
            extra.IsHardModeMonster = monster.isHardModeMonster.Value;

            if (monster is Bug bug)
                extra.Bug_IsArmored = bug.isArmoredBug.Value;

            else if (monster is Bat bat) {
                extra.Bat_WasHitCounter = ((NetInt)FieldRef_Bat_wasHitCounter.GetValue(bat)).Value;
                extra.Bat_TurningRight = ((NetBool)FieldRef_Bat_turningRight.GetValue(bat)).Value;
                extra.Bat_SeenPlayer = ((NetBool)FieldRef_Bat_seenPlayer.GetValue(bat)).Value;
                extra.Bat_CursedDoll = bat.cursedDoll.Value;
                extra.Bat_HauntedSkull = bat.hauntedSkull.Value;
                extra.Bat_MagmaSprite = bat.magmaSprite.Value;
                extra.Bat_CanLunge = bat.canLunge.Value;

            } else if (monster is BigSlime bigSlime) {
                extra.BigSlime_Color = bigSlime.c.Value;
                extra.BigSlime_HeldItem = ((ParsableItem)bigSlime.heldItem.Value).SerializeXML();

            } else if (monster is Ghost ghost) {
                extra.Ghost_CurrentState = ghost.currentState.Value;
                extra.Ghost_Variant = ghost.variant.Value;

            } else if (monster is GreenSlime slime) {
                extra.Slime_Prismatic = slime.prismatic.Value;

            } else if (monster is Grub grub) {
                extra.Grub_Pupating = ((NetBool)FieldRef_Grub_pupating.GetValue(grub)).Value;
                extra.Grub_TargetRotation = ((NetFloat)FieldRef_Grub_targetRotation.GetValue(grub)).Value;

            } else if (monster is MetalHead metalHead) {
                extra.MetalHead_Color = metalHead.c.Value;

            } else if (monster is Mummy mummy) {
                extra.Mummy_ReviveTimer = mummy.reviveTimer.Value;

            } else if (monster is RockCrab rockCrab) {
                extra.RockCrab_ShellGone = ((NetBool)FieldRef_RockCrab_shellGone.GetValue(rockCrab)).Value;
                extra.RockCrab_ShellHealth = ((NetInt)FieldRef_RockCrab_shellHealth.GetValue(rockCrab)).Value;
                extra.RockCrab_IsStickBug = ((NetBool)FieldRef_RockCrab_isStickBug.GetValue(rockCrab)).Value;

            } else if (monster is Serpent serpent) {
                extra.Serpent_SegmentCount = serpent.segmentCount.Value;

            } else if (monster is Skeleton skeleton) {
                extra.Skeleton_IsMage = skeleton.isMage.Value;

            } else if (monster is Spiker spiker) {
                extra.Spiker_TargetDirection = spiker.targetDirection;
                extra.Spiker_Moving = spiker.moving.Value;
                extra.Spiker_NextMoveCheck = spiker.nextMoveCheck;

            }

            monsterData.Add(new(monster.currentLocation.NameOrUniqueName, new(guid, extra)));
        }

        private static void SaveFarmerTeam(Farmer farmer, FarmerTeamExtra extra)
        {
            extra.CalicoEggSkullCavernRating = farmer.team.calicoEggSkullCavernRating.Value;
            extra.HighestCalicoEggRatingToday = farmer.team.highestCalicoEggRatingToday.Value;
            extra.CalicoStatueEffects = farmer.team.calicoStatueEffects.Pairs.ToDictionary(x => x.Key, y => y.Value);
        }

        private static void SaveFarmerMount(Farmer farmer, FarmerExtra farmerData)
        {
            if (farmer.mount is not null) {
                farmerData.Mount = farmer.mount.HorseId;
                farmer.currentLocation.characters.Add(farmer.mount);
                farmer.mount.rider = null;
                farmer.mount = null;
            }
        }

        private static void SaveFarmerBuffs(Farmer farmer, FarmerExtra farmerData)
        {
            foreach (var appliedBuff in farmer.buffs.AppliedBuffs) {
                var buff = appliedBuff.Value;

                var newBuff = new ParsableBuff() {
                    Id = buff.id,
                    Source = buff.source,
                    DisplaySource = buff.displaySource,
                    Duration = buff.millisecondsDuration,
                    IconSheetIndex = buff.iconSheetIndex,
                    Effect = buff.effects is null ? null : new ParsableBuffEffect(buff.effects),
                    IsDebuff = false,
                    DisplayName = buff.displayName,
                    Description = buff.description
                };


                if (buff.iconTexture is not null)
                    if (buff.id is not null && DataLoader.Buffs(Game1.content).TryGetValue(buff.id, out var data))
                        newBuff.IconTexture = data.IconTexture;

                    else
                        newBuff.IconTextureData = Utilities.getSubTextureData(buff.iconTexture, Game1.getSourceRectForStandardTileSheet(buff.iconTexture, buff.iconSheetIndex, 16, 16));

                farmerData.AppliedBuffs[appliedBuff.Key] = newBuff;
            }
        }

        private static FieldInfo? FieldRef_NPC_startedEndOfRouteBehavior = typeof(NPC).GetField("_startedEndOfRouteBehavior", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static void SaveNPCSchedule(NPC npc, NPCExtra npcData)
        {
            npcData.ScheduleKey = npc.ScheduleKey;
            npcData.Schedule = npc.Schedule;
            npcData.DirectionsToNewLocation = npc.DirectionsToNewLocation;
            npcData.LastAttemptedSchedule = npc.lastAttemptedSchedule;
            npcData.PreviousEndPoint = npc.previousEndPoint;
            npcData.IsCharging = npc.isCharging;
            npcData.FarmerPassesThrough = npc.farmerPassesThrough;
            npcData.Swimming = npc.swimming.Value;

            npcData.TemporaryController = SavePathFinder(npc.temporaryController);
            npcData.PathFindController = SavePathFinder(npc.controller);

            npcData.StartedEndOfRouteBehavior = (string)FieldRef_NPC_startedEndOfRouteBehavior.GetValue(npc); ;

            npcData.QueuedSchedulePaths = npc.queuedSchedulePaths.ToList();
            npcData.CurrentScheduleDelay = npc.currentScheduleDelay;
        }

        private static PathFindControllerExtra? SavePathFinder(PathFindController? controller)
        {
            if (controller is null)
                return null;

            return new() {
                PathToEndPoint = controller.pathToEndPoint,
                NonDestructivePathing = controller.nonDestructivePathing,
                PausedTimer = controller.pausedTimer,
                TimerSinceLastCheckPoint = controller.timerSinceLastCheckPoint,
                FinalFacingDirection = controller.finalFacingDirection,
            };
        }

        private static FieldInfo? FieldRef_NPC_lengthOfWalkingSquareX = typeof(NPC).GetField("lengthOfWalkingSquareX", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_lengthOfWalkingSquareY = typeof(NPC).GetField("lengthOfWalkingSquareY", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_squarePauseAccumulation = typeof(NPC).GetField("squarePauseAccumulation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_squarePauseTotal = typeof(NPC).GetField("squarePauseTotal", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_squarePauseOffset = typeof(NPC).GetField("squarePauseOffset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_lastCrossroad = typeof(NPC).GetField("lastCrossroad", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_nextSquarePosition = typeof(NPC).GetField("nextSquarePosition", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static void SaveNPCSquareWalking(NPC npc, NPCExtra npcData)
        {
            npcData.IsWalkingInSquare = npc.IsWalkingInSquare;
            npcData.LengthOfWalkingSquareX = (int)FieldRef_NPC_lengthOfWalkingSquareX.GetValue(npc);
            npcData.LengthOfWalkingSquareY = (int)FieldRef_NPC_lengthOfWalkingSquareY.GetValue(npc);
            npcData.SquarePauseAccumulation = (int)FieldRef_NPC_squarePauseAccumulation.GetValue(npc);
            npcData.SquarePauseTotal = (int)FieldRef_NPC_squarePauseTotal.GetValue(npc);
            npcData.SquarePauseOffset = (int)FieldRef_NPC_squarePauseOffset.GetValue(npc);
            npcData.LastCrossroad = (Rectangle)FieldRef_NPC_lastCrossroad.GetValue(npc);
            npcData.NextSquarePosition = (Vector2)FieldRef_NPC_nextSquarePosition.GetValue(npc);
        }

        private static FieldInfo? FieldRef_NPC_moveUp = typeof(NPC).GetField("moveUp", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_moveRight = typeof(NPC).GetField("moveRight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_moveDown = typeof(NPC).GetField("moveDown", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_moveLeft = typeof(NPC).GetField("moveLeft", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_freezeMotion = typeof(NPC).GetField("freezeMotion", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static FieldInfo? FieldRef_NPC_ignoreMovementAnimations = typeof(NPC).GetField("ignoreMovementAnimations", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static void SaveNPCMoving(NPC npc, NPCExtra npcData)
        {
            npcData.MoveUp = (bool)FieldRef_NPC_moveUp.GetValue(npc);
            npcData.MoveRight = (bool)FieldRef_NPC_moveRight.GetValue(npc);
            npcData.MoveDown = (bool)FieldRef_NPC_moveDown.GetValue(npc);
            npcData.MoveLeft = (bool)FieldRef_NPC_moveLeft.GetValue(npc);
            npcData.FreezeMotion = (bool)FieldRef_NPC_freezeMotion.GetValue(npc);
            npcData.Speed = npc.Speed;
            npcData.IgnoreMovementAnimations = (bool)FieldRef_NPC_ignoreMovementAnimations.GetValue(npc);
        }
    }
}
