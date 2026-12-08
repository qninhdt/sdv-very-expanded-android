using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace Launcher;

/// <summary>
/// Loads Launcher UI translations from bundled APK assets (<c>Assets/i18n/&lt;locale&gt;/_launcher.json</c>).
/// English (<c>en</c>) is always the canonical default/fallback locale; additional locales activate
/// automatically whenever their <c>_launcher.json</c> asset is present in the APK.
/// </summary>
internal static class L10nTool
{
    public const string DefaultCode = "en";

    static readonly (string Code, string Name)[] KnownLanguages =
    {
        ("en", "English"),
        ("vi", "Tiếng Việt"),
    };

    /// <summary>Available languages bundled into this APK.</summary>
    public static (string Code, string Name)[] Languages { get; private set; } = new[] { ("en", "English") };

    public static string Current { get; private set; } = DefaultCode;

    static readonly Dictionary<string, Dictionary<string, string>> Table = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Call once before any UI is built (LauncherActivity.OnCreate).</summary>
    public static void Init()
    {
        LoadBundledTables();
        var saved = Preferences.Get("app_language", null);
        Current = IsSupported(saved) ? saved! : Detect();
    }

    public static void Set(string code)
    {
        Current = IsSupported(code) ? code : DefaultCode;
        Preferences.Set("app_language", Current);
    }

    static void LoadBundledTables()
    {
        Table.Clear();
        var available = new List<(string Code, string Name)>();
        var assets = Android.App.Application.Context?.Assets;

        foreach (var (code, name) in KnownLanguages)
        {
            var dict = TryReadAssetTable(assets, $"i18n/{code}/_launcher.json");
            if (dict != null)
            {
                Table[code] = dict;
                available.Add((code, name));
            }
            else if (code == DefaultCode)
            {
                Table[code] = new Dictionary<string, string>(StringComparer.Ordinal);
                available.Add((code, name));
            }
        }

        Languages = available.Count > 0 ? available.ToArray() : new[] { ("en", "English") };
    }

    static Dictionary<string, string>? TryReadAssetTable(Android.Content.Res.AssetManager? assets, string assetPath)
    {
        if (assets is null)
            return null;
        try
        {
            using var stream = assets.Open(assetPath);
            using var reader = new StreamReader(stream);
            var raw = JsonConvert.DeserializeObject<Dictionary<string, string>>(reader.ReadToEnd());
            return raw is null ? null : new Dictionary<string, string>(raw, StringComparer.Ordinal);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Matches the system language; anything else stays English.</summary>
    static string Detect()
    {
        var lang = (Java.Util.Locale.Default?.ToString() ?? "").Replace('_', '-');
        foreach (var (code, _) in Languages)
        {
            if (lang.StartsWith(code, StringComparison.OrdinalIgnoreCase))
                return code;
        }
        return DefaultCode;
    }

    static bool IsSupported(string? code)
    {
        return !string.IsNullOrEmpty(code) && Table.ContainsKey(code);
    }

    /// <summary>Returns the translation of <paramref name="key"/> in the active locale, falling back to <c>en</c>, then the key itself.</summary>
    public static string T(string key)
    {
        if (Table.TryGetValue(Current, out var dict) && dict.TryGetValue(key, out var value))
            return value;
        if (Current != DefaultCode && Table.TryGetValue(DefaultCode, out var enDict) && enDict.TryGetValue(key, out var enValue))
            return enValue;
        return key;
    }
}
