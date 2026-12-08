using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StardewModdingAPI.Framework.StateTracking.FieldWatchers;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace StardewModdingAPI.Framework.StateTracking;

/// <summary>Tracks changes to a location's data.</summary>
internal class LocationTracker : IWatcher
{
    /*********
    ** Fields
    *********/
    /// <summary>The underlying watchers.</summary>
    private readonly List<IWatcher> Watchers = [];

    /// <summary>Whether chest inventory tracking has been initialized for this location.</summary>
    private bool ChestTrackingInitialized;


    /*********
    ** Accessors
    *********/
    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public bool IsChanged
    {
        get
        {
            for (int i = 0; i < this.Watchers.Count; i++)
            {
                if (this.Watchers[i].IsChanged)
                    return true;
            }
            return false;
        }
    }

    /// <summary>The tracked location.</summary>
    public GameLocation Location { get; }

    /// <summary>Tracks added or removed buildings.</summary>
    public ICollectionWatcher<Building> BuildingsWatcher { get; }

    /// <summary>Tracks added or removed debris.</summary>
    public ICollectionWatcher<Debris> DebrisWatcher { get; }

    /// <summary>Tracks added or removed large terrain features.</summary>
    public ICollectionWatcher<LargeTerrainFeature> LargeTerrainFeaturesWatcher { get; }

    /// <summary>Tracks added or removed NPCs.</summary>
    public ICollectionWatcher<NPC> NpcsWatcher { get; }

    /// <summary>Tracks added or removed objects.</summary>
    public IDictionaryWatcher<Vector2, SObject> ObjectsWatcher { get; }

    /// <summary>Tracks added or removed terrain features.</summary>
    public IDictionaryWatcher<Vector2, TerrainFeature> TerrainFeaturesWatcher { get; }

    /// <summary>Tracks added or removed furniture.</summary>
    public ICollectionWatcher<Furniture> FurnitureWatcher { get; }

    /// <summary>Tracks items added or removed to chests.</summary>
    public IDictionary<Vector2, ChestTracker> ChestWatchers { get; } = new Dictionary<Vector2, ChestTracker>();


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="location">The location to track.</param>
    /// <param name="onDirty">Optional callback invoked whenever any watched Netcode collection in this location changes.</param>
    /// <param name="trackChests">Whether to track chest inventories immediately.</param>
    public LocationTracker(GameLocation location, Action<LocationTracker>? onDirty = null, bool trackChests = false)
    {
        this.Name = $"Locations.{location.NameOrUniqueName}";
        this.Location = location;

        Action? markDirty = onDirty != null ? () => onDirty(this) : null;

        // init watchers (all 7 are 100% event-driven via Netcode OnValueAdded/OnValueRemoved)
        this.BuildingsWatcher = WatcherFactory.ForNetCollection($"{this.Name}.{nameof(location.buildings)}", location.buildings, markDirty);
        this.DebrisWatcher = WatcherFactory.ForNetCollection($"{this.Name}.{nameof(location.debris)}", location.debris, markDirty);
        this.LargeTerrainFeaturesWatcher = WatcherFactory.ForNetCollection($"{this.Name}.{nameof(location.largeTerrainFeatures)}", location.largeTerrainFeatures, markDirty);
        this.NpcsWatcher = WatcherFactory.ForNetCollection($"{this.Name}.{nameof(location.characters)}", location.characters, markDirty);
        this.ObjectsWatcher = WatcherFactory.ForNetDictionary($"{this.Name}.{nameof(location.netObjects)}", location.netObjects, markDirty);
        this.TerrainFeaturesWatcher = WatcherFactory.ForNetDictionary($"{this.Name}.{nameof(location.terrainFeatures)}", location.terrainFeatures, markDirty);
        this.FurnitureWatcher = WatcherFactory.ForNetCollection($"{this.Name}.{nameof(location.furniture)}", location.furniture, markDirty);

        this.Watchers.AddRange([
            this.BuildingsWatcher,
            this.DebrisWatcher,
            this.LargeTerrainFeaturesWatcher,
            this.NpcsWatcher,
            this.ObjectsWatcher,
            this.TerrainFeaturesWatcher,
            this.FurnitureWatcher
        ]);

        if (trackChests)
            this.EnableChestTracking();
    }

    /// <summary>Lazily initialize chest trackers for existing chests in this location.</summary>
    public void EnableChestTracking()
    {
        if (this.ChestTrackingInitialized)
            return;

        this.ChestTrackingInitialized = true;
        this.UpdateChestWatcherList(added: this.Location.Objects.Pairs, removed: Array.Empty<KeyValuePair<Vector2, SObject>>());
    }

    /// <inheritdoc />
    public void Update()
    {
        this.Update(trackChests: this.ChestTrackingInitialized);
    }

    /// <summary>Update this location's watchers.</summary>
    /// <param name="trackChests">Whether chest inventory tracking is active.</param>
    public void Update(bool trackChests)
    {
        if (trackChests)
        {
            if (!this.ChestTrackingInitialized)
                this.EnableChestTracking();

            if (this.ObjectsWatcher.IsChanged)
                this.UpdateChestWatcherList(added: this.ObjectsWatcher.Added, removed: this.ObjectsWatcher.Removed);

            foreach (var watcher in this.ChestWatchers)
                watcher.Value.Update();
        }
    }

    /// <inheritdoc />
    public void Reset()
    {
        for (int i = 0; i < this.Watchers.Count; i++)
            this.Watchers[i].Reset();

        if (this.ChestWatchers.Count > 0)
        {
            foreach (var watcher in this.ChestWatchers)
                watcher.Value.Reset();
        }
    }

    /// <summary>Reset only chest trackers when the location itself had no other changes.</summary>
    public void ResetChestsOnly()
    {
        foreach (var watcher in this.ChestWatchers)
            watcher.Value.Reset();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        for (int i = 0; i < this.Watchers.Count; i++)
            this.Watchers[i].Dispose();

        foreach (var watcher in this.ChestWatchers.Values)
            watcher.Dispose();
        this.ChestWatchers.Clear();
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Update the watcher list for added or removed chests.</summary>
    /// <param name="added">The objects added to the location.</param>
    /// <param name="removed">The objects removed from the location.</param>
    private void UpdateChestWatcherList(IEnumerable<KeyValuePair<Vector2, SObject>> added, IEnumerable<KeyValuePair<Vector2, SObject>> removed)
    {
        // remove unused watchers
        foreach ((Vector2 tile, SObject? obj) in removed)
        {
            if (obj is Chest && this.ChestWatchers.TryGetValue(tile, out ChestTracker? watcher))
            {
                watcher.Dispose();
                this.ChestWatchers.Remove(tile);
            }
        }

        // add new watchers
        foreach ((Vector2 tile, SObject? obj) in added)
        {
            if (obj is Chest chest && !this.ChestWatchers.ContainsKey(tile))
                this.ChestWatchers.Add(tile, new ChestTracker($"{this.Name}.chest({tile})", chest));
        }
    }
}
