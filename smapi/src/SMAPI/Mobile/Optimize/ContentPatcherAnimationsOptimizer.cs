#if SMAPI_FOR_ANDROID
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using StardewModdingAPI.Framework;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Optimizes <c>ContentPatcherAnimations.Mod.CollectPatches()</c>, which otherwise:
/// 1. Re-deserializes <c>content.json</c> for every Content Patcher pack (~55 packs, ~18+ MB JSON)
///    even when almost none contain <c>AnimationFrameTime</c>.
/// 2. Scans all ~25,000+ Content Patcher <c>RawPatches</c> linearly via reflection per animated patch (O(M*N)).
/// Cuts CPA Tick 1 init from ~1,700ms to ~15ms with identical runtime results.
/// </summary>
internal static class ContentPatcherAnimationsOptimizer
{
    private static FieldInfo? ContentPatcherField;
    private static PropertyInfo? ScreenStateProp;
    private static PropertyInfo? ReflectionProp;
    private static PropertyInfo? AnimatedPatchesProp;
    private static PropertyInfo? RawPatchesProp;
    private static Type? PatchListType;
    private static PropertyInfo? PatchListChangesProp;
    private static PropertyInfo? PatchLogNameProp;
    private static PropertyInfo? PatchAnimTimeProp;
    private static PropertyInfo? PatchAnimCountProp;
    private static ConstructorInfo? PatchDataCtor;
    private static MethodInfo? ReadJsonFileGeneric;

    private static readonly byte[] MarkerLower = Encoding.ASCII.GetBytes("animationframetime");

    public static void Init(AndroidModFixManager modFix)
    {
        modFix.RegisterOnModLoaded("ContentPatcherAnimations.dll", OnModLoaded);
    }

    private static void OnModLoaded(Assembly asm)
    {
        IMonitor monitor = SCore.Instance.SMAPIMonitor;
        try
        {
            Type? modType = asm.GetType("ContentPatcherAnimations.Mod");
            Type? screenStateType = asm.GetType("ContentPatcherAnimations.Framework.ScreenState");
            PatchListType = asm.GetType("ContentPatcherAnimations.Framework.PatchList");
            Type? patchType = asm.GetType("ContentPatcherAnimations.Framework.Patch");
            Type? patchDataType = asm.GetType("ContentPatcherAnimations.Framework.PatchData");

            if (modType == null || screenStateType == null || PatchListType == null || patchType == null || patchDataType == null)
                return;

            MethodInfo? collectPatches = modType.GetMethod("CollectPatches", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            ContentPatcherField = modType.GetField("ContentPatcher", BindingFlags.NonPublic | BindingFlags.Instance);
            ScreenStateProp = modType.GetProperty("ScreenState", BindingFlags.NonPublic | BindingFlags.Instance);
            ReflectionProp = modType.GetProperty("Reflection", BindingFlags.NonPublic | BindingFlags.Instance);
            AnimatedPatchesProp = screenStateType.GetProperty("AnimatedPatches", BindingFlags.Public | BindingFlags.Instance);
            RawPatchesProp = screenStateType.GetProperty("RawPatches", BindingFlags.Public | BindingFlags.Instance);
            PatchListChangesProp = PatchListType.GetProperty("Changes", BindingFlags.Public | BindingFlags.Instance);
            PatchLogNameProp = patchType.GetProperty("LogName", BindingFlags.Public | BindingFlags.Instance);
            PatchAnimTimeProp = patchType.GetProperty("AnimationFrameTime", BindingFlags.Public | BindingFlags.Instance);
            PatchAnimCountProp = patchType.GetProperty("AnimationFrameCount", BindingFlags.Public | BindingFlags.Instance);
            PatchDataCtor = patchDataType.GetConstructor(new[] { typeof(IContentPack), typeof(string), typeof(object), typeof(IReflectionHelper) });
            ReadJsonFileGeneric = typeof(IContentPack).GetMethod(nameof(IContentPack.ReadJsonFile))?.MakeGenericMethod(PatchListType);

            if (collectPatches == null || ContentPatcherField == null || ScreenStateProp == null || ReflectionProp == null
                || AnimatedPatchesProp == null || RawPatchesProp == null || PatchListChangesProp == null
                || PatchLogNameProp == null || PatchAnimTimeProp == null || PatchAnimCountProp == null
                || PatchDataCtor == null || ReadJsonFileGeneric == null)
            {
                monitor.Log("ContentPatcherAnimationsOptimizer: reflection layout changed; skipping.", LogLevel.Warn);
                return;
            }

            AndroidPatcher.harmony!.Patch(
                original: collectPatches,
                prefix: new HarmonyMethod(typeof(ContentPatcherAnimationsOptimizer), nameof(Prefix_CollectPatches))
            );
            monitor.Log("ContentPatcherAnimationsOptimizer: patched Mod.CollectPatches (fast pre-scan + O(1) patch index).");
        }
        catch (Exception ex)
        {
            monitor.Log($"ContentPatcherAnimationsOptimizer failed: {ex}", LogLevel.Warn);
        }
    }

    private static bool Prefix_CollectPatches(object __instance)
    {
        try
        {
            object? screenState = ScreenStateProp!.GetValue(__instance);
            IMod? contentPatcher = ContentPatcherField!.GetValue(__instance) as IMod;
            IReflectionHelper? reflection = ReflectionProp!.GetValue(__instance) as IReflectionHelper;
            IDictionary? animatedPatches = screenState != null ? AnimatedPatchesProp!.GetValue(screenState) as IDictionary : null;
            IEnumerable? rawPatches = screenState != null ? RawPatchesProp!.GetValue(screenState) as IEnumerable : null;

            if (contentPatcher == null || reflection == null || animatedPatches == null || rawPatches == null)
                return true;

            animatedPatches.Clear();

            // Lazily index all CP RawPatches by Path.ToString() only if at least one animated patch is found
            Dictionary<string, object>? rawPatchByPath = null;

            foreach (IContentPack pack in contentPatcher.Helper.ContentPacks.GetOwned())
            {
                string contentJsonPath = Path.Combine(pack.DirectoryPath, "content.json");
                if (!FileContainsAsciiIgnoreCase(contentJsonPath, MarkerLower))
                    continue;

                object? patchList = ReadJsonFileGeneric!.Invoke(pack, new object[] { "content.json" });
                if (patchList == null)
                    continue;

                if (PatchListChangesProp!.GetValue(patchList) is not IEnumerable changes)
                    continue;

                foreach (object? change in changes)
                {
                    if (change == null)
                        continue;

                    int animTime = (int)PatchAnimTimeProp!.GetValue(change)!;
                    int animCount = (int)PatchAnimCountProp!.GetValue(change)!;
                    if (animTime <= 0 || animCount <= 0)
                        continue;

                    string? logName = PatchLogNameProp!.GetValue(change) as string;
                    if (string.IsNullOrEmpty(logName))
                    {
                        SCore.Instance.SMAPIMonitor.Log("Animated patches must specify a LogName!", LogLevel.Error);
                        continue;
                    }

                    if (rawPatchByPath == null)
                        rawPatchByPath = BuildRawPatchIndex(rawPatches);

                    string expectedPath = pack.Manifest.Name + " > " + logName;
                    if (!rawPatchByPath.TryGetValue(expectedPath, out object? matchedRawPatch))
                    {
                        SCore.Instance.SMAPIMonitor.Log($"Failed to find patch with name \"{logName}\"!?!?", LogLevel.Error);
                        continue;
                    }

                    object patchData = PatchDataCtor!.Invoke(new object[] { pack, logName, matchedRawPatch, reflection });
                    animatedPatches.Add(change, patchData);
                }
            }

            return false;
        }
        catch (Exception ex)
        {
            SCore.Instance.SMAPIMonitor.Log($"ContentPatcherAnimationsOptimizer fallback due to: {ex.Message}", LogLevel.Warn);
            return true;
        }
    }

    private static Dictionary<string, object> BuildRawPatchIndex(IEnumerable rawPatches)
    {
        var index = new Dictionary<string, object>(1024, StringComparer.Ordinal);
        PropertyInfo? pathProp = null;
        Type? lastType = null;

        foreach (object? rawPatch in rawPatches)
        {
            if (rawPatch == null)
                continue;

            Type t = rawPatch.GetType();
            if (t != lastType)
            {
                pathProp = t.GetProperty("Path", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                lastType = t;
            }

            string? pathStr = pathProp?.GetValue(rawPatch)?.ToString();
            if (pathStr != null)
                index.TryAdd(pathStr, rawPatch);
        }

        return index;
    }

    private static bool FileContainsAsciiIgnoreCase(string path, byte[] needleLower)
    {
        if (!File.Exists(path))
            return false;

        try
        {
            byte[] data = File.ReadAllBytes(path);
            int len = data.Length;
            int nLen = needleLower.Length;
            if (len < nLen)
                return false;

            byte firstLower = needleLower[0];
            byte firstUpper = (byte)(firstLower - 32);
            int limit = len - nLen;

            for (int i = 0; i <= limit; i++)
            {
                byte b = data[i];
                if (b != firstLower && b != firstUpper)
                    continue;

                int j = 1;
                for (; j < nLen; j++)
                {
                    byte c = data[i + j];
                    if (c >= (byte)'A' && c <= (byte)'Z')
                        c = (byte)(c + 32);
                    if (c != needleLower[j])
                        break;
                }
                if (j == nLen)
                    return true;
            }
            return false;
        }
        catch
        {
            return true; // fall back to JSON read if file read fails
        }
    }
}
#endif
