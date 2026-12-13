using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
#if NET6_0_OR_GREATER
using System.Text.Json;
#endif
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using StardewModdingAPI.Toolkit.Serialization.Converters;

namespace StardewModdingAPI.Toolkit.Serialization;

/// <summary>Encapsulates SMAPI's JSON file parsing.</summary>
public class JsonHelper
{
    /*********
    ** Fields
    *********/
    /// <summary>Thread-local cached serializer matching <see cref="JsonSettings"/> to avoid re-creating one on every file.</summary>
    private readonly ThreadLocal<Newtonsoft.Json.JsonSerializer> CachedSerializer;

    /// <summary>Optional one-shot pre-read byte cache populated in parallel during Android boot to hide FUSE I/O latency.</summary>
    private ConcurrentDictionary<string, byte[]>? PreloadedJsonBytes;

    /// <summary>Pre-read a JSON file's raw UTF-8 bytes into the one-shot boot cache (safe to call from background threads).</summary>
    public void PreloadJsonFileBytes(string fullPath)
    {
        try
        {
            var dict = this.PreloadedJsonBytes ??= new ConcurrentDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (!dict.ContainsKey(fullPath))
                dict[fullPath] = File.ReadAllBytes(fullPath);
        }
        catch
        {
            // non-fatal; normal disk read path will handle errors
        }
    }

    /// <summary>Release any remaining pre-read JSON bytes once boot initialization completes.</summary>
    public void ClearPreloadedJsonBytes()
    {
        this.PreloadedJsonBytes?.Clear();
        this.PreloadedJsonBytes = null;
    }


    /*********
    ** Accessors
    *********/
    /// <summary>The JSON settings to use when serializing and deserializing files.</summary>
    public JsonSerializerSettings JsonSettings { get; } = JsonHelper.CreateDefaultSettings();


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    public JsonHelper()
    {
        this.CachedSerializer = new ThreadLocal<Newtonsoft.Json.JsonSerializer>(() => Newtonsoft.Json.JsonSerializer.CreateDefault(this.JsonSettings));
    }

    /// <summary>Create an instance of the default JSON serializer settings.</summary>
    public static JsonSerializerSettings CreateDefaultSettings()
    {
        return new()
        {
            Formatting = Formatting.Indented,
            ObjectCreationHandling = ObjectCreationHandling.Replace, // avoid issue where default ICollection<T> values are duplicated each time the config is loaded
            Converters = new List<JsonConverter>
                {
                    new SemanticVersionConverter(),
                    new StringEnumConverter()
                }
        };
    }

    /// <summary>Read a JSON file.</summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="fullPath">The absolute file path.</param>
    /// <param name="result">The parsed content model.</param>
    /// <returns>Returns false if the file doesn't exist, else true.</returns>
    /// <exception cref="ArgumentException">The given <paramref name="fullPath"/> is empty or invalid.</exception>
    /// <exception cref="JsonReaderException">The file contains invalid JSON.</exception>
    public const bool ProfileEnabled = false;
    public static long ProfileReadCalls;
    public static long ProfileReadTicks;
    public static long ProfilePreloadedHits;

    public static (long Calls, long Ticks, long PreloadedHits) ResetProfileStats()
    {
        return (
            System.Threading.Interlocked.Exchange(ref ProfileReadCalls, 0),
            System.Threading.Interlocked.Exchange(ref ProfileReadTicks, 0),
            System.Threading.Interlocked.Exchange(ref ProfilePreloadedHits, 0)
        );
    }

    public bool ReadJsonFileIfExists<TModel>(string fullPath,
#if NET6_0_OR_GREATER
        [NotNullWhen(true)]
#endif
        out TModel? result
    )
    {
        if (!ProfileEnabled)
            return this.ReadJsonFileIfExistsCore(fullPath, out result);

        long profT0 = System.Diagnostics.Stopwatch.GetTimestamp();
        System.Threading.Interlocked.Increment(ref ProfileReadCalls);
        try
        {
            return this.ReadJsonFileIfExistsCore(fullPath, out result);
        }
        finally
        {
            System.Threading.Interlocked.Add(ref ProfileReadTicks, System.Diagnostics.Stopwatch.GetTimestamp() - profT0);
        }
    }

    private bool ReadJsonFileIfExistsCore<TModel>(string fullPath,
#if NET6_0_OR_GREATER
        [NotNullWhen(true)]
#endif
        out TModel? result,
        Func<Stream>? openAsset = null
    )
    {
        // validate
        if (string.IsNullOrWhiteSpace(fullPath))
            throw new ArgumentException("The file path is empty or invalid.", nameof(fullPath));

#if NET6_0_OR_GREATER
        // Fast UTF-8 streaming path for flat string dictionaries (e.g. multi-MB i18n/*.json files)
        if (openAsset is null && typeof(TModel) == typeof(Dictionary<string, string>))
        {
            if (this.TryReadFlatStringDictionaryFast(fullPath, out Dictionary<string, string>? fastDict, out bool notFound))
            {
                result = (TModel?)(object?)fastDict;
                return result != null;
            }
            if (notFound)
            {
                result = default;
                return false;
            }
            // else fall through to Newtonsoft fallback (handles exotic syntax / curly quotes / detailed errors)
        }
#endif

        // Fast streaming deserialize (avoids allocating multi-MB UTF-16 string + per-call JsonSerializer)
        byte[]? preloadedBytes = null;
        if (openAsset is null && this.PreloadedJsonBytes?.TryRemove(fullPath, out preloadedBytes) == true && ProfileEnabled)
            System.Threading.Interlocked.Increment(ref ProfilePreloadedHits);
        try
        {
            using Stream fs = openAsset?.Invoke() ?? (preloadedBytes != null
                ? new MemoryStream(preloadedBytes, writable: false)
                : new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 16384));
            using StreamReader sr = new(fs);
            using JsonTextReader reader = new(sr);
            result = this.CachedSerializer.Value!.Deserialize<TModel>(reader);
            return result != null;
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            result = default;
            return false;
        }
        catch (JsonReaderException)
        {
            // Retry via string path for curly-quote recovery & rich error messages
        }
        catch (Exception ex)
        {
            throw new JsonReaderException($"Can't parse JSON file at {fullPath}.\nTechnical details: {ex.Message}");
        }

        // Fallback string path (handles curly quotes + full error reporting)
        string json;
        try
        {
            if (openAsset is null)
                json = File.ReadAllText(fullPath);
            else
            {
                using var reader = new StreamReader(openAsset());
                json = reader.ReadToEnd();
            }
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            result = default;
            return false;
        }

        try
        {
            result = this.Deserialize<TModel>(json);
            return result != null;
        }
        catch (Exception ex)
        {
            string error = $"Can't parse JSON file at {fullPath}.";

            if (ex is JsonReaderException)
            {
                error += " This doesn't seem to be valid JSON.";
                if (json.Contains("“") || json.Contains("”"))
                    error += " Found curly quotes in the text; note that only straight quotes are allowed in JSON.";
            }
            error += $"\nTechnical details: {ex.Message}";
            throw new JsonReaderException(error);
        }
    }

#if NET6_0_OR_GREATER
    private bool TryReadFlatStringDictionaryFast(string fullPath, out Dictionary<string, string>? dict, out bool notFound)
    {
        dict = null;
        notFound = false;
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(fullPath);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            notFound = true;
            return false;
        }

        try
        {
            ReadOnlySpan<byte> span = bytes;
            // Strip UTF-8 BOM if present
            if (span.Length >= 3 && span[0] == 0xEF && span[1] == 0xBB && span[2] == 0xBF)
                span = span.Slice(3);

            var options = new JsonReaderOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            };
            var reader = new Utf8JsonReader(span, options);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return false;

            var parsed = new Dictionary<string, string>();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                {
                    dict = parsed;
                    return true;
                }
                if (reader.TokenType != JsonTokenType.PropertyName)
                    return false;

                string key = reader.GetString()!;
                if (!reader.Read())
                    return false;

                if (reader.TokenType == JsonTokenType.String)
                    parsed[key] = reader.GetString()!;
                else if (reader.TokenType == JsonTokenType.Null)
                    parsed[key] = null!;
                else
                    return false; // non-string value -> let Newtonsoft handle coercion
            }
            return false;
        }
        catch
        {
            return false;
        }
    }
#endif

    /// <summary>Save to a JSON file.</summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="fullPath">The absolute file path.</param>
    /// <param name="model">The model to save.</param>
    /// <exception cref="InvalidOperationException">The given path is empty or invalid.</exception>
    public void WriteJsonFile<TModel>(string fullPath, TModel model)
        where TModel : class
    {
        // validate
        if (string.IsNullOrWhiteSpace(fullPath))
            throw new ArgumentException("The file path is empty or invalid.", nameof(fullPath));

        // create directory if needed
        string dir = Path.GetDirectoryName(fullPath)!;
        if (dir == null)
            throw new ArgumentException("The file path is invalid.", nameof(fullPath));
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        // write file
        string json = this.Serialize(model);
        File.WriteAllText(fullPath, json);
    }

    /// <summary>Read JSON from an asset, reopening its stream if relaxed syntax recovery is needed.</summary>
    public bool ReadJsonAsset<TModel>(string path, Func<Stream> open, out TModel? result)
        => this.ReadJsonFileIfExistsCore(path, out result, open);

    /// <summary>Deserialize JSON text if possible.</summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="json">The raw JSON text.</param>
    public TModel? Deserialize<TModel>(string json)
    {
        try
        {
            return JsonConvert.DeserializeObject<TModel>(json, this.JsonSettings);
        }
        catch (JsonReaderException)
        {
            // try replacing curly quotes
            if (json.Contains("“") || json.Contains("”"))
            {
                try
                {
                    return JsonConvert.DeserializeObject<TModel>(json.Replace('“', '"').Replace('”', '"'), this.JsonSettings)
                        ?? throw new InvalidOperationException($"Couldn't deserialize model type '{typeof(TModel)}' from empty or null JSON.");
                }
                catch { /* rethrow original error */ }
            }

            throw;
        }
    }

    /// <summary>Serialize a model to JSON text.</summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="model">The model to serialize.</param>
    /// <param name="formatting">The formatting to apply.</param>
    public string Serialize<TModel>(TModel model, Formatting formatting = Formatting.Indented)
    {
        return JsonConvert.SerializeObject(model, formatting, this.JsonSettings);
    }

    /// <summary>Get a low-level JSON serializer matching the <see cref="JsonSettings"/>.</summary>
    public Newtonsoft.Json.JsonSerializer GetSerializer()
    {
        return Newtonsoft.Json.JsonSerializer.CreateDefault(this.JsonSettings);
    }
}
