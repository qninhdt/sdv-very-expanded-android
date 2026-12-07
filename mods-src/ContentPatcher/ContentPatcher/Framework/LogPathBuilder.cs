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
    /// <summary>A string representation of the log path.</summary>
    private string? PathString;


    /*********
    ** Accessors
    *********/
    /// <summary>The path values to combine into a breadcrumb path.</summary>
    public string[] Segments { get; }


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="segments">The initial path values.</param>
    public LogPathBuilder(params string[] segments)
    {
        this.Segments = segments;
    }

    /// <summary>Construct an instance.</summary>
    /// <param name="segments">The initial path values.</param>
    public LogPathBuilder(IEnumerable<string> segments)
        : this(segments.ToArray()) { }

    /// <summary>Get a new instance with one path value appended.</summary>
    public LogPathBuilder With(string segment)
    {
        int len = this.Segments.Length;
        string[] next = new string[len + 1];
        Array.Copy(this.Segments, next, len);
        next[len] = segment;
        return new LogPathBuilder(next);
    }

    /// <summary>Get a new instance with two path values appended.</summary>
    public LogPathBuilder With(string segment1, string segment2)
    {
        int len = this.Segments.Length;
        string[] next = new string[len + 2];
        Array.Copy(this.Segments, next, len);
        next[len] = segment1;
        next[len + 1] = segment2;
        return new LogPathBuilder(next);
    }

    /// <summary>Get a new instance with the given path values appended.</summary>
    /// <param name="segments">The path values to append.</param>
    public LogPathBuilder With(params string[] segments)
    {
        int len = this.Segments.Length;
        string[] next = new string[len + segments.Length];
        Array.Copy(this.Segments, next, len);
        Array.Copy(segments, 0, next, len, segments.Length);
        return new LogPathBuilder(next);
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
}
