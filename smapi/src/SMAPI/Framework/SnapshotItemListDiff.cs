using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using StardewModdingAPI.Events;
using StardewValley;

namespace StardewModdingAPI.Framework;

/// <summary>A snapshot of a tracked item list.</summary>
internal class SnapshotItemListDiff
{
    /*********
    ** Accessors
    *********/
    /// <summary>Whether the item list changed.</summary>
    public bool IsChanged { get; }

    /// <summary>The removed values.</summary>
    public Item[] Removed { get; }

    /// <summary>The added values.</summary>
    public Item[] Added { get; }

    /// <summary>The items whose stack sizes changed.</summary>
    public ItemStackSizeChange[] QuantityChanged { get; }


    /*********
    ** Public methods
    *********/
    /// <summary>Update the snapshot.</summary>
    /// <param name="added">The added values.</param>
    /// <param name="removed">The removed values.</param>
    /// <param name="sizesChanged">The items whose stack sizes changed.</param>
    public SnapshotItemListDiff(Item[] added, Item[] removed, ItemStackSizeChange[] sizesChanged)
    {
        this.Removed = removed;
        this.Added = added;
        this.QuantityChanged = sizesChanged;

        this.IsChanged = removed.Length > 0 || added.Length > 0 || sizesChanged.Length > 0;
    }

    /// <summary>Get a snapshot diff if anything changed in the given data.</summary>
    /// <param name="added">The added item stacks.</param>
    /// <param name="removed">The removed item stacks.</param>
    /// <param name="stackSizes">The items with their previous stack sizes.</param>
    /// <param name="changes">The inventory changes, or <c>null</c> if nothing changed.</param>
    /// <returns>Returns whether anything changed.</returns>
    public static bool TryGetChanges(ISet<Item> added, ISet<Item> removed, IDictionary<Item, int> stackSizes, [NotNullWhen(true)] out SnapshotItemListDiff? changes)
    {
        // zero-allocation fast-path check before allocating arrays
        int sizeChangedCount = 0;
        if (stackSizes is Dictionary<Item, int> concreteDict)
        {
            foreach (KeyValuePair<Item, int> pair in concreteDict)
            {
                if (pair.Key.Stack != pair.Value)
                    sizeChangedCount++;
            }
        }
        else
        {
            foreach (KeyValuePair<Item, int> pair in stackSizes)
            {
                if (pair.Key.Stack != pair.Value)
                    sizeChangedCount++;
            }
        }

        if (sizeChangedCount == 0 && added.Count == 0 && removed.Count == 0)
        {
            changes = null;
            return false;
        }

        ItemStackSizeChange[] sizesChanged;
        if (sizeChangedCount == 0)
        {
            sizesChanged = Array.Empty<ItemStackSizeChange>();
        }
        else
        {
            sizesChanged = new ItemStackSizeChange[sizeChangedCount];
            int idx = 0;
            foreach (KeyValuePair<Item, int> pair in stackSizes)
            {
                if (pair.Key.Stack != pair.Value)
                    sizesChanged[idx++] = new ItemStackSizeChange(pair.Key, pair.Value, pair.Key.Stack);
            }
        }

        changes = new SnapshotItemListDiff(
            added: added.Count > 0 ? added.ToArray() : Array.Empty<Item>(),
            removed: removed.Count > 0 ? removed.ToArray() : Array.Empty<Item>(),
            sizesChanged: sizesChanged
        );
        return true;
    }
}
