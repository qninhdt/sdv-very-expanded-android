#if SMAPI_FOR_ANDROID
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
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
    // --- M4: NPCMapLocations (compiled zero-alloc delegates) ---
    private static Func<object, PerScreen<bool>?>? NpcmlGetIsModMapOpen;
    private static Func<object, PerScreen<bool>?>? NpcmlGetShowMinimap;
    private static Func<object, object?>? NpcmlGetMinimapPerScreen;
    private static Func<object, object?>? NpcmlGetMinimapValue;
    private static bool NpcmlInDayStarted;

    // --- M6: UIInfoSuite2Alt (compiled zero-alloc delegates) ---
    private static Func<object, PerScreen<List<Point>>?>? UiisGetAreaCurrent;
    private static Func<object, PerScreen<HashSet<Point>>?>? UiisGetAreaOther;
    private static Func<object, PerScreen<HashSet<Point>>?>? UiisGetAreaIntersection;

    // --- M7: SwordAndSorcerySMAPI (compiled zero-alloc delegates, 0 reflection/boxing at 60 Hz!) ---
    private static Func<object?, object?>? SnsGetState;
    private static Func<object?, object?>? SnsGetConfig;
    private static Func<object, bool>? SnsGetDoFinale;
    private static Func<object, object?>? SnsGetFinaleBoss;
    private static Func<object, ICollection?>? SnsGetMyThrown;
    private static Func<object, float>? SnsGetThrowCooldown;
    private static Func<object, float>? SnsGetBlockCooldown;
    private static Func<object, object?>? SnsGetLltkAnim;
    private static Action<object, GameTime>? SnsUpdateLltkAnim;
    private static Func<Farmer, object?>? SnsGetFarmerExtData;
    private static Func<object, Netcode.NetBool?>? SnsGetInShadows;
    private static Func<object, KeybindList?>? SnsGetToggleAdvBar;
    private static Func<object, KeybindList?>? SnsGetConfigAdvBar;
    private static Func<object, KeybindList?>? SnsGetLltkKeybind;

    private static Func<object, T?> BuildFieldGetter<T>(FieldInfo field) where T : class
    {
        var dm = new DynamicMethod($"HM_Fld_{field.DeclaringType?.Name}_{field.Name}", typeof(T), [typeof(object)], field.DeclaringType!, skipVisibility: true);
        var il = dm.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Castclass, field.DeclaringType!);
        il.Emit(OpCodes.Ldfld, field);
        if (field.FieldType != typeof(T))
            il.Emit(OpCodes.Castclass, typeof(T));
        il.Emit(OpCodes.Ret);
        return dm.CreateDelegate<Func<object, T?>>();
    }

    private static Func<object?, object?> BuildPropGetterObj(PropertyInfo prop)
    {
        MethodInfo getter = prop.GetGetMethod(nonPublic: true)!;
        var dm = new DynamicMethod($"HM_PropObj_{prop.DeclaringType?.Name}_{prop.Name}", typeof(object), [typeof(object)], prop.DeclaringType!, skipVisibility: true);
        var il = dm.GetILGenerator();
        if (!getter.IsStatic)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, prop.DeclaringType!);
        }
        il.Emit(getter.IsVirtual ? OpCodes.Callvirt : OpCodes.Call, getter);
        if (prop.PropertyType.IsValueType)
            il.Emit(OpCodes.Box, prop.PropertyType);
        il.Emit(OpCodes.Ret);
        return dm.CreateDelegate<Func<object?, object?>>();
    }

    private static Func<object, T> BuildPropGetterVal<T>(PropertyInfo prop)
    {
        MethodInfo getter = prop.GetGetMethod(nonPublic: true)!;
        var dm = new DynamicMethod($"HM_PropVal_{prop.DeclaringType?.Name}_{prop.Name}", typeof(T), [typeof(object)], prop.DeclaringType!, skipVisibility: true);
        var il = dm.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Castclass, prop.DeclaringType!);
        il.Emit(getter.IsVirtual ? OpCodes.Callvirt : OpCodes.Call, getter);
        il.Emit(OpCodes.Ret);
        return dm.CreateDelegate<Func<object, T>>();
    }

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

            FieldInfo? isModMapOpenField = modEntry.GetField("IsModMapOpen", BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo? showMinimapField = modEntry.GetField("ShowMinimap", BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo? minimapField = modEntry.GetField("Minimap", BindingFlags.NonPublic | BindingFlags.Instance);

            MethodInfo? updateMarkers = modEntry.GetMethod("UpdateMarkers", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            MethodInfo? onDayStarted = modEntry.GetMethod("OnDayStarted", BindingFlags.NonPublic | BindingFlags.Instance);

            if (updateMarkers == null || isModMapOpenField == null || showMinimapField == null || minimapField == null)
                return;

            NpcmlGetIsModMapOpen = BuildFieldGetter<PerScreen<bool>>(isModMapOpenField);
            NpcmlGetShowMinimap = BuildFieldGetter<PerScreen<bool>>(showMinimapField);
            NpcmlGetMinimapPerScreen = BuildFieldGetter<object>(minimapField);
            PropertyInfo? miniValProp = minimapField.FieldType.GetProperty("Value");
            if (miniValProp != null)
                NpcmlGetMinimapValue = BuildPropGetterObj(miniValProp);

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

        if (NpcmlGetIsModMapOpen!(__instance) is { Value: true })
            return true;

        if (NpcmlGetShowMinimap!(__instance) is { Value: true })
        {
            object? miniPerScreen = NpcmlGetMinimapPerScreen!(__instance);
            if (miniPerScreen != null && NpcmlGetMinimapValue?.Invoke(miniPerScreen) != null)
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
                FieldInfo? fCur = effectRangesType.GetField("_effectiveAreaCurrent", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo? fOther = effectRangesType.GetField("_effectiveAreaOther", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo? fInter = effectRangesType.GetField("_effectiveAreaIntersection", BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo? onRenderingHud = effectRangesType.GetMethod("OnRenderingHud", BindingFlags.NonPublic | BindingFlags.Instance);

                if (onRenderingHud != null && fCur != null && fOther != null && fInter != null)
                {
                    UiisGetAreaCurrent = BuildFieldGetter<PerScreen<List<Point>>>(fCur);
                    UiisGetAreaOther = BuildFieldGetter<PerScreen<HashSet<Point>>>(fOther);
                    UiisGetAreaIntersection = BuildFieldGetter<PerScreen<HashSet<Point>>>(fInter);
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
        if (UiisGetAreaCurrent!(__instance)?.Value.Count > 0)
            return true;
        if (UiisGetAreaOther!(__instance)?.Value.Count > 0)
            return true;
        if (UiisGetAreaIntersection!(__instance)?.Value.Count > 0)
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
            PropertyInfo? stateProp = modSns.GetProperty("State", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
            PropertyInfo? configProp = modSns.GetProperty("Config", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);

            if (updateTicking == null || stateProp == null || configProp == null)
                return;

            Type stateType = stateProp.PropertyType;
            PropertyInfo? doFinaleProp = stateType.GetProperty("DoFinale", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo? finaleBossProp = stateType.GetProperty("FinaleBoss", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo? myThrownProp = stateType.GetProperty("MyThrown", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo? throwCooldownProp = stateType.GetProperty("ThrowCooldown", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo? blockCooldownProp = stateType.GetProperty("BlockCooldown", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo? lltkAnimProp = stateType.GetProperty("LltkAnim", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo? lltkUpdateMethod = lltkAnimProp?.PropertyType.GetMethod("Update", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(GameTime) }, null);

            if (doFinaleProp == null || finaleBossProp == null || myThrownProp == null
                || throwCooldownProp == null || blockCooldownProp == null)
                return;

            SnsGetState = BuildPropGetterObj(stateProp);
            SnsGetConfig = BuildPropGetterObj(configProp);
            SnsGetDoFinale = BuildPropGetterVal<bool>(doFinaleProp);
            SnsGetFinaleBoss = BuildPropGetterObj(finaleBossProp);
            SnsGetMyThrown = BuildPropGetterVal<ICollection?>(myThrownProp);
            SnsGetThrowCooldown = BuildPropGetterVal<float>(throwCooldownProp);
            SnsGetBlockCooldown = BuildPropGetterVal<float>(blockCooldownProp);

            if (lltkAnimProp != null && lltkUpdateMethod != null)
            {
                SnsGetLltkAnim = BuildPropGetterObj(lltkAnimProp);
                var dmUpd = new DynamicMethod("HM_Sns_LltkUpdate", typeof(void), [typeof(object), typeof(GameTime)], lltkAnimProp.PropertyType, skipVisibility: true);
                var il = dmUpd.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, lltkAnimProp.PropertyType);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(lltkUpdateMethod.IsVirtual ? OpCodes.Callvirt : OpCodes.Call, lltkUpdateMethod);
                il.Emit(OpCodes.Ret);
                SnsUpdateLltkAnim = dmUpd.CreateDelegate<Action<object, GameTime>>();
            }

            Type configType = configProp.PropertyType;
            PropertyInfo? toggleAdvBarProp = configType.GetProperty("ToggleAdventureBar", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo? configAdvBarProp = configType.GetProperty("ConfigureAdventureBar", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo? lltkKeybindProp = configType.GetProperty("LltkToggleKeybind", BindingFlags.Public | BindingFlags.Instance);
            if (toggleAdvBarProp != null) SnsGetToggleAdvBar = BuildPropGetterVal<KeybindList?>(toggleAdvBarProp);
            if (configAdvBarProp != null) SnsGetConfigAdvBar = BuildPropGetterVal<KeybindList?>(configAdvBarProp);
            if (lltkKeybindProp != null) SnsGetLltkKeybind = BuildPropGetterVal<KeybindList?>(lltkKeybindProp);

            // Locate GetFarmerExtData extension method for inShadows check (compiled zero-alloc delegate!)
            foreach (Type t in asm.GetTypes())
            {
                MethodInfo? m = t.GetMethod("GetFarmerExtData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Farmer) }, null);
                if (m != null)
                {
                    var dmExt = new DynamicMethod("HM_Sns_GetFarmerExt", typeof(object), [typeof(Farmer)], t, skipVisibility: true);
                    var il = dmExt.GetILGenerator();
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Call, m);
                    il.Emit(OpCodes.Ret);
                    SnsGetFarmerExtData = dmExt.CreateDelegate<Func<Farmer, object?>>();

                    FieldInfo? inShadowsField = m.ReturnType.GetField("inShadows", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    PropertyInfo? inShadowsProp = m.ReturnType.GetProperty("inShadows", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (inShadowsField != null)
                        SnsGetInShadows = BuildFieldGetter<Netcode.NetBool>(inShadowsField);
                    else if (inShadowsProp != null)
                        SnsGetInShadows = BuildPropGetterVal<Netcode.NetBool?>(inShadowsProp);
                    break;
                }
            }

            AndroidPatcher.harmony!.Patch(
                original: updateTicking,
                prefix: new HarmonyMethod(typeof(HotModsOptimizer), nameof(Prefix_Sns_UpdateTicking))
            );
            monitor.Log("HotModsOptimizer: patched SwordAndSorcerySMAPI ModSnS.GameLoop_UpdateTicking (zero-alloc compiled delegates).");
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

        object? state = SnsGetState!(__instance);
        if (state == null)
            return true;

        if (SnsGetDoFinale!(state))
            return true;
        if (SnsGetFinaleBoss!(state) != null)
            return true;
        if (SnsGetMyThrown!(state) is { Count: > 0 })
            return true;
        if (SnsGetThrowCooldown!(state) > 0f)
            return true;
        if (SnsGetBlockCooldown!(state) > 0f)
            return true;

        // Check inShadows NetBool (zero-alloc!)
        if (SnsGetFarmerExtData != null && SnsGetInShadows != null)
        {
            object? extData = SnsGetFarmerExtData(Game1.player);
            if (extData != null && SnsGetInShadows(extData) is { Value: true })
                return true;
        }

        // Check keybinds (zero-alloc on Android when no keys pressed)
        object? config = SnsGetConfig!(__instance);
        if (config != null)
        {
            if (SnsGetToggleAdvBar?.Invoke(config)?.JustPressed() == true)
                return true;
            if (SnsGetConfigAdvBar?.Invoke(config)?.JustPressed() == true)
                return true;
            if (SnsGetLltkKeybind?.Invoke(config)?.JustPressed() == true)
                return true;
        }

        // Keep LltkAnim ticking smoothly on idle frames (zero-alloc!)
        if (SnsGetLltkAnim != null && SnsUpdateLltkAnim != null)
        {
            object? anim = SnsGetLltkAnim(state);
            if (anim != null)
                SnsUpdateLltkAnim(anim, Game1.currentGameTime);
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
