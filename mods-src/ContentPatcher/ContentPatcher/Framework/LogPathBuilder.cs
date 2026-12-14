using System;
using System.Collections.Generic;
using System.Linq;

namespace ContentPatcher.Framework;

/// <summary>Encapsulates building a breadcrumb path for log messages.</summary>
internal class LogPathBuilder : IComparable<LogPathBuilder?>
{
    /*********
    ** Fields
    *********/
    private readonly LogPathBuilder? Parent;
    private readonly string? AddedSegment;
    private readonly string[]? BaseSegments;
    private readonly int SegmentCount;

    /// <summary>The materialized segments array, created lazily on first access.</summary>
    private string[]? CachedSegments;

    /// <summary>A string representation of the log path.</summary>
    private string? PathString;


    /*********
    ** Accessors
    *********/
    /// <summary>The path values to combine into a breadcrumb path.</summary>
    public string[] Segments => this.CachedSegments ??= this.MaterializeSegments();

    /// <summary>The final segment of this path, without materializing the full array.</summary>
    public string LastSegment => this.AddedSegment ?? (this.BaseSegments is { Length: > 0 } arr ? arr[^1] : string.Empty);


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="segments">The initial path values.</param>
    public LogPathBuilder(params string[] segments)
    {
        this.BaseSegments = segments;
        this.CachedSegments = segments;
        this.SegmentCount = segments.Length;
    }

    /// <summary>Construct an instance.</summary>
    /// <param name="segments">The initial path values.</param>
    public LogPathBuilder(IEnumerable<string> segments)
        : this(segments.ToArray()) { }

    private LogPathBuilder(LogPathBuilder parent, string addedSegment)
    {
        this.Parent = parent;
        this.AddedSegment = addedSegment;
        this.SegmentCount = parent.SegmentCount + 1;
    }

    /// <summary>Get a new instance with one path value appended.</summary>
    public LogPathBuilder With(string segment)
    {
        return new LogPathBuilder(this, segment);
    }

    /// <summary>Get a new instance with two path values appended.</summary>
    public LogPathBuilder With(string segment1, string segment2)
    {
        return new LogPathBuilder(new LogPathBuilder(this, segment1), segment2);
    }

    /// <summary>Get a new instance with the given path values appended.</summary>
    /// <param name="segments">The path values to append.</param>
    public LogPathBuilder With(params string[] segments)
    {
        LogPathBuilder cur = this;
        for (int i = 0; i < segments.Length; i++)
            cur = new LogPathBuilder(cur, segments[i]);
        return cur;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return this.PathString ??= string.Join(" > ", this.Segments);
    }

    /// <inheritdoc />
    public int CompareTo(LogPathBuilder? other)
    {
        return string.Compare(this.ToString(), other?.ToString(), StringComparison.Ordinal);
    }


    /*********
    ** Private methods
    *********/
    private string[] MaterializeSegments()
    {
        string[] result = new string[this.SegmentCount];
        int idx = this.SegmentCount;
        for (LogPathBuilder? cur = this; cur != null; cur = cur.Parent)
        {
            if (cur.BaseSegments != null)
            {
                Array.Copy(cur.BaseSegments, 0, result, 0, cur.BaseSegments.Length);
                break;
            }
            result[--idx] = cur.AddedSegment!;
        }
        return result;
    }
}
