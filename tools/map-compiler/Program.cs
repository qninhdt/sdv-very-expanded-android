using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using xTile.Format;

namespace StardewModdingAPI.Mobile.Optimizer;

internal static partial class FastMapCache
{
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            e.Name.StartsWith("xTile,", StringComparison.Ordinal) ? typeof(xTile.Map).Assembly : null;
        Compile(args[0]);
    }

    private static void Compile(string bundle)
    {
        using var layout = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(bundle, "content-layout.json")));
        var sources = layout.RootElement.GetProperty("files").EnumerateObject()
            .Where(p => p.Value.GetProperty("streamed").GetBoolean())
            .Select(p => p.Value.GetProperty("name").GetString()!)
            .Where(name => Path.GetExtension(name) is ".tmx" or ".tbin")
            .Distinct().ToArray();
        var formats = FormatManager.Instance;
        formats.RegisterMapFormat(new TMXTile.TMXFormat(16, 16, 4, 4));
        int compiled = 0;
        // TMXParser shares encoding state. Process one source at a time.
        foreach (string name in sources)
        {
            string path = Path.Combine(bundle, name);
            string target = path + AssetSuffix;
            File.Delete(target);
            string check = target + ".check";
            try
            {
                using var input = File.OpenRead(path);
                var map = formats.GetMapFormatByExtension(Path.GetExtension(name)[1..]).Load(input);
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
        Console.WriteLine($"Compiled {compiled}/{sources.Length} unique maps.");
        if (sources.Length > 0 && compiled == 0)
            throw new InvalidDataException("No map could be compiled.");
    }
}
