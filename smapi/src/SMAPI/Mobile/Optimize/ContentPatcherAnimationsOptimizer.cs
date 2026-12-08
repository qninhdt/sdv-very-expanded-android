#if SMAPI_FOR_ANDROID
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Optimizes <c>ContentPatcherAnimations</c>:
/// 1. Boot: Replaces <c>Mod.CollectPatches()</c> full JSON re-deserialization + O(M*N) scan with fast ASCII pre-scan + O(1) dictionary index (~1,700ms -> ~15ms).
/// 2. In-Game (Wave 1 M1): Replaces <c>SpriteBatchPatcher.Apply</c> (which patched all 7 <c>SpriteBatch.Draw</c> overloads including the delegating
///    <c>float scale</c> wrapper, firing <c>After_Draw</c> 2.02x per sprite and calling <c>ParseAssetName</c> ~9,151x/frame = 12.98ms + 3.80MB/f!)
///    with a zero-allocation O(1) <c>ReferenceEquals</c> filter over the 1-4 active animated <c>Texture2D</c> targets on only the 6 terminal overloads.
/// </summary>
internal static class ContentPatcherAnimationsOptimizer
{
    // CollectPatches reflection handles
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

    // Fast SpriteBatch.Draw tracker handles
    private static FieldInfo? ModInstanceField;
    private static FieldInfo? PatcherGetDrawTrackerField;
    private static PropertyInfo? PatchDataTargetProp;
    private static PropertyInfo? PatchDataTargetNameProp;
    private static PropertyInfo? PatchDataIsActiveProp;
    private static PropertyInfo? PatchDataIsReadyProp;
    private static Func<object>? GetDrawTrackerFunc;
    private static Action<object, IAssetName, Rectangle?>? TrackDelegate;

    // Flat reference arrays (typically 0-4 entries; zero allocation on SpriteBatch.Draw hot path!)
    private static Texture2D[] TargetTextures = Array.Empty<Texture2D>();
    private static IAssetName[] TargetAssetNames = Array.Empty<IAssetName>();
    private static object? CachedPrimaryTracker;
    private static bool SpriteBatchFastPathInstalled;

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
            Type? spriteBatchPatcherType = asm.GetType("ContentPatcherAnimations.Patches.SpriteBatchPatcher");
            Type? assetDrawTrackerType = asm.GetType("ContentPatcherAnimations.Framework.AssetDrawTracker");

            if (modType == null || screenStateType == null || PatchListType == null || patchType == null || patchDataType == null)
                return;

            MethodInfo? collectPatches = modType.GetMethod("CollectPatches", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            ContentPatcherField = modType.GetField("ContentPatcher", BindingFlags.NonPublic | BindingFlags.Instance);
            ModInstanceField = modType.GetField("instance", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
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

            if (collectPatches != null && ContentPatcherField != null && ScreenStateProp != null && ReflectionProp != null
                && AnimatedPatchesProp != null && RawPatchesProp != null && PatchListChangesProp != null
                && PatchLogNameProp != null && PatchAnimTimeProp != null && PatchAnimCountProp != null
                && PatchDataCtor != null && ReadJsonFileGeneric != null)
            {
                AndroidPatcher.harmony!.Patch(
                    original: collectPatches,
                    prefix: new HarmonyMethod(typeof(ContentPatcherAnimationsOptimizer), nameof(Prefix_CollectPatches))
                );
                monitor.Log("ContentPatcherAnimationsOptimizer: patched Mod.CollectPatches (fast pre-scan + O(1) patch index).");
            }

            // Wave 1 M1: Replace SpriteBatchPatcher.Apply with zero-alloc O(1) ReferenceEquals filter on only terminal Draw overloads
            if (spriteBatchPatcherType != null && assetDrawTrackerType != null)
            {
                MethodInfo? applyMethod = spriteBatchPatcherType.GetMethod("Apply", BindingFlags.Public | BindingFlags.Instance);
                PatcherGetDrawTrackerField = spriteBatchPatcherType.GetField("GetDrawTracker", BindingFlags.NonPublic | BindingFlags.Static);
                MethodInfo? trackMethod = assetDrawTrackerType.GetMethod("Track", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(IAssetName), typeof(Rectangle?) }, null);
                MethodInfo? refreshMethod = patchDataType.GetMethod("RefreshIfNeeded", BindingFlags.Public | BindingFlags.Instance);
                PatchDataTargetProp = patchDataType.GetProperty("Target", BindingFlags.Public | BindingFlags.Instance);
                PatchDataTargetNameProp = patchDataType.GetProperty("TargetName", BindingFlags.Public | BindingFlags.Instance);
                PatchDataIsActiveProp = patchDataType.GetProperty("IsActive", BindingFlags.Public | BindingFlags.Instance);
                PatchDataIsReadyProp = patchDataType.GetProperty("IsReady", BindingFlags.Public | BindingFlags.Instance);

                if (applyMethod != null && PatcherGetDrawTrackerField != null && trackMethod != null && refreshMethod != null
                    && PatchDataTargetProp != null && PatchDataTargetNameProp != null)
                {
                    TrackDelegate = BuildTrackDelegate(assetDrawTrackerType, trackMethod);

                    AndroidPatcher.harmony!.Patch(
                        original: applyMethod,
                        prefix: new HarmonyMethod(typeof(ContentPatcherAnimationsOptimizer), nameof(Prefix_SpriteBatchPatcher_Apply))
                    );

                    AndroidPatcher.harmony!.Patch(
                        original: refreshMethod,
                        postfix: new HarmonyMethod(typeof(ContentPatcherAnimationsOptimizer), nameof(Postfix_PatchData_RefreshIfNeeded))
                    );

                    monitor.Log("ContentPatcherAnimationsOptimizer: hooked SpriteBatchPatcher.Apply + PatchData.RefreshIfNeeded (zero-alloc O(1) Draw filter).");
                }
            }
        }
        catch (Exception ex)
        {
            monitor.Log($"ContentPatcherAnimationsOptimizer failed: {ex}", LogLevel.Warn);
        }
    }

    private static Action<object, IAssetName, Rectangle?> BuildTrackDelegate(Type trackerType, MethodInfo trackMethod)
    {
        var dm = new DynamicMethod(
            "CPA_FastTrack",
            typeof(void),
            new[] { typeof(object), typeof(IAssetName), typeof(Rectangle?) },
            trackerType,
            skipVisibility: true
        );
        ILGenerator il = dm.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Castclass, trackerType);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Callvirt, trackMethod);
        il.Emit(OpCodes.Ret);
        return dm.CreateDelegate<Action<object, IAssetName, Rectangle?>>();
    }

    /// <summary>
    /// Replaces CPA's 7 SpriteBatch.Draw postfixes with 6 terminal-overload postfixes using O(1) ReferenceEquals filtering.
    /// Skips <c>Draw(..., float scale, ...)</c> which delegates to <c>Draw(..., Vector2 scale, ...)</c> (eliminates 2.02x double-firing).
    /// </summary>
    private static bool Prefix_SpriteBatchPatcher_Apply(Harmony harmony, IMonitor monitor)
    {
        try
        {
            object? rawDelegate = PatcherGetDrawTrackerField?.GetValue(null);
            if (rawDelegate is Delegate del)
            {
                // Wrap Func<AssetDrawTracker> into Func<object> cleanly via DynamicMethod (0 alloc on call)
                MethodInfo invokeMethod = del.GetType().GetMethod("Invoke")!;
                var dm = new DynamicMethod("CPA_InvokeGetTracker", typeof(object), new[] { typeof(object) }, typeof(ContentPatcherAnimationsOptimizer), skipVisibility: true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, del.GetType());
                il.Emit(OpCodes.Callvirt, invokeMethod);
                il.Emit(OpCodes.Ret);
                var bound = dm.CreateDelegate<Func<object, object>>();
                GetDrawTrackerFunc = () => bound(del);
            }

            if (GetDrawTrackerFunc == null || TrackDelegate == null)
                return true; // fallback to original CPA patcher

            if (!SpriteBatchFastPathInstalled)
            {
                SpriteBatchFastPathInstalled = true;
                var withSrc = new HarmonyMethod(typeof(ContentPatcherAnimationsOptimizer), nameof(FastAfterDraw));
                var withoutSrc = new HarmonyMethod(typeof(ContentPatcherAnimationsOptimizer), nameof(FastAfterDraw_NoSrc));

                int patchedCount = 0;
                foreach (MethodInfo method in typeof(SpriteBatch).GetMethods(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (method.Name != "Draw")
                        continue;

                    ParameterInfo[] parms = method.GetParameters();
                    // Skip delegating overload: Draw(Texture2D, Vector2, Rectangle?, Color, float, Vector2, float scale, SpriteEffects, float)
                    bool isFloatScaleWrapper = parms.Length == 9 && parms[6].ParameterType == typeof(float);
                    if (isFloatScaleWrapper)
                        continue;

                    bool hasSourceRect = parms.Any(p => p.Name == "sourceRectangle");
                    harmony.Patch(original: method, postfix: hasSourceRect ? withSrc : withoutSrc);
                    patchedCount++;
                }

                SCore.Instance.SMAPIMonitor.Log($"ContentPatcherAnimationsOptimizer: installed fast zero-alloc postfix on {patchedCount} terminal SpriteBatch.Draw overloads (skipped float-scale wrapper).");
            }

            return false; // skip CPA's original 7-overload ParseAssetName postfixes
        }
        catch (Exception ex)
        {
            SCore.Instance.SMAPIMonitor.Log($"ContentPatcherAnimationsOptimizer SpriteBatchPatcher fallback: {ex.Message}", LogLevel.Warn);
            return true;
        }
    }

    private static void FastAfterDraw(Texture2D? texture, Rectangle? sourceRectangle)
    {
        if (texture == null)
            return;

        Texture2D[] targets = TargetTextures;
        for (int i = 0; i < targets.Length; i++)
        {
            if (ReferenceEquals(texture, targets[i]))
            {
                TrackMatch(i, sourceRectangle);
                return;
            }
        }
    }

    private static void FastAfterDraw_NoSrc(Texture2D? texture)
    {
        if (texture == null)
            return;

        Texture2D[] targets = TargetTextures;
        for (int i = 0; i < targets.Length; i++)
        {
            if (ReferenceEquals(texture, targets[i]))
            {
                TrackMatch(i, null);
                return;
            }
        }
    }

    private static void TrackMatch(int index, Rectangle? sourceRectangle)
    {
        IAssetName[] names = TargetAssetNames;
        if ((uint)index >= (uint)names.Length)
            return;

        object? tracker = !Context.IsSplitScreen ? CachedPrimaryTracker : null;
        if (tracker == null)
        {
            tracker = GetDrawTrackerFunc?.Invoke();
            if (tracker == null)
                return;
            if (!Context.IsSplitScreen && Context.ScreenId == 0)
                CachedPrimaryTracker = tracker;
        }

        TrackDelegate!(tracker, names[index], sourceRectangle);
    }

    private static void Postfix_PatchData_RefreshIfNeeded(object __instance)
    {
        // Fast check: if this PatchData's Target is already in TargetTextures, no rebuild needed
        Texture2D? target = PatchDataTargetProp?.GetValue(__instance) as Texture2D;
        if (target != null)
        {
            Texture2D[] existing = TargetTextures;
            for (int i = 0; i < existing.Length; i++)
            {
                if (ReferenceEquals(existing[i], target))
                    return;
            }
        }

        RebuildTargetTable();
    }

    private static void RebuildTargetTable()
    {
        try
        {
            object? modInstance = ModInstanceField?.GetValue(null);
            object? screenState = modInstance != null ? ScreenStateProp?.GetValue(modInstance) : null;
            IDictionary? animatedPatches = screenState != null ? AnimatedPatchesProp?.GetValue(screenState) as IDictionary : null;
            if (animatedPatches == null || animatedPatches.Count == 0)
            {
                TargetTextures = Array.Empty<Texture2D>();
                TargetAssetNames = Array.Empty<IAssetName>();
                return;
            }

            var textures = new List<Texture2D>(4);
            var names = new List<IAssetName>(4);

            foreach (DictionaryEntry entry in animatedPatches)
            {
                object? patchData = entry.Value;
                if (patchData == null)
                    continue;

                Texture2D? tex = PatchDataTargetProp?.GetValue(patchData) as Texture2D;
                IAssetName? assetName = PatchDataTargetNameProp?.GetValue(patchData) as IAssetName;
                if (tex == null || assetName == null)
                    continue;

                bool duplicate = false;
                for (int i = 0; i < textures.Count; i++)
                {
                    if (ReferenceEquals(textures[i], tex))
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate)
                {
                    textures.Add(tex);
                    names.Add(assetName);
                }
            }

            TargetTextures = textures.Count > 0 ? textures.ToArray() : Array.Empty<Texture2D>();
            TargetAssetNames = names.Count > 0 ? names.ToArray() : Array.Empty<IAssetName>();
            CachedPrimaryTracker = null;
        }
        catch
        {
            // ignore transient state during init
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

            RebuildTargetTable();
            SCore.Instance.SMAPIMonitor.Log($"ContentPatcherAnimationsOptimizer: tracking {TargetTextures.Length} animated texture(s) across {animatedPatches.Count} animated patch(es).");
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
