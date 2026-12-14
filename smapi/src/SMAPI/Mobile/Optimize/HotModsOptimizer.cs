#if SMAPI_FOR_ANDROID
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Events;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Characters;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Wave 1 Hot Mod Optimizers (M4, M6, M7, M8):
/// - M4 (<c>NPCMapLocations</c>): skips <c>UpdateMarkers</c> scanning all 440 locations in single-player when minimap &amp; world map are both closed.
/// - M6 (<c>UIInfoSuite2Alt</c>): skips <c>ShowItemEffectRanges.OnRenderingHud</c> (eliminates 3 boxed HashSet enumerators/f when empty)
///   and <c>ShowWhenAnimalNeedsPet</c> on locations with zero animals and zero pets.
/// - M7 (<c>SwordAndSorcerySMAPI</c>): skips 59/60 idle ticks of <c>ModSnS.GameLoop_UpdateTicking</c> (eliminates 60 Hz Pintail <c>GetApi&lt;ISpaceCoreApi&gt;</c>,
///   <c>eventsSeen.Any</c>, <c>onScreenMenus.Any</c>, and 5x <c>GetCustomSkillLevel</c>) while preserving 60 Hz combat/cooldown/finale/keybinds &amp; 1 Hz checks.
/// - M8 (<c>PartOfTheCommunity</c>): throttles <c>ModEntry.OnUpdateTicked</c> from 60 Hz to 4 Hz (<c>e.IsMultipleOf(15u)</c>), cutting <c>farmer.getChildren().Count</c>
///   (<c>new List&lt;Child&gt;()</c>) and per-NPC string allocations by 93.3%.
/// </summary>
internal static class HotModsOptimizer
{
    // --- M4: NPCMapLocations ---
    private static FieldInfo? NpcmlIsModMapOpenField;
    private static FieldInfo? NpcmlShowMinimapField;
    private static FieldInfo? NpcmlMinimapField;
    private static bool NpcmlInDayStarted;

    // --- M6: UIInfoSuite2Alt ---
    private static FieldInfo? UiisAreaCurrentField;
    private static FieldInfo? UiisAreaOtherField;
    private static FieldInfo? UiisAreaIntersectionField;

    // --- M7: SwordAndSorcerySMAPI ---
    private static PropertyInfo? SnsStateProp;
    private static PropertyInfo? SnsConfigProp;
    private static PropertyInfo? SnsDoFinaleProp;
    private static PropertyInfo? SnsFinaleBossProp;
    private static PropertyInfo? SnsMyThrownProp;
    private static PropertyInfo? SnsThrowCooldownProp;
    private static PropertyInfo? SnsBlockCooldownProp;
    private static PropertyInfo? SnsLltkAnimProp;
    private static MethodInfo? SnsLltkUpdateMethod;
    private static MethodInfo? SnsGetFarmerExtDataMethod;
    private static PropertyInfo? SnsInShadowsProp;
    private static FieldInfo? SnsInShadowsField;
    private static PropertyInfo? SnsToggleAdvBarProp;
    private static PropertyInfo? SnsConfigAdvBarProp;
    private static PropertyInfo? SnsLltkKeybindProp;

    // --- W3: EastScarp ---
    private static PropertyInfo? EastScarpAssetDataProp;

    public static void Init(AndroidModFixManager modFix)
    {
        // In-game-only mod optimizers are deferred until after Title Screen is visible (or before save load)
        // so they don't add ~420ms of Harmony patching to Loading mods.
        modFix.RegisterOnModLoadedDeferred("NPCMapLocations.dll", OnNpcMapLocationsLoaded);
        modFix.RegisterOnModLoadedDeferred("UIInfoSuite2Alt.dll", OnUiInfoSuite2Loaded);
        modFix.RegisterOnModLoadedDeferred("SwordAndSorcerySMAPI.dll", OnSwordAndSorceryLoaded);
        modFix.RegisterOnModLoadedDeferred("PartOfTheCommunity.dll", OnPartOfTheCommunityLoaded);
        // EastScarp hooks ModEntry.Entry to register a SaveLoaded listener; keep eager (single small postfix).
        modFix.RegisterOnModLoaded("EastScarp.dll", OnEastScarpLoaded);
    }

    // =========================================================================
    // M4: NPCMapLocations
    // =========================================================================
    private static void OnNpcMapLocationsLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? modEntry = asm.GetType("NPCMapLocations.ModEntry");
            if (modEntry == null)
                return;

            NpcmlIsModMapOpenField = modEntry.GetField("IsModMapOpen", BindingFlags.NonPublic | BindingFlags.Instance);
            NpcmlShowMinimapField = modEntry.GetField("ShowMinimap", BindingFlags.NonPublic | BindingFlags.Instance);
            NpcmlMinimapField = modEntry.GetField("Minimap", BindingFlags.NonPublic | BindingFlags.Instance);

            MethodInfo? updateMarkers = modEntry.GetMethod("UpdateMarkers", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            MethodInfo? onDayStarted = modEntry.GetMethod("OnDayStarted", BindingFlags.NonPublic | BindingFlags.Instance);

            if (updateMarkers == null || NpcmlIsModMapOpenField == null || NpcmlShowMinimapField == null || NpcmlMinimapField == null)
                return;

            AndroidPatcher.harmony!.Patch(
                original: updateMarkers,
                prefix: new HarmonyMethod(typeof(HotModsOptimizer), nameof(Prefix_Npcml_UpdateMarkers))
            );
            if (onDayStarted != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: onDayStarted,
                    prefix: new HarmonyMethod(typeof(HotModsOptimizer), nameof(Prefix_Npcml_OnDayStarted)),
                    finalizer: new HarmonyMethod(typeof(HotModsOptimizer), nameof(Finalizer_Npcml_OnDayStarted))
                );
            }
            monitor.Log("HotModsOptimizer: patched NPCMapLocations.UpdateMarkers (skip 440-location scan when map & minimap closed).");
        }
        catch (Exception ex)
        {
            monitor.Log($"HotModsOptimizer (NPCMapLocations) failed: {ex.Message}", LogLevel.Warn);
        }
    }

    private static void Prefix_Npcml_OnDayStarted() => NpcmlInDayStarted = true;
    private static void Finalizer_Npcml_OnDayStarted() => NpcmlInDayStarted = false;

    private static bool Prefix_Npcml_UpdateMarkers(object __instance)
    {
        if (NpcmlInDayStarted || Context.IsMultiplayer)
            return true;

        bool mapOpen = NpcmlIsModMapOpenField?.GetValue(__instance) is PerScreen<bool> psMap && psMap.Value;
        if (mapOpen)
            return true;

        bool showMini = NpcmlShowMinimapField?.GetValue(__instance) is PerScreen<bool> psShow && psShow.Value;
        if (showMini)
        {
            object? miniPerScreen = NpcmlMinimapField?.GetValue(__instance);
            object? miniVal = miniPerScreen?.GetType().GetProperty("Value")?.GetValue(miniPerScreen);
            if (miniVal != null)
                return true;
        }

        // Neither world map nor minimap is visible in single-player -> skip scanning all 440 locations!
        return false;
    }

    // =========================================================================
    // M6: UIInfoSuite2Alt
    // =========================================================================
    private static void OnUiInfoSuite2Loaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            int patched = 0;

            Type? effectRangesType = asm.GetType("UIInfoSuite2Alt.UIElements.ShowItemEffectRanges");
            if (effectRangesType != null)
            {
                UiisAreaCurrentField = effectRangesType.GetField("_effectiveAreaCurrent", BindingFlags.NonPublic | BindingFlags.Instance);
                UiisAreaOtherField = effectRangesType.GetField("_effectiveAreaOther", BindingFlags.NonPublic | BindingFlags.Instance);
                UiisAreaIntersectionField = effectRangesType.GetField("_effectiveAreaIntersection", BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo? onRenderingHud = effectRangesType.GetMethod("OnRenderingHud", BindingFlags.NonPublic | BindingFlags.Instance);

                if (onRenderingHud != null && UiisAreaCurrentField != null && UiisAreaOtherField != null && UiisAreaIntersectionField != null)
                {
                    AndroidPatcher.harmony!.Patch(
                        original: onRenderingHud,
                        prefix: new HarmonyMethod(typeof(HotModsOptimizer), nameof(Prefix_Uiis_ShowItemEffectRanges_OnRenderingHud))
                    );
                    patched++;
                }
            }

            Type? animalPetType = asm.GetType("UIInfoSuite2Alt.UIElements.ShowWhenAnimalNeedsPet");
            if (animalPetType != null)
            {
                var guard = new HarmonyMethod(typeof(HotModsOptimizer), nameof(Prefix_Uiis_HasAnimalsOrPetsInLocation));
                foreach (string methodName in new[] { "OnRenderedWorld_DrawNeedsPetTooltip", "OnRenderingHud_DrawAnimalHasProduct" })
                {
                    MethodInfo? m = animalPetType.GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance);
                    if (m != null)
                    {
                        AndroidPatcher.harmony!.Patch(original: m, prefix: guard);
                        patched++;
                    }
                }
            }

            if (patched > 0)
                monitor.Log($"HotModsOptimizer: patched UIInfoSuite2Alt ({patched} empty-state render guards).");
        }
        catch (Exception ex)
        {
            monitor.Log($"HotModsOptimizer (UIInfoSuite2Alt) failed: {ex.Message}", LogLevel.Warn);
        }
    }

    private static bool Prefix_Uiis_ShowItemEffectRanges_OnRenderingHud(object __instance)
    {
        if (UiisAreaCurrentField?.GetValue(__instance) is PerScreen<List<Point>> cur && cur.Value.Count > 0)
            return true;
        if (UiisAreaOtherField?.GetValue(__instance) is PerScreen<HashSet<Point>> other && other.Value.Count > 0)
            return true;
        if (UiisAreaIntersectionField?.GetValue(__instance) is PerScreen<HashSet<Point>> inter && inter.Value.Count > 0)
            return true;

        return false; // all 3 effective-area collections empty -> skip 3 boxed HashSet<Point>.Enumerator draws!
    }

    private static bool Prefix_Uiis_HasAnimalsOrPetsInLocation()
    {
        GameLocation? loc = Game1.currentLocation;
        if (loc == null)
            return false;

        if (loc.animals.Length > 0)
            return true;

        var chars = loc.characters;
        for (int i = 0; i < chars.Count; i++)
        {
            if (chars[i] is Pet)
                return true;
        }

        return false;
    }

    // =========================================================================
    // M7: SwordAndSorcerySMAPI
    // =========================================================================
    private static void OnSwordAndSorceryLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? modSns = asm.GetType("SwordAndSorcerySMAPI.ModSnS");
            if (modSns == null)
                return;

            MethodInfo? updateTicking = modSns.GetMethod("GameLoop_UpdateTicking", BindingFlags.NonPublic | BindingFlags.Instance);
            SnsStateProp = modSns.GetProperty("State", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
            SnsConfigProp = modSns.GetProperty("Config", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);

            if (updateTicking == null || SnsStateProp == null || SnsConfigProp == null)
                return;

            Type stateType = SnsStateProp.PropertyType;
            SnsDoFinaleProp = stateType.GetProperty("DoFinale", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            SnsFinaleBossProp = stateType.GetProperty("FinaleBoss", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            SnsMyThrownProp = stateType.GetProperty("MyThrown", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            SnsThrowCooldownProp = stateType.GetProperty("ThrowCooldown", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            SnsBlockCooldownProp = stateType.GetProperty("BlockCooldown", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            SnsLltkAnimProp = stateType.GetProperty("LltkAnim", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            SnsLltkUpdateMethod = SnsLltkAnimProp?.PropertyType.GetMethod("Update", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(GameTime) }, null);

            Type configType = SnsConfigProp.PropertyType;
            SnsToggleAdvBarProp = configType.GetProperty("ToggleAdventureBar", BindingFlags.Public | BindingFlags.Instance);
            SnsConfigAdvBarProp = configType.GetProperty("ConfigureAdventureBar", BindingFlags.Public | BindingFlags.Instance);
            SnsLltkKeybindProp = configType.GetProperty("LltkToggleKeybind", BindingFlags.Public | BindingFlags.Instance);

            // Locate GetFarmerExtData extension method for inShadows check
            foreach (Type t in asm.GetTypes())
            {
                MethodInfo? m = t.GetMethod("GetFarmerExtData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Farmer) }, null);
                if (m != null)
                {
                    SnsGetFarmerExtDataMethod = m;
                    SnsInShadowsField = m.ReturnType.GetField("inShadows", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    SnsInShadowsProp = m.ReturnType.GetProperty("inShadows", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    break;
                }
            }

            if (SnsDoFinaleProp == null || SnsFinaleBossProp == null || SnsMyThrownProp == null
                || SnsThrowCooldownProp == null || SnsBlockCooldownProp == null)
                return;

            AndroidPatcher.harmony!.Patch(
                original: updateTicking,
                prefix: new HarmonyMethod(typeof(HotModsOptimizer), nameof(Prefix_Sns_UpdateTicking))
            );
            monitor.Log("HotModsOptimizer: patched SwordAndSorcerySMAPI ModSnS.GameLoop_UpdateTicking (eliminates 60 Hz GetApi/eventsSeen/skill scans when idle).");
        }
        catch (Exception ex)
        {
            monitor.Log($"HotModsOptimizer (SwordAndSorcerySMAPI) failed: {ex.Message}", LogLevel.Warn);
        }
    }

    private static bool Prefix_Sns_UpdateTicking(object __instance, UpdateTickingEventArgs e)
    {
        if (!Context.IsWorldReady || Game1.player == null)
            return false;

        // Always run full method once per second (handles eventsSeen, AdventureBar spawn, 5x custom skill XP checks)
        if (e.IsOneSecond)
            return true;

        // Always run full method in boss location
        if (Game1.currentLocation?.Name == "EastScarp_DuskspireBehemoth")
            return true;

        object? state = SnsStateProp!.GetValue(SnsStateProp.GetMethod!.IsStatic ? null : __instance);
        if (state == null)
            return true;

        if ((bool)SnsDoFinaleProp!.GetValue(state)!)
            return true;
        if (SnsFinaleBossProp!.GetValue(state) != null)
            return true;
        if (SnsMyThrownProp!.GetValue(state) is ICollection thrown && thrown.Count > 0)
            return true;
        if ((float)SnsThrowCooldownProp!.GetValue(state)! > 0f)
            return true;
        if ((float)SnsBlockCooldownProp!.GetValue(state)! > 0f)
            return true;

        // Check inShadows NetBool
        if (SnsGetFarmerExtDataMethod != null && (SnsInShadowsField != null || SnsInShadowsProp != null))
        {
            object? extData = SnsGetFarmerExtDataMethod.Invoke(null, new object[] { Game1.player });
            object? rawInShadows = extData != null ? (SnsInShadowsField != null ? SnsInShadowsField.GetValue(extData) : SnsInShadowsProp!.GetValue(extData)) : null;
            if (rawInShadows is Netcode.NetBool inShadows && inShadows.Value)
                return true;
        }

        // Check keybinds (zero-alloc on Android when no keys pressed)
        object? config = SnsConfigProp!.GetValue(SnsConfigProp.GetMethod!.IsStatic ? null : __instance);
        if (config != null)
        {
            if (SnsToggleAdvBarProp?.GetValue(config) is KeybindList kb1 && kb1.JustPressed())
                return true;
            if (SnsConfigAdvBarProp?.GetValue(config) is KeybindList kb2 && kb2.JustPressed())
                return true;
            if (SnsLltkKeybindProp?.GetValue(config) is KeybindList kb3 && kb3.JustPressed())
                return true;
        }

        // Keep LltkAnim ticking smoothly on idle frames
        if (SnsLltkAnimProp != null && SnsLltkUpdateMethod != null)
        {
            object? anim = SnsLltkAnimProp.GetValue(state);
            if (anim != null)
                SnsLltkUpdateMethod.Invoke(anim, new object[] { Game1.currentGameTime });
        }

        return false;
    }

    // =========================================================================
    // M8: PartOfTheCommunity
    // =========================================================================
    private static void OnPartOfTheCommunityLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? modEntry = asm.GetType("SpaceBaby.PartOfTheCommunity.ModEntry");
            MethodInfo? onUpdateTicked = modEntry?.GetMethod("OnUpdateTicked", BindingFlags.NonPublic | BindingFlags.Instance);
            if (onUpdateTicked == null)
                return;

            AndroidPatcher.harmony!.Patch(
                original: onUpdateTicked,
                prefix: new HarmonyMethod(typeof(HotModsOptimizer), nameof(Prefix_Potc_OnUpdateTicked))
            );
            monitor.Log("HotModsOptimizer: patched PartOfTheCommunity.OnUpdateTicked (4 Hz throttle, -93% allocs).");
        }
        catch (Exception ex)
        {
            monitor.Log($"HotModsOptimizer (PartOfTheCommunity) failed: {ex.Message}", LogLevel.Warn);
        }
    }

    private static bool Prefix_Potc_OnUpdateTicked(UpdateTickedEventArgs e)
    {
        return e.IsMultipleOf(15u);
    }

    // =========================================================================
    // W3: EastScarp (pre-warm Mods/EastScarp/LocationMetadata on SaveLoaded)
    // =========================================================================
    private static void OnEastScarpLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? assetMgr = asm.GetType("EastScarp.AssetManager");
            EastScarpAssetDataProp = assetMgr?.GetProperty("Data", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            if (EastScarpAssetDataProp == null)
                return;

            // Pre-warm on SaveLoaded via Harmony postfix on Game1.loadForNewGame? Simpler: patch ModEntry.Entry or subscribe via SMAPI EventManager?
            // Hook SaveGame.Load / Postfix on Game1.onFadeToBlackComplete? Best: postfix on EastScarp.ModEntry.OnTimeChanged? No, hook SCore.OnLoadStageChanged?
            // Cleanest: register directly via Game1.onGameReady? No, use Harmony postfix on ModEntry.OnLaunched to hook helper.Events.GameLoop.SaveLoaded!
            Type? modEntry = asm.GetType("EastScarp.ModEntry");
            MethodInfo? entry = modEntry?.GetMethod("Entry", BindingFlags.Public | BindingFlags.Instance);
            if (entry != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: entry,
                    postfix: new HarmonyMethod(typeof(HotModsOptimizer), nameof(Postfix_EastScarp_Entry))
                );
                monitor.Log("HotModsOptimizer: hooked EastScarp.ModEntry.Entry to pre-warm LocationMetadata on SaveLoaded.");
            }
        }
        catch (Exception ex)
        {
            monitor.Log($"HotModsOptimizer (EastScarp) failed: {ex.Message}", LogLevel.Warn);
        }
    }

    private static void Postfix_EastScarp_Entry(IModHelper helper)
    {
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            try
            {
                _ = EastScarpAssetDataProp?.GetValue(null);
            }
            catch { }
        };
    }
}
#endif
