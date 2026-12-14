#if SMAPI_FOR_ANDROID
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime;
using System.Threading;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI.Framework;
using StardewValley;
using xTile;
using xTile.Display;
using xTile.Tiles;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Wave C (R8 + R9 + R10): Android Unified Memory (Managed + GPU/VRAM) Trim Manager.
/// <list type="bullet">
/// <item>Enforces an LRU VRAM budget (~120 MiB normal / ~64 MiB aggressive) on off-screen map tilesheets in <see cref="XnaDisplayDevice"/>.</item>
/// <item>Enforces an LRU cap (16 most recent NPCs) on loaded villager <see cref="NPC.Portrait"/> textures (prevents 372 MiB HD Portrait accumulation).</item>
/// <item>Triggers clean Gen2/LOH compaction during hidden black-screen moments (<c>DayEnding</c>) or Android <c>OnTrimMemory</c> pressure.</item>
/// </list>
/// </summary>
internal static class AndroidMemoryTrimManager
{
    private const long NormalTilesheetBudgetBytes = 120L * 1024 * 1024;     // 120 MiB VRAM
    private const long NormalTilesheetTargetBytes = 96L * 1024 * 1024;      // 96 MiB after trim
    private const long AggressiveTilesheetTargetBytes = 64L * 1024 * 1024;  // 64 MiB on DayEnding / LowMemory
    private const int MaxCachedPortraits = 16;

    private static readonly FieldInfo? XnaTileSheetTexturesField =
        typeof(XnaDisplayDevice).GetField("m_tileSheetTextures", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly Dictionary<TileSheet, long> TileSheetLastEpoch = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<NPC, long> PortraitLastEpoch = new(ReferenceEqualityComparer.Instance);
    private static readonly HashSet<Texture2D> ProtectedTextures = new(ReferenceEqualityComparer.Instance);
    private static readonly List<(TileSheet Sheet, Texture2D Tex, long Epoch, long Bytes)> EvictSheetCandidates = new(64);
    private static readonly List<(NPC Npc, long Epoch)> EvictPortraitCandidates = new(64);

    private static long CurrentEpoch;
    private static GameLocation? PreviousLocation;
    private static int EmergencyTrimRequested;

    /// <summary>Called from Android <c>Activity.OnTrimMemory</c> (may be off the game thread); schedules a main-thread trim.</summary>
    public static void RequestEmergencyTrim()
    {
        Interlocked.Exchange(ref EmergencyTrimRequested, 1);
    }

    /// <summary>Called once per game tick on the main thread to service any pending OS <c>OnTrimMemory</c> request.</summary>
    internal static void PollPendingEmergencyTrim(ContentCoordinator? contentCore, IMonitor? monitor)
    {
        if (Interlocked.Exchange(ref EmergencyTrimRequested, 0) == 0)
            return;

        if (!Context.IsWorldReady)
        {
            TriggerSafeGc(compacting: true);
            return;
        }

        Trim(contentCore, monitor, aggressive: true, runGc: true, reason: "Android OnTrimMemory");
    }

    /// <summary>Called when the player warps to a new location.</summary>
    internal static void OnPlayerWarped(GameLocation? oldLocation, GameLocation? newLocation, ContentCoordinator? contentCore, IMonitor? monitor)
    {
        CurrentEpoch++;
        PreviousLocation = oldLocation;

        MarkLocationSheets(newLocation, CurrentEpoch);
        MarkLocationPortraits(oldLocation, CurrentEpoch - 1);
        MarkLocationPortraits(newLocation, CurrentEpoch);

        Trim(contentCore, monitor, aggressive: false, runGc: false, reason: "Warp");
    }

    /// <summary>Called during <c>DayEnding</c> (black screen before overnight save) to trim VRAM and compact Gen2/LOH cleanly.</summary>
    internal static void OnDayEnding(ContentCoordinator? contentCore, IMonitor? monitor)
    {
        CurrentEpoch++;
        MarkLocationSheets(Game1.currentLocation, CurrentEpoch);
        Trim(contentCore, monitor, aggressive: true, runGc: true, reason: "DayEnding");
    }

    /// <summary>Reset tracking state when returning to the title screen.</summary>
    internal static void Reset()
    {
        TileSheetLastEpoch.Clear();
        PortraitLastEpoch.Clear();
        PreviousLocation = null;
        CurrentEpoch = 0;
    }

    private static void MarkLocationSheets(GameLocation? location, long epoch)
    {
        Map? map = location?.map;
        if (map == null)
            return;

        var sheets = map.TileSheets;
        for (int i = 0; i < sheets.Count; i++)
            TileSheetLastEpoch[sheets[i]] = epoch;
    }

    private static void MarkLocationPortraits(GameLocation? location, long epoch)
    {
        if (location == null)
            return;

        var chars = location.characters;
        for (int i = 0; i < chars.Count; i++)
        {
            if (chars[i] is NPC npc && npc.IsVillager && npc.Portrait != null)
                PortraitLastEpoch[npc] = epoch;
        }
    }

    private static void Trim(ContentCoordinator? contentCore, IMonitor? monitor, bool aggressive, bool runGc, string reason)
    {
        if (contentCore == null)
            return;

        long freedSheetBytes = 0;
        int freedSheets = 0;
        long freedPortraitBytes = 0;
        int freedPortraits = 0;

        try
        {
            (freedSheets, freedSheetBytes) = TrimTilesheets(contentCore, aggressive);
            (freedPortraits, freedPortraitBytes) = TrimPortraits(contentCore, aggressive);
        }
        catch (Exception ex)
        {
            monitor?.Log($"AndroidMemoryTrimManager ({reason}) warning: {ex.Message}", LogLevel.Trace);
        }

        if (runGc)
            TriggerSafeGc(compacting: true);

        if (freedSheets > 0 || freedPortraits > 0 || runGc)
        {
            double freedMb = (freedSheetBytes + freedPortraitBytes) / (1024.0 * 1024.0);
            double heapMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
            monitor?.Log(
                $"MemoryTrim ({reason}): evicted {freedSheets} tilesheets + {freedPortraits} portraits (~{freedMb:F1} MiB VRAM), managed heap={heapMb:F1} MiB.",
                LogLevel.Trace
            );
        }
    }

    private static (int Count, long Bytes) TrimTilesheets(ContentCoordinator contentCore, bool aggressive)
    {
        if (Game1.mapDisplayDevice is not XnaDisplayDevice xna || XnaTileSheetTexturesField == null)
            return (0, 0);

        if (XnaTileSheetTexturesField.GetValue(xna) is not Dictionary<TileSheet, Texture2D> sheetTextures || sheetTextures.Count == 0)
            return (0, 0);

        ProtectedTextures.Clear();
        long totalUniqueBytes = 0;

        // Protect currently bound GPU textures & current/previous location tilesheets
        var gd = Game1.graphics?.GraphicsDevice;
        if (gd != null)
        {
            var bound = gd.Textures;
            for (int i = 0; i < 4; i++)
            {
                if (bound[i] is Texture2D bt)
                    ProtectedTextures.Add(bt);
            }
        }
        ProtectLocationTextures(Game1.currentLocation, sheetTextures);
        if (!aggressive)
            ProtectLocationTextures(PreviousLocation, sheetTextures);

        // Compute total unique VRAM currently held by tilesheets
        var seenUnique = new HashSet<Texture2D>(ReferenceEqualityComparer.Instance);
        EvictSheetCandidates.Clear();
        long minProtectedEpoch = aggressive ? CurrentEpoch : CurrentEpoch - 1;

        foreach (var (sheet, tex) in sheetTextures)
        {
            if (tex == null || tex.IsDisposed)
                continue;

            long texBytes = (long)tex.ActualWidth * tex.ActualHeight * 4L;
            if (seenUnique.Add(tex))
                totalUniqueBytes += texBytes;

            if (ProtectedTextures.Contains(tex))
                continue;

            long lastEpoch = TileSheetLastEpoch.TryGetValue(sheet, out long ep) ? ep : 0;
            if (lastEpoch < minProtectedEpoch)
                EvictSheetCandidates.Add((sheet, tex, lastEpoch, texBytes));
        }

        long budget = aggressive ? AggressiveTilesheetTargetBytes : NormalTilesheetBudgetBytes;
        if (totalUniqueBytes <= budget || EvictSheetCandidates.Count == 0)
            return (0, 0);

        long target = aggressive ? AggressiveTilesheetTargetBytes : NormalTilesheetTargetBytes;
        EvictSheetCandidates.Sort(static (a, b) =>
        {
            int c = a.Epoch.CompareTo(b.Epoch);
            return c != 0 ? c : b.Bytes.CompareTo(a.Bytes);
        });

        // Build reference count of each Texture2D across remaining sheetTextures entries
        var refCounts = new Dictionary<Texture2D, int>(ReferenceEqualityComparer.Instance);
        foreach (var tex in sheetTextures.Values)
        {
            if (tex != null && !tex.IsDisposed)
            {
                refCounts.TryGetValue(tex, out int rc);
                refCounts[tex] = rc + 1;
            }
        }

        int evicted = 0;
        long freedBytes = 0;
        var mainContent = contentCore.MainContentManager;

        for (int i = 0; i < EvictSheetCandidates.Count && totalUniqueBytes > target; i++)
        {
            var (sheet, tex, _, bytes) = EvictSheetCandidates[i];
            if (ProtectedTextures.Contains(tex))
                continue;

            sheetTextures.Remove(sheet);
            TileSheetLastEpoch.Remove(sheet);

            if (refCounts.TryGetValue(tex, out int rc))
            {
                rc--;
                refCounts[tex] = rc;
                if (rc > 0)
                    continue; // still referenced by another active TileSheet
            }

            // Last TileSheet reference removed -> evict from Game1.content without force-disposing
            // (dispose: false prevents ObjectDisposedException if any mod/TemporaryAnimatedSprite still holds a ref;
            // unreferenced Texture2D instances are freed safely on the GL thread by MonoGame's GraphicsResource finalizer).
            if (!string.IsNullOrEmpty(tex.Name))
            {
                try
                {
                    IAssetName parsed = contentCore.ParseAssetName(tex.Name, allowLocales: true);
                    mainContent.InvalidateCache(parsed, dispose: false);
                }
                catch { }
            }

            evicted++;
            freedBytes += bytes;
            totalUniqueBytes -= bytes;
        }

        return (evicted, freedBytes);
    }

    private static void ProtectLocationTextures(GameLocation? location, Dictionary<TileSheet, Texture2D> sheetTextures)
    {
        Map? map = location?.map;
        if (map == null)
            return;

        var sheets = map.TileSheets;
        for (int i = 0; i < sheets.Count; i++)
        {
            if (sheetTextures.TryGetValue(sheets[i], out Texture2D? tex) && tex != null)
                ProtectedTextures.Add(tex);
        }
    }

    private static (int Count, long Bytes) TrimPortraits(ContentCoordinator contentCore, bool aggressive)
    {
        // Never dispose portraits while a menu (DialogueBox, SocialPage, ProfileMenu) is open and may hold direct Texture2D refs
        if (Game1.activeClickableMenu != null)
            return (0, 0);

        // On aggressive trim (DayEnding / OnTrimMemory), also discover any villager portraits loaded since last warp
        if (aggressive && Game1.locations != null)
        {
            var locs = Game1.locations;
            for (int li = 0; li < locs.Count; li++)
            {
                var chars = locs[li].characters;
                for (int ci = 0; ci < chars.Count; ci++)
                {
                    if (chars[ci] is NPC npc && npc.IsVillager && npc.Portrait != null)
                        PortraitLastEpoch.TryAdd(npc, 0);
                }
            }
        }

        if (PortraitLastEpoch.Count <= MaxCachedPortraits)
            return (0, 0);

        GameLocation? currentLoc = Game1.currentLocation;
        EvictPortraitCandidates.Clear();
        foreach (var (npc, epoch) in PortraitLastEpoch)
        {
            if (npc.Portrait == null || npc.Portrait.IsDisposed)
                continue;
            if (ReferenceEquals(npc.currentLocation, currentLoc))
                continue;
            EvictPortraitCandidates.Add((npc, epoch));
        }

        int toEvict = PortraitLastEpoch.Count - MaxCachedPortraits;
        if (toEvict <= 0 || EvictPortraitCandidates.Count == 0)
            return (0, 0);

        EvictPortraitCandidates.Sort(static (a, b) => a.Epoch.CompareTo(b.Epoch));

        // Collect all portraits still referenced by protected NPCs so we never dispose a shared Texture2D
        var activePortraits = new HashSet<Texture2D>(ReferenceEqualityComparer.Instance);
        if (currentLoc != null)
        {
            var chars = currentLoc.characters;
            for (int i = 0; i < chars.Count; i++)
            {
                if (chars[i] is NPC npc && npc.Portrait != null)
                    activePortraits.Add(npc.Portrait);
            }
        }

        int evicted = 0;
        long freedBytes = 0;
        var mainContent = contentCore.MainContentManager;

        for (int i = 0; i < EvictPortraitCandidates.Count && evicted < toEvict; i++)
        {
            NPC npc = EvictPortraitCandidates[i].Npc;
            Texture2D? tex = npc.Portrait;
            PortraitLastEpoch.Remove(npc);
            if (tex == null || tex.IsDisposed)
                continue;

            npc.Portrait = null; // NPC.Portrait getter reloads lazily on next dialogue/social view

            if (activePortraits.Contains(tex))
                continue;

            long bytes = (long)tex.ActualWidth * tex.ActualHeight * 4L;
            if (!string.IsNullOrEmpty(tex.Name))
            {
                try
                {
                    IAssetName parsed = contentCore.ParseAssetName(tex.Name, allowLocales: true);
                    mainContent.InvalidateCache(parsed, dispose: false);
                }
                catch { }
            }

            evicted++;
            freedBytes += bytes;
        }

        return (evicted, freedBytes);
    }

    private static void TriggerSafeGc(bool compacting)
    {
        try
        {
            if (compacting)
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: compacting, compacting: compacting);
        }
        catch { }
    }
}
#endif
