using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using xTile;
using xTile.Format;

namespace StardewModdingAPI.Mobile.Optimizer;

internal static partial class FastMapCache
{
    private static readonly Regex ExternalTsxRegex = new(@"<tileset\b[^>]*\bsource=""([^""]+\.tsx)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            e.Name.StartsWith("xTile,", StringComparison.Ordinal) ? typeof(xTile.Map).Assembly : null;
        Compile(args[0]);
    }

    private static void Compile(string bundle)
    {
        using var layout = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(bundle, "content-layout.json")));
        var allLogicalToPayload = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var uniqueSources = new List<(string PayloadName, string LogicalPath)>();
        var seenPayloads = new HashSet<string>(StringComparer.Ordinal);

        foreach (JsonProperty prop in layout.RootElement.GetProperty("files").EnumerateObject())
        {
            string payloadName = prop.Value.GetProperty("name").GetString()!;
            allLogicalToPayload[prop.Name.Replace('\\', '/')] = payloadName;
            if (prop.Value.GetProperty("streamed").GetBoolean()
                && Path.GetExtension(payloadName) is ".tmx" or ".tbin"
                && seenPayloads.Add(payloadName))
            {
                uniqueSources.Add((payloadName, prop.Name.Replace('\\', '/')));
            }
        }

        var formats = FormatManager.Instance;
        formats.RegisterMapFormat(new TMXTile.TMXFormat(16, 16, 4, 4));
        int compiled = 0;
        // TMXParser shares encoding state. Process one source at a time.
        foreach (var (name, logicalPath) in uniqueSources)
        {
            string path = Path.Combine(bundle, name);
            string target = path + AssetSuffix;
            File.Delete(target);
            string check = target + ".check";
            try
            {
                Map map = LoadWithExternalTsxSupport(formats, bundle, path, name, logicalPath, allLogicalToPayload);
                WriteMapAtomic(target, map);
                // Only ship entries stable across a round trip through the Android codec.
                WriteMapAtomic(check, ReadMapFast(target));
                if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(File.ReadAllBytes(check)))
                    throw new InvalidDataException("Unstable map round trip");
                compiled++;
            }
            catch (Exception ex) when (ex is not IOException and not OutOfMemoryException)
            {
                File.Delete(target);
                Console.Error.WriteLine($"Source fallback for {name} ({ex.GetType().Name})");
            }
            finally
            {
                File.Delete(check);
            }
        }
        Console.WriteLine($"Compiled {compiled}/{uniqueSources.Count} unique maps.");
        if (uniqueSources.Count > 0 && compiled == 0)
            throw new InvalidDataException("No map could be compiled.");
    }

    private static Map LoadWithExternalTsxSupport(
        FormatManager formats,
        string bundle,
        string physicalPath,
        string payloadName,
        string logicalPath,
        Dictionary<string, string> allLogicalToPayload)
    {
        IMapFormat format = formats.GetMapFormatByExtension(Path.GetExtension(payloadName)[1..]);
        if (Path.GetExtension(payloadName).Equals(".tmx", StringComparison.OrdinalIgnoreCase))
        {
            string xml = File.ReadAllText(physicalPath);
            MatchCollection matches = ExternalTsxRegex.Matches(xml);
            if (matches.Count > 0)
            {
                string tempRoot = Path.Combine(Path.GetTempPath(), "svve-mapc-" + Guid.NewGuid().ToString("N"));
                try
                {
                    string stagedMapPath = Path.Combine(tempRoot, logicalPath.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(stagedMapPath)!);
                    File.Copy(physicalPath, stagedMapPath, overwrite: true);

                    string logicalDir = Path.GetDirectoryName(logicalPath)?.Replace('\\', '/') ?? "";
                    foreach (Match m in matches)
                    {
                        string relTsx = m.Groups[1].Value.Replace('\\', '/');
                        string resolvedLogical = NormalizeLogicalPath(string.IsNullOrEmpty(logicalDir) ? relTsx : $"{logicalDir}/{relTsx}");
                        if (allLogicalToPayload.TryGetValue(resolvedLogical, out string? tsxPayload))
                        {
                            string srcTsx = Path.Combine(bundle, tsxPayload);
                            if (File.Exists(srcTsx))
                            {
                                string dstTsx = Path.Combine(tempRoot, resolvedLogical.Replace('/', Path.DirectorySeparatorChar));
                                Directory.CreateDirectory(Path.GetDirectoryName(dstTsx)!);
                                File.Copy(srcTsx, dstTsx, overwrite: true);
                            }
                        }
                    }

                    using var stagedStream = File.OpenRead(stagedMapPath);
                    return format.Load(stagedStream);
                }
                finally
                {
                    try { Directory.Delete(tempRoot, recursive: true); } catch { }
                }
            }
        }

        using var input = File.OpenRead(physicalPath);
        return format.Load(input);
    }

    private static string NormalizeLogicalPath(string path)
    {
        var stack = new Stack<string>();
        foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
                continue;
            if (part == ".." && stack.Count > 0)
                stack.Pop();
            else
                stack.Push(part);
        }
        return string.Join("/", stack.Reverse());
    }
}
