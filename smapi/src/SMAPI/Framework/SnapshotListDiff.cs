using System.Collections.Generic;
using StardewModdingAPI.Framework.StateTracking;

namespace StardewModdingAPI.Framework;

/// <summary>A snapshot of a tracked list.</summary>
/// <typeparam name="T">The tracked list value type.</typeparam>
internal class SnapshotListDiff<T>
{
    /*********
    ** Fields
    *********/
    /// <summary>The removed values.</summary>
    private readonly List<T> RemovedImpl = [];

    /// <summary>The added values.</summary>
    private readonly List<T> AddedImpl = [];


    /*********
    ** Accessors
    *********/
    /// <summary>Whether the value changed since the last update.</summary>
    public bool IsChanged { get; private set; }

    /// <summary>The removed values.</summary>
    public IEnumerable<T> Removed => this.RemovedImpl;

    /// <summary>The added values.</summary>
    public IEnumerable<T> Added => this.AddedImpl;


    /*********
    ** Public methods
    *********/
    /// <summary>Update the snapshot.</summary>
    /// <param name="isChanged">Whether the value changed since the last update.</param>
    /// <param name="removed">The removed values.</param>
    /// <param name="added">The added values.</param>
    public void Update(bool isChanged, IEnumerable<T>? removed, IEnumerable<T>? added)
    {
        if (!isChanged && !this.IsChanged)
            return;

        this.IsChanged = isChanged;

        if (this.RemovedImpl.Count > 0)
            this.RemovedImpl.Clear();
        if (isChanged && removed != null)
            this.RemovedImpl.AddRange(removed);

        if (this.AddedImpl.Count > 0)
            this.AddedImpl.Clear();
        if (isChanged && added != null)
            this.AddedImpl.AddRange(added);
    }

    /// <summary>Reset this snapshot diff to unchanged.</summary>
    public void Clear()
    {
        if (!this.IsChanged)
            return;

        this.IsChanged = false;
        if (this.RemovedImpl.Count > 0)
            this.RemovedImpl.Clear();
        if (this.AddedImpl.Count > 0)
            this.AddedImpl.Clear();
    }

    /// <summary>Update the snapshot.</summary>
    /// <param name="watcher">The value watcher to snapshot.</param>
    public void Update(ICollectionWatcher<T> watcher)
    {
        this.Update(watcher.IsChanged, watcher.Removed, watcher.Added);
    }
}
