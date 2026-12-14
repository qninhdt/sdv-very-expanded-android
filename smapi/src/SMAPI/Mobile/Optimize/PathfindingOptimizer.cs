using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Pathfinding;
using StardewValley.TerrainFeatures;
using xTile;
using xTile.Layers;
using xTile.Tiles;

namespace StardewModdingAPI.Mobile.Optimizer;

/// <summary>
/// Optimizes NPC schedule pathfinding and inter-location warp graph construction:
/// 1. Replaces <see cref="PathFindController.findPathForNPCSchedules(Point, Point, GameLocation, int, Character)"/>'s
///    O(N^2) <c>PriorityQueue</c> (<c>SortedDictionary</c> + linear <c>Queue.Contains</c> + never-pruned empty keys)
///    and repeated per-tile dictionary/string allocations with a flat-array binary-heap A* + lazy per-<see cref="Map"/>
///    passability/preference cache + location-scoped route memoization.
/// 2. Replaces <see cref="WarpPathfindingCache.PopulateCache"/>'s exponential all-simple-paths DFS across 440 locations
///    with single-source O(V + E) BFS (preserving gender-restricted shortcuts).
/// </summary>
[HarmonyPatch]
internal static class PathfindingOptimizer
{
    private const byte StaticUnknown = 0;
    private const byte StaticPassable = 1;
    private const byte StaticImpassable = 2;
    private const sbyte PrefUnknown = 127;

    private static readonly int[] DirX = { -1, 1, 0, 0 };
    private static readonly int[] DirY = { 0, 0, 1, -1 };

    private sealed class MapScheduleGrid
    {
        public readonly int Width;
        public readonly int Height;
        public readonly Layer? BuildingsLayer;
        public readonly Layer? BackLayer;
        public readonly byte[] StaticState;
        public readonly sbyte[] TerrainPref;

        public MapScheduleGrid(Map map)
        {
            Layer baseLayer = map.Layers[0];
            this.Width = baseLayer.LayerWidth;
            this.Height = baseLayer.LayerHeight;
            this.BuildingsLayer = map.GetLayer("Buildings");
            this.BackLayer = map.GetLayer("Back");
            int total = this.Width * this.Height;
            this.StaticState = new byte[total];
            this.TerrainPref = new sbyte[total];
            Array.Fill(this.TerrainPref, PrefUnknown);
        }
    }

    private sealed class LocationRouteCache
    {
        public Map? LastMap;
        public int LastTotalDays = -1;
        public int LastTfLen;
        public int LastLargeTfCount;
        public int LastWarpsCount;
        public HashSet<long>? WarpTiles;
        public readonly Dictionary<long, Point[]?> Routes = new();
    }

    private sealed class SearchWorkspace
    {
        public int Stamp = 1;
        public int[] ClosedStamp = Array.Empty<int>();
        public int[] OpenStamp = Array.Empty<int>();
        public int[] BestF = Array.Empty<int>();
        public byte[] GCost = Array.Empty<byte>();
        public int[] Parent = Array.Empty<int>();
        public int[] GrandParent = Array.Empty<int>();
        public readonly System.Collections.Generic.PriorityQueue<int, long> OpenHeap = new(1024);

        public void EnsureCapacity(int total)
        {
            if (this.ClosedStamp.Length < total)
            {
                int size = Math.Max(total, this.ClosedStamp.Length * 2);
                this.ClosedStamp = new int[size];
                this.OpenStamp = new int[size];
                this.BestF = new int[size];
                this.GCost = new byte[size];
                this.Parent = new int[size];
                this.GrandParent = new int[size];
                this.Stamp = 1;
            }
            else if (this.Stamp >= int.MaxValue - 2)
            {
                Array.Clear(this.ClosedStamp);
                Array.Clear(this.OpenStamp);
                this.Stamp = 1;
            }
            else
            {
                this.Stamp++;
            }
            this.OpenHeap.Clear();
        }
    }

    private static readonly ConditionalWeakTable<Map, MapScheduleGrid> MapGrids = new();
    private static readonly ConditionalWeakTable<GameLocation, LocationRouteCache> RouteCaches = new();

    [ThreadStatic]
    private static SearchWorkspace? ThreadWorkspace;

    // WarpPathfindingCache private static fields (populated lazily once)
    private static Dictionary<string, List<LocationWarpRoute>>? WarpRoutes;
    private static HashSet<string>? WarpIgnoreNames;
    private static Dictionary<string, string>? WarpOverrideTargets;
    private static Dictionary<string, Gender>? WarpGenderRestrictions;
    private static bool WarpFieldsResolved;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PathFindController), nameof(PathFindController.findPathForNPCSchedules), new[] { typeof(Point), typeof(Point), typeof(GameLocation), typeof(int), typeof(Character) })]
    internal static bool Prefix_FindPathForNPCSchedules(
        Point startPoint,
        Point endPoint,
        GameLocation location,
        int limit,
        Character? npc,
        ref Stack<Point>? __result)
    {
        Map? map = location?.map;
        if (map == null || map.Layers.Count == 0)
            return true;

        __result = FindPathForNPCSchedulesFast(startPoint, endPoint, location!, limit, npc);
        return false;
    }

    internal static Stack<Point>? FindPathForNPCSchedulesFast(
        Point startPoint,
        Point endPoint,
        GameLocation location,
        int limit,
        Character? npc)
    {
        Map map = location.map;
        MapScheduleGrid grid = MapGrids.GetValue(map, static m => new MapScheduleGrid(m));
        int width = grid.Width;
        int height = grid.Height;
        if (width <= 0 || height <= 0)
            return null;

        // Route memoization per location when dynamic obstacles haven't changed (common across 150+ NPCs in Town/RSV/SVE/SBV!).
        // All standard villagers share identical TerrainFeature.isPassable(c) semantics.
        bool canCache = npc == null || npc.GetType() == typeof(NPC);
        LocationRouteCache? locCache = null;
        long routeKey = 0;
        if (limit == 30000)
        {
            locCache = RouteCaches.GetOrCreateValue(location);
            int totalDays = Game1.Date?.TotalDays ?? -1;
            int tfLen = location.terrainFeatures.Length;
            int ltfCount = location.largeTerrainFeatures.Count;
            int warpCount = location.warps.Count;
            if (!ReferenceEquals(locCache.LastMap, map)
                || locCache.LastTotalDays != totalDays
                || locCache.LastTfLen != tfLen
                || locCache.LastLargeTfCount != ltfCount
                || locCache.LastWarpsCount != warpCount)
            {
                locCache.LastMap = map;
                locCache.LastTotalDays = totalDays;
                locCache.LastTfLen = tfLen;
                locCache.LastLargeTfCount = ltfCount;
                locCache.LastWarpsCount = warpCount;
                locCache.Routes.Clear();
                locCache.WarpTiles = BuildWarpTileSet(location);
            }

            if (canCache)
            {
                routeKey = PackRouteKey(startPoint, endPoint);
                if (locCache.Routes.TryGetValue(routeKey, out Point[]? cachedPath))
                    return cachedPath != null ? ClonePathToStack(cachedPath) : null;
            }
        }

        HashSet<long>? warpTiles = locCache?.WarpTiles ?? BuildWarpTileSet(location);
        bool hasTf = location.terrainFeatures.Length > 0;
        bool hasLtf = location.largeTerrainFeatures.Count > 0;

        int total = width * height;
        SearchWorkspace ws = ThreadWorkspace ??= new SearchWorkspace();
        ws.EnsureCapacity(total);

        int stamp = ws.Stamp;
        int[] closedStamp = ws.ClosedStamp;
        int[] openStamp = ws.OpenStamp;
        int[] bestF = ws.BestF;
        byte[] gCost = ws.GCost;
        int[] parent = ws.Parent;
        int[] grandParent = ws.GrandParent;
        var openHeap = ws.OpenHeap;

        int startX = startPoint.X;
        int startY = startPoint.Y;
        int endX = endPoint.X;
        int endY = endPoint.Y;

        if ((uint)startX >= (uint)width || (uint)startY >= (uint)height)
            return null;

        int startIdx = startY * width + startX;
        int startF = Math.Abs(endX - startX) + Math.Abs(endY - startY);
        int seq = 0;

        openStamp[startIdx] = stamp;
        bestF[startIdx] = startF;
        gCost[startIdx] = 0;
        parent[startIdx] = -1;
        grandParent[startIdx] = startIdx;
        openHeap.Enqueue(startIdx, ((long)startF << 32) | (uint)seq++);

        int prevX = startX;
        int prevY = startY;
        int iterations = 0;

        while (openHeap.Count > 0)
        {
            int curIdx = openHeap.Dequeue();
            if (closedStamp[curIdx] == stamp)
                continue;

            int cx = curIdx % width;
            int cy = curIdx / width;

            if (cx == endX && cy == endY)
            {
                Point[] pathArr = ReconstructArray(curIdx, width, parent);
                if (canCache && locCache != null && locCache.Routes.Count < 4096)
                    locCache.Routes[routeKey] = pathArr;
                return ClonePathToStack(pathArr);
            }

            closedStamp[curIdx] = stamp;
            byte nextG = (byte)(gCost[curIdx] + 1);

            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DirX[d];
                int ny = cy + DirY[d];

                bool isEnd = (nx == endX && ny == endY);
                if (!isEnd)
                {
                    if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                        continue;

                    int nIdx = ny * width + nx;
                    if (closedStamp[nIdx] == stamp)
                        continue;

                    if (IsImpassableFast(location, grid, warpTiles, hasTf, hasLtf, nx, ny, nIdx, npc))
                        continue;

                    sbyte pref = GetTerrainPrefFast(location, grid, nx, ny, nIdx);
                    int turnBonus = ((nx == cx && nx == prevX) || (ny == cy && ny == prevY)) ? -2 : 0;
                    int f = nextG + pref + Math.Abs(endX - nx) + Math.Abs(endY - ny) + turnBonus;

                    if (openStamp[nIdx] == stamp && bestF[nIdx] <= f)
                        continue;

                    openStamp[nIdx] = stamp;
                    bestF[nIdx] = f;
                    gCost[nIdx] = nextG;
                    parent[nIdx] = curIdx;
                    openHeap.Enqueue(nIdx, ((long)f << 32) | (uint)seq++);
                }
                else
                {
                    // End tile can be slightly outside passability checks (e.g. warp edge or bed/chair tile)
                    if ((uint)nx < (uint)width && (uint)ny < (uint)height)
                    {
                        int nIdx = ny * width + nx;
                        if (closedStamp[nIdx] == stamp)
                            continue;
                        sbyte pref = GetTerrainPrefFast(location, grid, nx, ny, nIdx);
                        int turnBonus = ((nx == cx && nx == prevX) || (ny == cy && ny == prevY)) ? -2 : 0;
                        int f = nextG + pref + turnBonus;
                        if (openStamp[nIdx] == stamp && bestF[nIdx] <= f)
                            continue;
                        openStamp[nIdx] = stamp;
                        bestF[nIdx] = f;
                        gCost[nIdx] = nextG;
                        parent[nIdx] = curIdx;
                        openHeap.Enqueue(nIdx, ((long)f << 32) | (uint)seq++);
                    }
                    else
                    {
                        // Out-of-bounds exact endpoint: reconstruct immediately with endpoint appended
                        Point[] baseArr = ReconstructArray(curIdx, width, parent);
                        var withEnd = new Point[baseArr.Length + 1];
                        Array.Copy(baseArr, withEnd, baseArr.Length);
                        withEnd[baseArr.Length] = endPoint;
                        if (canCache && locCache != null && locCache.Routes.Count < 4096)
                            locCache.Routes[routeKey] = withEnd;
                        return ClonePathToStack(withEnd);
                    }
                }
            }

            prevX = cx;
            prevY = cy;
            if (++iterations >= limit)
                break;
        }

        if (canCache && locCache != null && locCache.Routes.Count < 4096)
            locCache.Routes[routeKey] = null;
        return null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long PackRouteKey(Point a, Point b)
        => ((long)(ushort)a.X << 48) | ((long)(ushort)a.Y << 32) | ((long)(ushort)b.X << 16) | (ushort)b.Y;

    private static HashSet<long>? BuildWarpTileSet(GameLocation location)
    {
        int count = location.warps.Count;
        if (count == 0)
            return null;
        var set = new HashSet<long>(count);
        for (int i = 0; i < count; i++)
        {
            Warp w = location.warps[i];
            set.Add(((long)w.X << 32) | (uint)w.Y);
        }
        return set;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsImpassableFast(
        GameLocation loc,
        MapScheduleGrid grid,
        HashSet<long>? warpTiles,
        bool hasTf,
        bool hasLtf,
        int x,
        int y,
        int idx,
        Character? npc)
    {
        byte state = grid.StaticState[idx];
        if (state == StaticUnknown)
        {
            state = ComputeStaticPassability(loc, grid, x, y);
            grid.StaticState[idx] = state;
        }

        if (state == StaticImpassable)
            return true;

        if (warpTiles != null && warpTiles.Contains(((long)x << 32) | (uint)y))
            return true;

        if (hasTf)
        {
            TerrainFeature? tf = loc.terrainFeatures.GetValueOrDefault(new Vector2(x, y));
            if (tf != null && !tf.isPassable(npc))
                return true;
        }

        if (hasLtf)
        {
            LargeTerrainFeature? ltf = loc.getLargeTerrainFeatureAt(x, y);
            if (ltf != null && !ltf.isPassable(npc))
                return true;
        }

        return false;
    }

    private static byte ComputeStaticPassability(GameLocation loc, MapScheduleGrid grid, int x, int y)
    {
        Tile? bTile = grid.BuildingsLayer?.Tiles[x, y];
        if (bTile != null && bTile.TileIndex != -1)
        {
            string? action = null;
            if (!bTile.TileIndexProperties.TryGetValue("Action", out var prop)
                && !(FastMapCache.TryGetNonEmptyProperties(bTile, out var tileProps) && tileProps!.TryGetValue("Action", out prop)))
                action = null;
            else
                action = prop;

            if (action != null)
            {
                if (action.StartsWith("LockedDoorWarp", StringComparison.Ordinal))
                    return StaticImpassable;
                if (!action.Contains("Door", StringComparison.Ordinal) && !action.Contains("Passable", StringComparison.Ordinal))
                    return StaticImpassable;
            }
            else if (loc.doesTileHaveProperty(x, y, "Passable", "Buildings") == null
                && loc.doesTileHaveProperty(x, y, "NPCPassable", "Buildings") == null)
            {
                return StaticImpassable;
            }
        }

        if (loc.doesTileHaveProperty(x, y, "NoPath", "Back") != null)
            return StaticImpassable;

        return StaticPassable;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static sbyte GetTerrainPrefFast(GameLocation loc, MapScheduleGrid grid, int x, int y, int idx)
    {
        sbyte cached = grid.TerrainPref[idx];
        if (cached != PrefUnknown)
            return cached;

        string? type = loc.doesTileHaveProperty(x, y, "Type", "Back");
        sbyte pref = 0;
        if (type != null)
        {
            if (type.Equals("stone", StringComparison.OrdinalIgnoreCase)) pref = -7;
            else if (type.Equals("wood", StringComparison.OrdinalIgnoreCase)) pref = -4;
            else if (type.Equals("dirt", StringComparison.OrdinalIgnoreCase)) pref = -2;
            else if (type.Equals("grass", StringComparison.OrdinalIgnoreCase)) pref = -1;
        }

        grid.TerrainPref[idx] = pref;
        return pref;
    }

    private static Point[] ReconstructArray(int endIdx, int width, int[] parent)
    {
        int len = 0;
        for (int cur = endIdx; cur >= 0; cur = parent[cur])
            len++;

        var arr = new Point[len];
        int write = len - 1;
        for (int cur = endIdx; cur >= 0; cur = parent[cur])
            arr[write--] = new Point(cur % width, cur / width);
        return arr;
    }

    private static Stack<Point> ClonePathToStack(Point[] pathFromStartToEnd)
    {
        // reconstructPath pushes end first, start last -> Pop() yields start, ..., end
        var stack = new Stack<Point>(pathFromStartToEnd.Length);
        for (int i = pathFromStartToEnd.Length - 1; i >= 0; i--)
            stack.Push(pathFromStartToEnd[i]);
        return stack;
    }

    // =========================================================================
    // WarpPathfindingCache.PopulateCache() — O(V + E) BFS replacing exponential DFS
    // =========================================================================
    private static bool EnsureWarpFieldsResolved()
    {
        if (WarpFieldsResolved)
            return WarpRoutes != null && WarpIgnoreNames != null && WarpOverrideTargets != null && WarpGenderRestrictions != null;

        WarpFieldsResolved = true;
        const BindingFlags SF = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        Type t = typeof(WarpPathfindingCache);
        WarpRoutes = t.GetField("Routes", SF)?.GetValue(null) as Dictionary<string, List<LocationWarpRoute>>;
        WarpIgnoreNames = t.GetField("IgnoreLocationNames", SF)?.GetValue(null) as HashSet<string>;
        WarpOverrideTargets = t.GetField("OverrideTargetNames", SF)?.GetValue(null) as Dictionary<string, string>;
        WarpGenderRestrictions = t.GetField("GenderRestrictions", SF)?.GetValue(null) as Dictionary<string, Gender>;
        return WarpRoutes != null && WarpIgnoreNames != null && WarpOverrideTargets != null && WarpGenderRestrictions != null;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WarpPathfindingCache), nameof(WarpPathfindingCache.PopulateCache))]
    internal static bool Prefix_WarpPathfindingCache_PopulateCache()
    {
        if (!EnsureWarpFieldsResolved())
            return true;

        var routes = WarpRoutes!;
        var ignoreNames = WarpIgnoreNames!;
        var overrideTargets = WarpOverrideTargets!;
        var genderRestrictions = WarpGenderRestrictions!;

        int maxPlayers = Game1.netWorldState?.Value?.HighestPlayerLimit ?? 1;
        for (int i = 2; i <= maxPlayers; i++)
            ignoreNames.Add("Cellar" + i);

        routes.Clear();

        // Build adjacency table once in O(V + E) so BFS never calls Game1.getLocationFromName() inside loops!
        var locations = Game1.locations;
        var locByName = new Dictionary<string, GameLocation>(locations.Count, StringComparer.Ordinal);
        for (int i = 0; i < locations.Count; i++)
        {
            GameLocation loc = locations[i];
            if (loc == null) continue;
            string name = loc.NameOrUniqueName;
            if (!string.IsNullOrEmpty(name))
                locByName.TryAdd(name, loc);
            if (!string.IsNullOrEmpty(loc.Name))
                locByName.TryAdd(loc.Name, loc);
        }

        var adj = new Dictionary<string, List<string>>(locations.Count, StringComparer.Ordinal);
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        var seenTargets = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < locations.Count; i++)
        {
            GameLocation loc = locations[i];
            if (loc == null) continue;
            string locName = loc.Name;
            if (string.IsNullOrEmpty(locName) || ignoreNames.Contains(loc.NameOrUniqueName) || loc.ShouldExcludeFromNpcPathfinding())
            {
                if (!string.IsNullOrEmpty(locName))
                    excluded.Add(locName);
                continue;
            }

            seenTargets.Clear();
            seenTargets.Add(locName);
            var neighbors = new List<string>(loc.warps.Count + loc.doors.Length);

            foreach (Warp warp in loc.warps)
                TryAddNeighbor(warp.TargetName, seenTargets, ignoreNames, overrideTargets, locByName, neighbors);

            if (loc.doors.Length > 0)
            {
                foreach (string doorTarget in loc.doors.Values)
                    TryAddNeighbor(doorTarget, seenTargets, ignoreNames, overrideTargets, locByName, neighbors);
            }

            adj[locName] = neighbors;
        }

        // Single-source BFS from each valid start location, tracking shortest path per (dest, genderRestriction)
        var queue = new Queue<(string Name, Gender? Gender, int ParentIdx)>(256);
        var nodes = new List<(string Name, Gender? Gender, int ParentIdx)>(256);
        var visited = new HashSet<(string Name, Gender? Gender)>(256);

        for (int i = 0; i < locations.Count; i++)
        {
            GameLocation startLoc = locations[i];
            if (startLoc == null || ignoreNames.Contains(startLoc.NameOrUniqueName))
                continue;

            string startName = startLoc.Name;
            if (string.IsNullOrEmpty(startName) || excluded.Contains(startName) || !adj.ContainsKey(startName))
                continue;

            Gender? startGender = genderRestrictions.TryGetValue(startName, out Gender g0) ? g0 : null;
            queue.Clear();
            nodes.Clear();
            visited.Clear();

            nodes.Add((startName, startGender, -1));
            visited.Add((startName, startGender));
            queue.Enqueue((startName, startGender, 0));

            while (queue.Count > 0)
            {
                var (curName, curGender, curNodeIdx) = queue.Dequeue();
                if (!adj.TryGetValue(curName, out var neighbors))
                    continue;

                for (int n = 0; n < neighbors.Count; n++)
                {
                    string nextName = neighbors[n];
                    if (excluded.Contains(nextName))
                        continue;

                    Gender? nextGender = curGender;
                    if (genderRestrictions.TryGetValue(nextName, out Gender reqGender))
                    {
                        if (nextGender.HasValue && nextGender.Value != reqGender)
                            continue;
                        nextGender = reqGender;
                    }

                    // If we already reached nextName unrestricted (null gender), no gender-restricted route can be better
                    if (nextGender.HasValue && visited.Contains((nextName, null)))
                        continue;

                    if (!visited.Add((nextName, nextGender)))
                        continue;

                    int nextNodeIdx = nodes.Count;
                    nodes.Add((nextName, nextGender, curNodeIdx));
                    queue.Enqueue((nextName, nextGender, nextNodeIdx));

                    // Reconstruct shortest route startName -> ... -> nextName and add to Routes[startName]
                    AddBfsRoute(routes, startName, nextNodeIdx, nodes, nextGender);
                }
            }
        }

        return false;
    }

    private static void TryAddNeighbor(
        string? rawTarget,
        HashSet<string> seenTargets,
        HashSet<string> ignoreNames,
        Dictionary<string, string> overrideTargets,
        Dictionary<string, GameLocation> locByName,
        List<string> neighbors)
    {
        if (string.IsNullOrEmpty(rawTarget))
            return;
        if (overrideTargets.TryGetValue(rawTarget, out string? mapped))
            rawTarget = mapped;
        if (!seenTargets.Add(rawTarget) || ignoreNames.Contains(rawTarget))
            return;
        if (MineShaft.IsGeneratedLevel(rawTarget) || VolcanoDungeon.IsGeneratedLevel(rawTarget))
            return;
        if (!locByName.TryGetValue(rawTarget, out GameLocation? targetLoc) || targetLoc.ShouldExcludeFromNpcPathfinding())
            return;
        if (!string.IsNullOrEmpty(targetLoc.Name))
            neighbors.Add(targetLoc.Name);
    }

    private static void AddBfsRoute(
        Dictionary<string, List<LocationWarpRoute>> routes,
        string startName,
        int endNodeIdx,
        List<(string Name, Gender? Gender, int ParentIdx)> nodes,
        Gender? onlyGender)
    {
        int len = 0;
        for (int idx = endNodeIdx; idx >= 0; idx = nodes[idx].ParentIdx)
            len++;
        if (len < 2)
            return;

        var path = new string[len];
        int w = len - 1;
        for (int idx = endNodeIdx; idx >= 0; idx = nodes[idx].ParentIdx)
            path[w--] = nodes[idx].Name;

        if (!routes.TryGetValue(startName, out var list))
            routes[startName] = list = new List<LocationWarpRoute>();

        list.Add(new LocationWarpRoute(path, onlyGender));
    }
}
