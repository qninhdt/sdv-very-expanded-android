using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HarmonyLib;
using StardewValley.Monsters;
using StardewValley;
using StardewModdingAPI.Framework;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace StardewModdingAPI.Mobile.Mods;

internal static class FarmTypeManagerFix
{
    public const string DllFileName = "FarmTypeManager.dll";
    private static readonly ConcurrentDictionary<(Type BaseClass, int AssemblyCount), List<Type>> SubclassTypeCache = new();
    internal static void Init(AndroidModFixManager modFix)
    {
        modFix.RegisterOnModLoaded(DllFileName, OnAsmLoaded);
        modFix.RegisterOnModLoadedDeferred(DllFileName, OnAsmLoadedDeferred);
    }
    static void OnAsmLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        monitor.Log("start FarmTypeManagerFix");
        try
        {
            ApplyFix(asm);
        }
        catch (Exception ex)
        {
            monitor.Log(ex.ToString(), LogLevel.Error);
        }
        monitor.Log("done FarmTypeManagerFix");
    }

    static void OnAsmLoadedDeferred(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            // Monster.findPlayer is 100% in-game only; combine prefix + postfix into ONE Harmony patch call
            // deferred past Title Screen instead of two separate patches during Loading mods (~500ms saved!).
            MethodInfo? findPlayer = AccessTools.Method(typeof(Monster), "findPlayer", Type.EmptyTypes);
            if (findPlayer != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: findPlayer,
                    prefix: new HarmonyMethod(typeof(FarmTypeManagerFix), nameof(Monster_findPlayer_Prefix)),
                    postfix: new HarmonyMethod(typeof(FarmTypeManagerFix), nameof(Monster_findPlayer_Postfix))
                );
                monitor.Log("FarmTypeManagerFix: applied deferred combined Monster.findPlayer patch.", LogLevel.Trace);
            }
        }
        catch (Exception ex)
        {
            monitor.Log(ex.ToString(), LogLevel.Error);
        }
    }

    static void ApplyFix(Assembly ftm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        Harmony harmony = AndroidPatcher.harmony ?? new Harmony(nameof(FarmTypeManagerFix));
        Type? utilityType = ftm.GetType("FarmTypeManager.ModEntry+Utility");
        MethodInfo? getAllSubclassTypes = AccessTools.Method(utilityType, "GetAllSubclassTypes", new[] { typeof(Type) });
        if (getAllSubclassTypes != null)
        {
            harmony.Patch(
                original: getAllSubclassTypes,
                prefix: new HarmonyMethod(typeof(FarmTypeManagerFix), nameof(GetAllSubclassTypes_Prefix))
            );
        }
        Type? HarmonyPatch_OptimizeMonsterCode = ftm.GetType("FarmTypeManager.ModEntry+HarmonyPatch_OptimizeMonsterCode");
        MethodInfo ApplyPatch_Original = AccessTools.Method(HarmonyPatch_OptimizeMonsterCode, "ApplyPatch");
        harmony.Patch(
            original: ApplyPatch_Original,
            prefix: AccessTools.Method(typeof(FarmTypeManagerFix), nameof(ApplyPatch_EmptyImpl))
        );
    }
    public static bool ApplyPatch_EmptyImpl(Harmony harmony)
    {
        return false;
    }

    public static void OptimizeMonsterCode_ApplyPatch(Harmony harmony)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            //apply Harmony patches
            //bug in here
            monitor.Log($"Applying Harmony patch \"{nameof(OptimizeMonsterCode_ApplyPatch)}\": prefixing SDV method \"GameLocation.isCollidingPosition\".", LogLevel.Trace);

            monitor.Log($"Applying Harmony patch \"{nameof(OptimizeMonsterCode_ApplyPatch)}\": prefixing SDV method \"Monster.findPlayer\".", LogLevel.Trace);
            harmony.Patch(
                original: AccessTools.Method(typeof(Monster), "findPlayer", new Type[] { }),
                prefix: new HarmonyMethod(typeof(FarmTypeManagerFix), nameof(Monster_findPlayer_Prefix))
            );

            monitor.Log($"Applying Harmony patch \"{nameof(FarmTypeManagerFix)}\": postfixing SDV method \"Monster.findPlayer\".", LogLevel.Trace);
            harmony.Patch(
                original: AccessTools.Method(typeof(Monster), "findPlayer", new Type[] { }),
                postfix: new HarmonyMethod(typeof(FarmTypeManagerFix), nameof(Monster_findPlayer_Postfix))
            );
        }
        catch (Exception ex)
        {
            monitor.LogOnce($"Harmony patch \"{nameof(FarmTypeManagerFix)}\" failed to apply. Monsters might slow the game down or cause errors. Full error message: \n{ex.ToString()}", LogLevel.Error);
        }
    }

    private static bool Monster_findPlayer_Prefix(ref Farmer __result)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;

        try
        {
            if (!Context.IsMultiplayer) //if this is NOT a multiplayer session
            {
                __result = Game1.player; //return the current player
                return false; //skip the original method
            }
            else
                return true; //call the original method
        }
        catch (Exception ex)
        {
            monitor.LogOnce($"Harmony patch \"{nameof(Monster_findPlayer_Prefix)}\" has encountered an error. Monsters might cause the game to run slower in single-player mode. Full error message: \n{ex.ToString()}", LogLevel.Error);
            return true; //call the original method
        }
    }

    private static void Monster_findPlayer_Postfix(ref Farmer __result)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            if (__result == null) //if this method failed to return a farmer (possible due to other mods' patches, multiplayer/threading issues, etc)
            {
                __result = Game1.player; //assign the local player (should never be null because it causes immediate crashes in most contexts, but may still be possible)

                if (__result == null) //if the result is somehow still null
                {
                    monitor.LogOnce($"Monster.findPlayer and Game1.player both returned null. If errors occur, please share your full log file with this mod's developer.", LogLevel.Debug);
                    return;
                }
                else
                {
                    monitor.LogOnce($"Monster.findPlayer returned null. Using Game1.player instead.", LogLevel.Trace);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            monitor.LogOnce($"Harmony patch \"{nameof(Monster_findPlayer_Postfix)}\" has encountered an error. Full error message: \n{ex.ToString()}", LogLevel.Error);
            return; //call the original method
        }
    }

    private static bool IsNonGameFrameworkAssembly(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return true;
        return name.StartsWith("System", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.", StringComparison.Ordinal)
            || name.StartsWith("Mono.", StringComparison.Ordinal)
            || name.StartsWith("Xamarin.", StringComparison.Ordinal)
            || name.StartsWith("Java.", StringComparison.Ordinal)
            || name.StartsWith("Android.", StringComparison.Ordinal)
            || name.StartsWith("_Microsoft.", StringComparison.Ordinal)
            || name.StartsWith("MonoMod.", StringComparison.Ordinal)
            || name.Equals("mscorlib", StringComparison.Ordinal)
            || name.Equals("netstandard", StringComparison.Ordinal)
            || name.Equals("0Harmony", StringComparison.Ordinal)
            || name.Equals("Newtonsoft.Json", StringComparison.Ordinal)
            || name.Equals("SkiaSharp", StringComparison.Ordinal)
            || name.Equals("NVorbis", StringComparison.Ordinal)
            || name.Equals("SharpCompress", StringComparison.Ordinal)
            || name.Equals("Octokit", StringComparison.Ordinal)
            || name.Equals("MonoGame.Framework", StringComparison.Ordinal)
            || name.Equals("xTile", StringComparison.Ordinal)
            || name.Equals("BmFont", StringComparison.Ordinal)
            || name.Equals("Lidgren.Network", StringComparison.Ordinal)
            || name.Equals("SMAPIGameLoader", StringComparison.Ordinal)
            || name.Equals("StardewModdingAPI", StringComparison.Ordinal)
            || name.StartsWith("StardewModdingAPI.", StringComparison.Ordinal);
    }

    private static bool GetAllSubclassTypes_Prefix(Type baseClass, ref List<Type> __result)
    {
        if (baseClass == null)
            return true;

        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var key = (baseClass, assemblies.Length);
        if (SubclassTypeCache.TryGetValue(key, out List<Type>? cached))
        {
            __result = new List<Type>(cached);
            return false;
        }

        // Only scan StardewValley + loaded mod assemblies (skipping Mono.Android's 15,000+ Java binding types & BCL!).
        var found = new List<Type>();
        for (int i = 0; i < assemblies.Length; i++)
        {
            Assembly asm = assemblies[i];
            if (asm.IsDynamic)
                continue;
            string? asmName = asm.GetName().Name;
            if (IsNonGameFrameworkAssembly(asmName))
                continue;

            Type[] types;
            try
            {
                types = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(t => t != null).ToArray()!;
            }
            catch
            {
                continue;
            }

            for (int j = 0; j < types.Length; j++)
            {
                Type t = types[j];
                if (t != null && t.IsSubclassOf(baseClass))
                    found.Add(t);
            }
        }

        SubclassTypeCache.TryAdd(key, found);
        __result = new List<Type>(found);
        return false;
    }
}
