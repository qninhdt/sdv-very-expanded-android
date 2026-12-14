using System;

namespace ContentPatcher.Framework;

/// <summary>
/// Conservatively classifies static Content Patcher target asset names that are guaranteed
/// never to be requested on the Title Screen (Home), allowing Stage 2 background loading and
/// lazy EditData tokenization without affecting any Title Screen UI, fonts, strings, or audio.
/// </summary>
internal static class InGameTargetClassifier
{
    private static readonly string[] StrictlyInGamePrefixes =
    [
        "Maps/",
        "Portraits/",
        "Characters/",
        "Buildings/",
        "Animals/",
        "TerrainFeatures/",
        "Data/Events/",
        "Data/Festivals/",
        "Data/EngagementDialogue",
        "Data/MarriageDialogue",
        "Data/ExtraDialogue",
        "Data/Quests",
        "Data/SpecialOrders",
        "Data/Mail",
        "Data/Shops",
        "Data/Movies",
        "Data/NPCDispositions",
        "Strings/schedules/",
        "Strings/Events",
        "Strings/Locations",
        "Strings/Characters",
        "Strings/SpeechBubbles",
        "Strings/NPCNames",
        "Strings/Buildings",
        "Strings/WorldMap"
    ];

    /// <summary>
    /// Returns <c>true</c> only if <paramref name="rawTarget"/> has no dynamic tokens and EVERY
    /// comma-delimited target segment belongs to an asset family never loaded on the Title Screen.
    /// </summary>
    public static bool IsStrictlyInGameTarget(string? rawTarget)
    {
        if (string.IsNullOrWhiteSpace(rawTarget))
            return false;
        if (rawTarget.IndexOf("{{", StringComparison.Ordinal) >= 0 || rawTarget.IndexOf("}}", StringComparison.Ordinal) >= 0)
            return false;

        ReadOnlySpan<char> span = rawTarget.AsSpan();
        bool anySegment = false;
        while (span.Length > 0)
        {
            int comma = span.IndexOf(',');
            ReadOnlySpan<char> part = (comma >= 0 ? span[..comma] : span).Trim();
            span = comma >= 0 ? span[(comma + 1)..] : ReadOnlySpan<char>.Empty;
            if (part.IsEmpty)
                continue;
            anySegment = true;
            if (!IsSingleTargetStrictlyInGame(part))
                return false;
        }
        return anySegment;
    }

    private static bool IsSingleTargetStrictlyInGame(ReadOnlySpan<char> raw)
    {
        // Normalize backslashes on stack for short asset names
        Span<char> buf = raw.Length <= 256 ? stackalloc char[raw.Length] : new char[raw.Length];
        for (int i = 0; i < raw.Length; i++)
            buf[i] = raw[i] == '\\' ? '/' : raw[i];
        ReadOnlySpan<char> norm = buf.TrimStart('/');

        // Explicit Title-Screen exceptions inside Maps/ and Characters/
        if (norm.Equals("Maps/springobjects", StringComparison.OrdinalIgnoreCase)
            || norm.StartsWith("Characters/Farmer/", StringComparison.OrdinalIgnoreCase))
            return false;

        foreach (string prefix in StrictlyInGamePrefixes)
        {
            if (norm.StartsWith(prefix.AsSpan(), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
