using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace StardewModdingAPI.Mobile.Mods;

/// <summary>
/// Fixes a Harmony 2.4+ CodeMatcher off-by-one in BETAS.Triggers.MonsterKilled.Transpiler:
/// upstream calls <c>CodeMatcher.End().SetOpcodeAndAdvance(Ldarg_1).Insert(...)</c>, which advances
/// past the end of the instruction list so <c>Insert()</c> throws
/// <c>InvalidOperationException: Cannot insert instructions at invalid position</c>.
/// </summary>
internal static class BETASFix
{
    private static MethodInfo? _triggerMethod;

    public static void Init(AndroidModFixManager modFix)
    {
        modFix.RegisterOnModLoaded("BETAS.dll", OnModLoaded);
    }

    private static void OnModLoaded(Assembly asm)
    {
        try
        {
            Type? mkType = asm.GetType("BETAS.Triggers.MonsterKilled");
            MethodInfo? transpiler = mkType?.GetMethod("Transpiler", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            _triggerMethod = mkType?.GetMethod("Trigger", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (transpiler == null || _triggerMethod == null)
                return;

            AndroidPatcher.harmony.Patch(
                original: transpiler,
                prefix: new HarmonyMethod(typeof(BETASFix), nameof(Prefix_Transpiler))
            );
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[BETASFix] Failed to patch MonsterKilled.Transpiler: {ex}");
        }
    }

    private static bool Prefix_Transpiler(IEnumerable<CodeInstruction> instructions, ref IEnumerable<CodeInstruction> __result)
    {
        if (_triggerMethod == null)
            return true;

        var list = instructions.ToList();
        if (list.Count == 0 || list[^1].opcode != OpCodes.Ret)
            return true;

        // Preserve any jump labels attached to the final `ret` on the first injected instruction.
        var lastRet = list[^1];
        var injected = new List<CodeInstruction>
        {
            new CodeInstruction(OpCodes.Ldarg_1) { labels = new List<Label>(lastRet.labels) },
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldloc_3),
            new CodeInstruction(OpCodes.Ldarg_S, (byte)4),
            new CodeInstruction(OpCodes.Call, _triggerMethod),
            new CodeInstruction(OpCodes.Ret)
        };
        lastRet.labels.Clear();
        list.RemoveAt(list.Count - 1);
        list.AddRange(injected);

        __result = list;
        return false;
    }
}
