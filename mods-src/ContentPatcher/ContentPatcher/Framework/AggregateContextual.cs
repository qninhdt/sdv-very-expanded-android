using System;
using System.Collections.Generic;
using ContentPatcher.Framework.Tokens;
using Pathoschild.Stardew.Common.Utilities;

namespace ContentPatcher.Framework;

/// <summary>Provides an aggregate wrapper for a collection of contextual values.</summary>
/// <remarks>
/// Optimized for low managed RAM across 23,000+ patches: stores 0 items with zero allocations,
/// 1 item inline without a collection, and small counts in a compact <see cref="List{T}"/>
/// (upgrading to a <see cref="HashSet{T}"/> only if a single aggregate grows beyond 16 items).
/// </remarks>
internal class AggregateContextual : IContextual
{
    /*********
    ** Fields
    *********/
    private const int HashSetThreshold = 16;

    /// <summary>Single tracked value when count == 1 (avoids allocating a collection).</summary>
    private IContextual? SingleValue;

    /// <summary>Tracked values when 2 &lt;= count &lt;= <see cref="HashSetThreshold"/>.</summary>
    private List<IContextual>? SmallList;

    /// <summary>Tracked values when count &gt; <see cref="HashSetThreshold"/>.</summary>
    private HashSet<IContextual>? LargeSet;


    /*********
    ** Accessors
    *********/
    /// <summary>The tracked contextual values.</summary>
    public IEnumerable<IContextual> Values
    {
        get
        {
            if (this.LargeSet != null)
                return this.LargeSet;
            if (this.SmallList != null)
                return this.SmallList;
            if (this.SingleValue != null)
                return [this.SingleValue];
            return [];
        }
    }

    /// <summary>The number of tracked contextual values.</summary>
    public int Count => this.LargeSet?.Count ?? this.SmallList?.Count ?? (this.SingleValue != null ? 1 : 0);

    /// <inheritdoc />
    public bool IsMutable { get; private set; }

    /// <inheritdoc />
    public bool IsReady { get; private set; } = true;

    /// <summary>Get whether the contextuals have ever been updated.</summary>
    public bool WasEverUpdated { get; private set; }


    /*********
    ** Public methods
    *********/
    /// <summary>Add contextual values to the tracker.</summary>
    /// <param name="value">The context value to track. Null values are ignored.</param>
    public AggregateContextual Add(IContextual? value)
    {
        if (value == null)
            return this;

        if (this.LargeSet != null)
        {
            if (!this.LargeSet.Add(value))
                return this;
        }
        else if (this.SmallList != null)
        {
            for (int i = 0; i < this.SmallList.Count; i++)
            {
                if (EqualityComparer<IContextual>.Default.Equals(this.SmallList[i], value))
                    return this;
            }
            if (this.SmallList.Count >= HashSetThreshold)
            {
                this.LargeSet = new HashSet<IContextual>(this.SmallList);
                this.SmallList = null;
                this.LargeSet.Add(value);
            }
            else
            {
                this.SmallList.Add(value);
            }
        }
        else if (this.SingleValue == null)
        {
            this.SingleValue = value;
        }
        else
        {
            if (EqualityComparer<IContextual>.Default.Equals(this.SingleValue, value))
                return this;
            this.SmallList = new List<IContextual>(4) { this.SingleValue, value };
            this.SingleValue = null;
        }

        this.IsMutable = this.IsMutable || value.IsMutable;
        this.IsReady = this.IsReady && value.IsReady;
        return this;
    }

    /// <summary>Add contextual values to the tracker.</summary>
    /// <param name="values">The context values to track. Null values are ignored.</param>
    public AggregateContextual Add(IEnumerable<IContextual?>? values)
    {
        if (values == null)
            return this;

        if (values is IContextual?[] arr)
        {
            for (int i = 0; i < arr.Length; i++)
                this.Add(arr[i]);
        }
        else
        {
            foreach (IContextual? value in values)
                this.Add(value);
        }

        return this;
    }

    /// <summary>Remove contextual values from the tracker.</summary>
    /// <param name="value">The context value to stop tracking. Null values are ignored.</param>
    public AggregateContextual Remove(IContextual? value)
    {
        if (value == null)
            return this;

        bool removed = false;
        if (this.LargeSet != null)
            removed = this.LargeSet.Remove(value);
        else if (this.SmallList != null)
            removed = this.SmallList.Remove(value);
        else if (this.SingleValue != null && EqualityComparer<IContextual>.Default.Equals(this.SingleValue, value))
        {
            this.SingleValue = null;
            removed = true;
        }

        if (removed)
            this.RecalculateFlags();

        return this;
    }

    /// <summary>Remove contextual values from the tracker.</summary>
    /// <param name="values">The context values to stop tracking. Null values are ignored.</param>
    public AggregateContextual Remove(IEnumerable<IContextual?>? values)
    {
        if (values != null)
        {
            foreach (IContextual? value in values)
                this.Remove(value);
        }

        return this;
    }

    /// <inheritdoc />
    bool IContextual.UpdateContext(IContext context)
    {
        return this.UpdateContext(context, update: null, countChange: null);
    }

    /// <summary>Update the instance when the context changes.</summary>
    /// <param name="context">Provides access to contextual tokens.</param>
    /// <param name="update">Matches contextuals to update, or <c>null</c> for all contextuals.</param>
    /// <param name="countChange">Matches contextuals which should be counted as a change for the return value if their state changed, or <c>null</c> for all contextuals.</param>
    /// <returns>Returns whether the instance changed.</returns>
    public bool UpdateContext(IContext context, Func<IContextual, bool>? update = null, Func<IContextual, bool>? countChange = null)
    {
        bool wasReady = this.IsReady;
        this.IsReady = true;
        bool changed = false;

        if (this.LargeSet != null)
        {
            foreach (IContextual contextual in this.LargeSet)
            {
                if (update?.Invoke(contextual) == false)
                    continue;
                if (contextual.UpdateContext(context) && countChange?.Invoke(contextual) != false)
                    changed = true;
                if (!contextual.IsReady)
                {
                    this.IsReady = false;
                    break;
                }
            }
        }
        else if (this.SmallList != null)
        {
            for (int i = 0; i < this.SmallList.Count; i++)
            {
                IContextual contextual = this.SmallList[i];
                if (update?.Invoke(contextual) == false)
                    continue;
                if (contextual.UpdateContext(context) && countChange?.Invoke(contextual) != false)
                    changed = true;
                if (!contextual.IsReady)
                {
                    this.IsReady = false;
                    break;
                }
            }
        }
        else if (this.SingleValue != null)
        {
            IContextual contextual = this.SingleValue;
            if (update?.Invoke(contextual) != false)
            {
                if (contextual.UpdateContext(context) && countChange?.Invoke(contextual) != false)
                    changed = true;
                if (!contextual.IsReady)
                    this.IsReady = false;
            }
        }

        this.WasEverUpdated = true;
        return changed || this.IsReady != wasReady;
    }

    /// <inheritdoc />
    public IInvariantSet GetTokensUsed()
    {
        if (this.SingleValue != null)
            return this.SingleValue.GetTokensUsed();

        if (this.SmallList == null && this.LargeSet == null)
            return InvariantSets.Empty;

        IInvariantSet? singleSet = null;
        MutableInvariantSet? combined = null;

        void Collect(IContextual item)
        {
            IInvariantSet used = item.GetTokensUsed();
            if (used.Count == 0)
                return;
            if (combined != null)
            {
                foreach (string token in used)
                    combined.Add(token);
            }
            else if (singleSet == null)
                singleSet = used;
            else
            {
                combined = [];
                foreach (string token in singleSet)
                    combined.Add(token);
                foreach (string token in used)
                    combined.Add(token);
            }
        }

        if (this.SmallList != null)
        {
            for (int i = 0; i < this.SmallList.Count; i++)
                Collect(this.SmallList[i]);
        }
        else if (this.LargeSet != null)
        {
            foreach (IContextual item in this.LargeSet)
                Collect(item);
        }

        return combined?.GetImmutable() ?? singleSet ?? InvariantSets.Empty;
    }

    /// <inheritdoc />
    public IContextualState GetDiagnosticState()
    {
        ContextualState state = new ContextualState();
        if (this.SingleValue != null)
            state.MergeFrom(this.SingleValue.GetDiagnosticState());
        else if (this.SmallList != null)
        {
            for (int i = 0; i < this.SmallList.Count; i++)
                state.MergeFrom(this.SmallList[i].GetDiagnosticState());
        }
        else if (this.LargeSet != null)
        {
            foreach (IContextual contextual in this.LargeSet)
                state.MergeFrom(contextual.GetDiagnosticState());
        }
        return state;
    }

    private void RecalculateFlags()
    {
        bool isMutable = false;
        bool isReady = true;
        if (this.SingleValue != null)
        {
            isMutable = this.SingleValue.IsMutable;
            isReady = this.SingleValue.IsReady;
        }
        else if (this.SmallList != null)
        {
            for (int i = 0; i < this.SmallList.Count; i++)
            {
                IContextual p = this.SmallList[i];
                if (p.IsMutable) isMutable = true;
                if (!p.IsReady) isReady = false;
            }
        }
        else if (this.LargeSet != null)
        {
            foreach (IContextual p in this.LargeSet)
            {
                if (p.IsMutable) isMutable = true;
                if (!p.IsReady) isReady = false;
            }
        }
        this.IsMutable = isMutable;
        this.IsReady = isReady;
    }
}
