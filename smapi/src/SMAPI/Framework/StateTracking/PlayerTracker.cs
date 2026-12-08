using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using StardewModdingAPI.Enums;
using StardewModdingAPI.Framework.StateTracking.Comparers;
using StardewModdingAPI.Framework.StateTracking.FieldWatchers;
using StardewValley;

namespace StardewModdingAPI.Framework.StateTracking;

/// <summary>Tracks changes to a player's data.</summary>
internal class PlayerTracker : IDisposable
{
    /*********
    ** Fields
    *********/
    /// <summary>The player's inventory as of the last reset.</summary>
    private Dictionary<Item, int> PreviousInventory = new(new ObjectReferenceComparer<Item>());

    /// <summary>The player's inventory as of the last update.</summary>
    private Dictionary<Item, int> CurrentInventory = new(new ObjectReferenceComparer<Item>());

    /// <summary>Reusable scratch sets for computing added/removed inventory items.</summary>
    private readonly HashSet<Item> ScratchAdded = new(new ObjectReferenceComparer<Item>());
    private readonly HashSet<Item> ScratchRemoved = new(new ObjectReferenceComparer<Item>());

    /// <summary>Zero-allocation slot snapshot for O(36) fast-path change detection.</summary>
    private Item?[] LastSlots = Array.Empty<Item?>();
    private int[] LastStacks = Array.Empty<int>();
    private int LastSlotCount = -1;
    private bool IsInventoryDirty;

    /// <summary>The player's last valid location.</summary>
    private GameLocation? LastValidLocation;

    /// <summary>The underlying watchers.</summary>
    private readonly List<IWatcher> Watchers = [];


    /*********
    ** Accessors
    *********/
    /// <summary>The player being tracked.</summary>
    public Farmer Player { get; }

    /// <summary>The player's current location.</summary>
    public IValueWatcher<GameLocation?> LocationWatcher { get; }

    /// <summary>Tracks changes to the player's skill levels.</summary>
    public IDictionary<SkillType, IValueWatcher<int>> SkillWatchers { get; }


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="player">The player to track.</param>
    public PlayerTracker(Farmer player)
    {
        // init player data
        this.Player = player;
        this.PopulateInventory(this.CurrentInventory);
        this.PopulateInventory(this.PreviousInventory);
        this.SnapshotSlots();

        // init trackers
        this.LocationWatcher = WatcherFactory.ForReference($"player.{nameof(player.currentLocation)}", this.GetCurrentLocation);
        this.SkillWatchers = new Dictionary<SkillType, IValueWatcher<int>>
        {
            [SkillType.Combat] = WatcherFactory.ForNetValue($"player.{nameof(player.combatLevel)}", player.combatLevel),
            [SkillType.Farming] = WatcherFactory.ForNetValue($"player.{nameof(player.farmingLevel)}", player.farmingLevel),
            [SkillType.Fishing] = WatcherFactory.ForNetValue($"player.{nameof(player.fishingLevel)}", player.fishingLevel),
            [SkillType.Foraging] = WatcherFactory.ForNetValue($"player.{nameof(player.foragingLevel)}", player.foragingLevel),
            [SkillType.Luck] = WatcherFactory.ForNetValue($"player.{nameof(player.luckLevel)}", player.luckLevel),
            [SkillType.Mining] = WatcherFactory.ForNetValue($"player.{nameof(player.miningLevel)}", player.miningLevel)
        };

        // track watchers for convenience
        this.Watchers.Add(this.LocationWatcher);
        this.Watchers.AddRange(this.SkillWatchers.Values);
    }

    /// <summary>Update the current values if needed.</summary>
    public void Update()
    {
        // update valid location
        this.LastValidLocation = this.GetCurrentLocation();

        // update watchers
        for (int i = 0; i < this.Watchers.Count; i++)
            this.Watchers[i].Update();

        // zero-alloc fast check on player inventory slots (36 slots max)
        this.IsInventoryDirty = this.HasSlotsChanged();
        if (this.IsInventoryDirty)
            this.PopulateInventory(this.CurrentInventory);
    }

    /// <summary>Reset all trackers so their current values are the baseline.</summary>
    public void Reset()
    {
        for (int i = 0; i < this.Watchers.Count; i++)
            this.Watchers[i].Reset();

        if (this.IsInventoryDirty)
        {
            this.SnapshotSlots();
            (this.PreviousInventory, this.CurrentInventory) = (this.CurrentInventory, this.PreviousInventory);
            this.IsInventoryDirty = false;
        }
    }

    /// <summary>Get the player's current location, ignoring temporary null values.</summary>
    /// <remarks>The game will set <see cref="Character.currentLocation"/> to null in some cases, e.g. when they're a secondary player in multiplayer and transition to a location that hasn't been synced yet. While that's happening, this returns the player's last valid location instead.</remarks>
    public GameLocation? GetCurrentLocation()
    {
        return this.Player.currentLocation ?? this.LastValidLocation;
    }

    /// <summary>Get the inventory changes since the last update, if anything changed.</summary>
    /// <param name="changes">The inventory changes, or <c>null</c> if nothing changed.</param>
    /// <returns>Returns whether anything changed.</returns>
    public bool TryGetInventoryChanges([NotNullWhen(true)] out SnapshotItemListDiff? changes)
    {
        if (!this.IsInventoryDirty && !this.HasSlotsChanged())
        {
            changes = null;
            return false;
        }

        if (!this.IsInventoryDirty)
        {
            this.IsInventoryDirty = true;
            this.PopulateInventory(this.CurrentInventory);
        }

        HashSet<Item> added = this.ScratchAdded;
        HashSet<Item> removed = this.ScratchRemoved;
        added.Clear();
        removed.Clear();

        foreach (Item item in this.CurrentInventory.Keys)
        {
            if (!this.PreviousInventory.ContainsKey(item))
                added.Add(item);
        }
        foreach (Item item in this.PreviousInventory.Keys)
        {
            if (!this.CurrentInventory.ContainsKey(item))
                removed.Add(item);
        }

        return SnapshotItemListDiff.TryGetChanges(added: added, removed: removed, stackSizes: this.PreviousInventory, out changes);
    }

    /// <summary>Release watchers and resources.</summary>
    public void Dispose()
    {
        this.PreviousInventory.Clear();
        this.CurrentInventory.Clear();
        this.ScratchAdded.Clear();
        this.ScratchRemoved.Clear();

        for (int i = 0; i < this.Watchers.Count; i++)
            this.Watchers[i].Dispose();
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Check whether any inventory slot reference or stack count changed since the last snapshot.</summary>
    private bool HasSlotsChanged()
    {
        var items = this.Player.Items;
        int count = items.Count;
        if (count != this.LastSlotCount)
            return true;

        Item?[] lastSlots = this.LastSlots;
        int[] lastStacks = this.LastStacks;
        for (int i = 0; i < count; i++)
        {
            Item? item = items[i];
            if (!ReferenceEquals(item, lastSlots[i]))
                return true;
            if (item != null && item.Stack != lastStacks[i])
                return true;
        }

        return false;
    }

    /// <summary>Record the current inventory slot references and stack sizes.</summary>
    private void SnapshotSlots()
    {
        var items = this.Player.Items;
        int count = items.Count;
        if (this.LastSlots.Length < count)
        {
            this.LastSlots = new Item?[count];
            this.LastStacks = new int[count];
        }

        for (int i = 0; i < count; i++)
        {
            Item? item = items[i];
            this.LastSlots[i] = item;
            this.LastStacks[i] = item?.Stack ?? 0;
        }
        this.LastSlotCount = count;
    }

    /// <summary>Populate a dictionary with the player's current non-null inventory items and stack sizes.</summary>
    private void PopulateInventory(Dictionary<Item, int> target)
    {
        target.Clear();
        var items = this.Player.Items;
        int count = items.Count;
        for (int i = 0; i < count; i++)
        {
            Item? item = items[i];
            if (item != null)
                target.TryAdd(item, item.Stack);
        }
    }
}
