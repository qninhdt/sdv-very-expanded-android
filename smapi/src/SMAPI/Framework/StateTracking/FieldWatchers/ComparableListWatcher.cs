using System.Collections.Generic;

namespace StardewModdingAPI.Framework.StateTracking.FieldWatchers;

/// <summary>A watcher which detects changes to a collection of values using a specified <see cref="IEqualityComparer{T}"/> instance.</summary>
/// <typeparam name="TValue">The value type within the collection.</typeparam>
internal class ComparableListWatcher<TValue> : BaseDisposableWatcher, ICollectionWatcher<TValue>
{
    /*********
    ** Fields
    *********/
    /// <summary>The collection to watch.</summary>
    private readonly ICollection<TValue> CurrentValues;

    /// <summary>Cached list view when <see cref="CurrentValues"/> implements <see cref="IList{T}"/> for O(N) zero-allocation change detection.</summary>
    private readonly IList<TValue>? CurrentList;

    /// <summary>The equality comparer used to compare values.</summary>
    private readonly IEqualityComparer<TValue> Comparer;

    /// <summary>Ordered snapshot of values from the previous update (used for zero-alloc fast-path check).</summary>
    private readonly List<TValue> LastList = [];

    /// <summary>The values during the previous update.</summary>
    private HashSet<TValue> LastValues;

    /// <summary>Reusable scratch set for ping-pong diffing when the collection actually changes.</summary>
    private HashSet<TValue> ScratchValues;

    /// <summary>The pairs added since the last reset.</summary>
    private readonly List<TValue> AddedImpl = [];

    /// <summary>The pairs removed since the last reset.</summary>
    private readonly List<TValue> RemovedImpl = [];


    /*********
    ** Accessors
    *********/
    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public bool IsChanged => this.AddedImpl.Count > 0 || this.RemovedImpl.Count > 0;

    /// <inheritdoc />
    public IEnumerable<TValue> Added => this.AddedImpl;

    /// <inheritdoc />
    public IEnumerable<TValue> Removed => this.RemovedImpl;


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="name">A name which identifies what the watcher is watching, used for troubleshooting.</param>
    /// <param name="values">The collection to watch.</param>
    /// <param name="comparer">The equality comparer which indicates whether two values are the same.</param>
    public ComparableListWatcher(string name, ICollection<TValue> values, IEqualityComparer<TValue> comparer)
    {
        this.Name = name;
        this.CurrentValues = values;
        this.CurrentList = values as IList<TValue>;
        this.Comparer = comparer;
        this.LastValues = new HashSet<TValue>(comparer);
        this.ScratchValues = new HashSet<TValue>(comparer);
    }

    /// <inheritdoc />
    public void Update()
    {
        this.AssertNotDisposed();

        // optimize for zero items
        int currentCount = this.CurrentValues.Count;
        if (currentCount == 0)
        {
            if (this.LastValues.Count > 0)
            {
                foreach (TValue value in this.LastValues)
                    this.RemovedImpl.Add(value);
                this.LastValues.Clear();
                this.LastList.Clear();
            }
            return;
        }

        // fast path: zero-allocation linear comparison when watching an IList<T> (e.g. Game1.locations on Android)
        if (this.CurrentList != null)
        {
            if (currentCount == this.LastList.Count)
            {
                bool identical = true;
                for (int i = 0; i < currentCount; i++)
                {
                    if (!this.Comparer.Equals(this.CurrentList[i], this.LastList[i]))
                    {
                        identical = false;
                        break;
                    }
                }

                if (identical)
                    return;
            }

            // collection changed — diff with reusable HashSet (no LINQ, no HashSet realloc)
            HashSet<TValue> curValues = this.ScratchValues;
            curValues.Clear();
            this.LastList.Clear();
            if (this.LastList.Capacity < currentCount)
                this.LastList.Capacity = currentCount;

            for (int i = 0; i < currentCount; i++)
            {
                TValue item = this.CurrentList[i];
                this.LastList.Add(item);
                curValues.Add(item);
            }

            foreach (TValue value in this.LastValues)
            {
                if (!curValues.Contains(value))
                    this.RemovedImpl.Add(value);
            }
            foreach (TValue value in curValues)
            {
                if (!this.LastValues.Contains(value))
                    this.AddedImpl.Add(value);
            }

            // swap sets
            this.ScratchValues = this.LastValues;
            this.LastValues = curValues;
            return;
        }

        // general ICollection<T> fallback using reusable scratch set
        HashSet<TValue> nextValues = this.ScratchValues;
        nextValues.Clear();
        foreach (TValue item in this.CurrentValues)
            nextValues.Add(item);

        foreach (TValue value in this.LastValues)
        {
            if (!nextValues.Contains(value))
                this.RemovedImpl.Add(value);
        }
        foreach (TValue value in nextValues)
        {
            if (!this.LastValues.Contains(value))
                this.AddedImpl.Add(value);
        }

        this.ScratchValues = this.LastValues;
        this.LastValues = nextValues;
    }

    /// <inheritdoc />
    public void Reset()
    {
        this.AssertNotDisposed();

        this.AddedImpl.Clear();
        this.RemovedImpl.Clear();
    }
}
