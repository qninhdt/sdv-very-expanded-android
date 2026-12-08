using System.Collections.Generic;
using StardewModdingAPI.Framework.StateTracking.Comparers;
using StardewValley;

namespace StardewModdingAPI.Framework.StateTracking.Snapshots;

/// <summary>A frozen snapshot of the tracked game locations.</summary>
internal class WorldLocationsSnapshot
{
    /*********
    ** Fields
    *********/
    /// <summary>A map of tracked locations.</summary>
    private readonly Dictionary<GameLocation, LocationSnapshot> LocationsDict = new(new ObjectReferenceComparer<GameLocation>());

    /// <summary>Snapshots that had changes on the current tick (typically 0–2 instead of 440).</summary>
    private readonly List<LocationSnapshot> ActiveSnapshots = [];

    /// <summary>The pooled list instance for <see cref="GetMissingLocations"/>.</summary>
    private static readonly List<GameLocation> PooledMissingLocations = [];


    /*********
    ** Accessors
    *********/
    /// <summary>Tracks changes to the location list.</summary>
    public SnapshotListDiff<GameLocation> LocationList { get; } = new();

    /// <summary>The tracked locations.</summary>
    public IEnumerable<LocationSnapshot> Locations => this.LocationsDict.Values;

    /// <summary>The locations that had at least one change this tick.</summary>
    public IReadOnlyList<LocationSnapshot> ChangedLocations => this.ActiveSnapshots;


    /*********
    ** Public methods
    *********/
    /// <summary>Update the tracked values.</summary>
    /// <param name="watcher">The watcher to snapshot.</param>
    public void Update(WorldLocationsTracker watcher)
    {
        // update location list
        this.LocationList.Update(watcher.IsLocationListChanged, watcher.Removed, watcher.Added);

        // remove missing locations ONLY when locations were actually removed/changed
        if (watcher.IsLocationListChanged && this.LocationsDict.Count > 0)
        {
            foreach (GameLocation key in this.GetMissingLocations(watcher))
                this.LocationsDict.Remove(key);
        }

        // clear stale changes from the 0–2 locations that changed on the previous tick
        for (int i = 0; i < this.ActiveSnapshots.Count; i++)
            this.ActiveSnapshots[i].ClearChanges();
        this.ActiveSnapshots.Clear();

        // update ONLY dirty locations (or all locations with chests if chest tracking is active)
        bool trackChests = watcher.IsChestTrackingEnabled;
        if (trackChests)
        {
            foreach (LocationTracker locationWatcher in watcher.Locations)
            {
                if (!locationWatcher.IsChanged && locationWatcher.ChestWatchers.Count == 0)
                    continue;

                if (!this.LocationsDict.TryGetValue(locationWatcher.Location, out LocationSnapshot? snapshot))
                    this.LocationsDict[locationWatcher.Location] = snapshot = new LocationSnapshot(locationWatcher.Location);

                snapshot.Update(locationWatcher, trackChests: true);
                this.ActiveSnapshots.Add(snapshot);
            }
        }
        else if (watcher.DirtyLocationTrackers.Count > 0)
        {
            foreach (LocationTracker locationWatcher in watcher.DirtyLocationTrackers)
            {
                if (!this.LocationsDict.TryGetValue(locationWatcher.Location, out LocationSnapshot? snapshot))
                    this.LocationsDict[locationWatcher.Location] = snapshot = new LocationSnapshot(locationWatcher.Location);

                snapshot.Update(locationWatcher, trackChests: false);
                this.ActiveSnapshots.Add(snapshot);
            }
        }
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Get the watched locations which no longer exist in the world, if any.</summary>
    /// <param name="watcher">The location list tracker.</param>
    private List<GameLocation> GetMissingLocations(WorldLocationsTracker watcher)
    {
        List<GameLocation> list = WorldLocationsSnapshot.PooledMissingLocations;
        if (list.Count > 0)
            list.Clear();

        foreach (GameLocation location in this.LocationsDict.Keys)
        {
            if (!watcher.HasLocationTracker(location))
                list.Add(location);
        }

        return list;
    }
}
