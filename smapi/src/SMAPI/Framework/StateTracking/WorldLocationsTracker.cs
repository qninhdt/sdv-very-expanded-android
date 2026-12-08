using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using StardewModdingAPI.Framework.StateTracking.Comparers;
using StardewModdingAPI.Framework.StateTracking.FieldWatchers;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;

namespace StardewModdingAPI.Framework.StateTracking;

/// <summary>Detects changes to the game's locations.</summary>
internal class WorldLocationsTracker : IWatcher
{
    /*********
    ** Fields
    *********/
    /// <summary>Tracks changes to the location list.</summary>
    private readonly ICollectionWatcher<GameLocation> LocationListWatcher;

    /// <summary>Tracks changes to the list of active mine locations.</summary>
    private readonly ICollectionWatcher<MineShaft> MineLocationListWatcher;

    /// <summary>Tracks changes to the list of active volcano locations.</summary>
    private readonly ICollectionWatcher<GameLocation> VolcanoLocationListWatcher;

    /// <summary>Returns whether any mod is subscribed to <c>World.ChestInventoryChanged</c>.</summary>
    private readonly Func<bool> HasChestListeners;

    /// <summary>Whether chest inventory tracking has been enabled across all locations.</summary>
    private bool ChestTrackingEnabled;

    /// <summary>A lookup of the tracked locations.</summary>
    private Dictionary<GameLocation, LocationTracker> LocationDict { get; } = new(new ObjectReferenceComparer<GameLocation>());

    /// <summary>The locations that received at least one Netcode add/remove callback since the last reset (event-driven dirty set, typically 0–2 per tick instead of 440).</summary>
    private readonly HashSet<LocationTracker> DirtyLocations = new(new ObjectReferenceComparer<LocationTracker>());

    /// <summary>A lookup of registered buildings and their indoor location.</summary>
    private readonly Dictionary<Building, GameLocation?> BuildingIndoors = new(new ObjectReferenceComparer<Building>());

    /// <summary>The pooled list instance for <see cref="GetLocationsWhoseBuildingsChanged"/>.</summary>
    private static readonly List<LocationTracker> PooledLocationsWithBuildingsChanged = [];


    /*********
    ** Accessors
    *********/
    /// <inheritdoc />
    public string Name => nameof(WorldLocationsTracker);

    /// <summary>Whether locations were added or removed since the last reset.</summary>
    public bool IsLocationListChanged => this.Added.Count > 0 || this.Removed.Count > 0;

    /// <inheritdoc />
    public bool IsChanged => this.IsLocationListChanged || this.DirtyLocations.Count > 0;

    /// <summary>Whether chest inventory tracking is currently enabled.</summary>
    public bool IsChestTrackingEnabled => this.ChestTrackingEnabled;

    /// <summary>The tracked locations.</summary>
    public IEnumerable<LocationTracker> Locations => this.LocationDict.Values;

    /// <summary>The locations modified since the last reset.</summary>
    public IReadOnlyCollection<LocationTracker> DirtyLocationTrackers => this.DirtyLocations;

    /// <summary>The locations added since the last update.</summary>
    public ICollection<GameLocation> Added { get; } = new HashSet<GameLocation>(new ObjectReferenceComparer<GameLocation>());

    /// <summary>The locations removed since the last update.</summary>
    public ICollection<GameLocation> Removed { get; } = new HashSet<GameLocation>(new ObjectReferenceComparer<GameLocation>());


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="locations">The game's list of locations.</param>
    /// <param name="activeMineLocations">The game's list of active mine locations.</param>
    /// <param name="activeVolcanoLocations">The game's list of active volcano locations.</param>
    /// <param name="hasChestListeners">Optional callback returning whether any mod listens to <c>World.ChestInventoryChanged</c>.</param>
#if SMAPI_FOR_ANDROID
    public WorldLocationsTracker(IList<GameLocation> locations, IList<MineShaft> activeMineLocations, IList<VolcanoDungeon> activeVolcanoLocations, Func<bool>? hasChestListeners = null)
#else
    public WorldLocationsTracker(ObservableCollection<GameLocation> locations, IList<MineShaft> activeMineLocations, IList<VolcanoDungeon> activeVolcanoLocations, Func<bool>? hasChestListeners = null)
#endif
    {
        this.HasChestListeners = hasChestListeners ?? (() => true);
#if SMAPI_FOR_ANDROID
        this.LocationListWatcher = WatcherFactory.ForReferenceList($"{this.Name}.{nameof(locations)}", locations);
#else
        this.LocationListWatcher = WatcherFactory.ForObservableCollection($"{this.Name}.{nameof(locations)}", locations);
#endif
        this.MineLocationListWatcher = WatcherFactory.ForReferenceList($"{this.Name}.{nameof(activeMineLocations)}", activeMineLocations);
        this.VolcanoLocationListWatcher = WatcherFactory.ForReferenceList($"{this.Name}.{nameof(activeVolcanoLocations)}", activeVolcanoLocations);
    }

    /// <inheritdoc />
    public void Update()
    {
        // lazily enable chest tracking if a mod subscribes to ChestInventoryChanged
        if (!this.ChestTrackingEnabled && this.HasChestListeners())
        {
            this.ChestTrackingEnabled = true;
            foreach (LocationTracker watcher in this.LocationDict.Values)
                watcher.EnableChestTracking();
        }

        // update top-level location list watchers (O(N) zero-alloc pointer compare when unchanged)
        this.LocationListWatcher.Update();
        this.MineLocationListWatcher.Update();
        this.VolcanoLocationListWatcher.Update();

        // update per-location trackers: ONLY dirty locations (plus chest trackers if any mod listens)
        if (this.ChestTrackingEnabled)
        {
            foreach (LocationTracker watcher in this.LocationDict.Values)
                watcher.Update(trackChests: true);
        }
        // note: when !ChestTrackingEnabled, all 7 per-location watchers are 100% event-driven Netcode callbacks, so no polling needed!

        // detect added/removed locations
        if (this.LocationListWatcher.IsChanged)
        {
            this.Remove(this.LocationListWatcher.Removed);
            this.Add(this.LocationListWatcher.Added);
        }
        if (this.MineLocationListWatcher.IsChanged)
        {
            this.Remove(this.MineLocationListWatcher.Removed);
            this.Add(this.MineLocationListWatcher.Added);
        }
        if (this.VolcanoLocationListWatcher.IsChanged)
        {
            this.Remove(this.VolcanoLocationListWatcher.Removed);
            this.Add(this.VolcanoLocationListWatcher.Added);
        }

        // detect building changed (check ONLY dirty locations, directly on BuildingsWatcher.IsChanged)
        if (this.DirtyLocations.Count > 0)
        {
            List<LocationTracker> buildingChanges = this.GetLocationsWhoseBuildingsChanged();
            for (int i = 0; i < buildingChanges.Count; i++)
            {
                LocationTracker watcher = buildingChanges[i];
                this.Remove(watcher.BuildingsWatcher.Removed);
                this.Add(watcher.BuildingsWatcher.Added);
            }
        }

        // detect building interiors changed (e.g. construction completed; typically ~5-20 buildings total)
        if (this.BuildingIndoors.Count > 0)
        {
            foreach ((Building building, GameLocation? oldIndoors) in this.BuildingIndoors)
            {
                GameLocation? newIndoors = building.indoors.Value;
                if (object.ReferenceEquals(oldIndoors, newIndoors))
                    continue;

                this.Remove(oldIndoors);
                this.Add(newIndoors);

                this.BuildingIndoors[building] = newIndoors;
            }
        }
    }

    /// <summary>Set the current location list as the baseline.</summary>
    public void ResetLocationList()
    {
        if (this.Removed.Count > 0)
            this.Removed.Clear();
        if (this.Added.Count > 0)
            this.Added.Clear();
        this.LocationListWatcher.Reset();
        this.MineLocationListWatcher.Reset();
        this.VolcanoLocationListWatcher.Reset();
    }

    /// <inheritdoc />
    public void Reset()
    {
        this.ResetLocationList();

        if (this.DirtyLocations.Count > 0)
        {
            foreach (LocationTracker watcher in this.DirtyLocations)
                watcher.Reset();
            this.DirtyLocations.Clear();
        }

        if (this.ChestTrackingEnabled)
        {
            foreach (LocationTracker watcher in this.LocationDict.Values)
            {
                if (watcher.ChestWatchers.Count > 0)
                    watcher.ResetChestsOnly();
            }
        }
    }

    /// <summary>Get whether the given location is tracked.</summary>
    /// <param name="location">The location to check.</param>
    public bool HasLocationTracker(GameLocation location)
    {
        return this.LocationDict.ContainsKey(location);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this.LocationListWatcher.Dispose();
        this.MineLocationListWatcher.Dispose();
        this.VolcanoLocationListWatcher.Dispose();
        foreach (LocationTracker watcher in this.LocationDict.Values)
            watcher.Dispose();
        this.DirtyLocations.Clear();
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Mark a location tracker as having changes this tick.</summary>
    private void MarkLocationDirty(LocationTracker tracker)
    {
        this.DirtyLocations.Add(tracker);
    }

    /****
    ** Enumerable wrappers
    ****/
    /// <summary>Add the given buildings.</summary>
    public void Add(IEnumerable<Building> buildings)
    {
        foreach (Building building in buildings)
            this.Add(building);
    }

    /// <summary>Add the given locations.</summary>
    public void Add(IEnumerable<GameLocation> locations)
    {
        foreach (GameLocation location in locations)
            this.Add(location);
    }

    /// <summary>Remove the given buildings.</summary>
    public void Remove(IEnumerable<Building> buildings)
    {
        foreach (Building building in buildings)
            this.Remove(building);
    }

    /// <summary>Remove the given locations.</summary>
    public void Remove(IEnumerable<GameLocation> locations)
    {
        foreach (GameLocation location in locations)
            this.Remove(location);
    }

    /****
    ** Main add/remove logic
    ****/
    /// <summary>Add the given building.</summary>
    public void Add(Building? building)
    {
        if (building == null)
            return;

        GameLocation? indoors = building.indoors.Value;
        this.BuildingIndoors[building] = indoors;
        this.Add(indoors);
    }

    /// <summary>Add the given location.</summary>
    public void Add(GameLocation? location)
    {
        if (location == null)
            return;

        // remove old location if needed
        this.Remove(location);

        // add location
        this.Added.Add(location);
        this.LocationDict[location] = new LocationTracker(location, this.MarkLocationDirty, this.ChestTrackingEnabled);

        // add buildings
        this.Add(location.buildings);
    }

    /// <summary>Remove the given building.</summary>
    public void Remove(Building? building)
    {
        if (building == null)
            return;

        this.BuildingIndoors.Remove(building);
        this.Remove(building.indoors.Value);
    }

    /// <summary>Remove the given location.</summary>
    public void Remove(GameLocation? location)
    {
        if (location == null)
            return;

        if (this.LocationDict.TryGetValue(location, out LocationTracker? watcher))
        {
            // track change
            this.Removed.Add(location);

            // remove
            this.LocationDict.Remove(location);
            this.DirtyLocations.Remove(watcher);
            watcher.Dispose();
            this.Remove(location.buildings);
        }
    }

    /****
    ** Helpers
    ****/
    /// <summary>Get the locations whose building list changed, if any.</summary>
    private List<LocationTracker> GetLocationsWhoseBuildingsChanged()
    {
        List<LocationTracker> list = WorldLocationsTracker.PooledLocationsWithBuildingsChanged;
        if (list.Count > 0)
            list.Clear();

        foreach (LocationTracker watcher in this.DirtyLocations)
        {
            if (watcher.BuildingsWatcher.IsChanged)
                list.Add(watcher);
        }

        return list;
    }
}
