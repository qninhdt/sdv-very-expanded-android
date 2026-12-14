using System.Collections;
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Framework.Logging;
using StardewModdingAPI.Toolkit.Serialization;
using StardewModdingAPI.Toolkit.Serialization.Models;
using StardewValley;

internal static class ContentPatcherBench
{
    public static void Run(string[] args)
    {
        string? cpDir = Path.GetDirectoryName(Path.GetFullPath(args[1]));
        string? gameLib = Environment.GetEnvironmentVariable("LOADING_BENCH_GAME_LIB");
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string dll = new AssemblyName(e.Name).Name + ".dll";
            if (!string.IsNullOrEmpty(gameLib))
            {
                string p1 = Path.Combine(gameLib, dll);
                if (File.Exists(p1))
                    return Assembly.LoadFrom(Path.GetFullPath(p1));
            }
            if (!string.IsNullOrEmpty(cpDir))
            {
                string p2 = Path.Combine(cpDir, dll);
                if (File.Exists(p2))
                    return Assembly.LoadFrom(Path.GetFullPath(p2));
            }
            return null;
        };
        string? exportSeedPath = null;
        string? seedBinPath = null;
        string? cpbinDirOverride = null;
        int prewarmMs = 0;
        foreach (string arg in args.Skip(3))
        {
            if (arg.StartsWith("exportSeed=", StringComparison.Ordinal))
                exportSeedPath = Path.GetFullPath(arg["exportSeed=".Length..]);
            else if (arg.StartsWith("seedBin=", StringComparison.Ordinal))
                seedBinPath = Path.GetFullPath(arg["seedBin=".Length..]);
            else if (arg.StartsWith("cpbinDir=", StringComparison.Ordinal))
                cpbinDirOverride = Path.GetFullPath(arg["cpbinDir=".Length..]);
            else if (int.TryParse(arg, out int parsedMs))
                prewarmMs = parsedMs;
        }
        if (!string.IsNullOrEmpty(cpbinDirOverride))
            Environment.SetEnvironmentVariable("CONTENTPATCHER_CPBIN_DIR", cpbinDirOverride);
        if (!string.IsNullOrEmpty(seedBinPath))
            Environment.SetEnvironmentVariable("SVVE_CPBIN_SEED_PATH", seedBinPath);

        var json = new JsonHelper();
        bool isDirectory = Directory.Exists(args[2]);
        ThreadLocal<ZipArchive>? apk = isDirectory ? null : new ThreadLocal<ZipArchive>(() => ZipFile.OpenRead(args[2]), trackAllValues: true);
        string indexDest = Path.Combine(Path.GetTempPath(), $"svve-bench-index-{Process.GetCurrentProcess().Id}.json");
        if (isDirectory)
        {
            string srcIdx = Path.Combine(args[2], "content-index.json");
            if (File.Exists(srcIdx))
                File.Copy(srcIdx, indexDest, overwrite: true);
        }
        else if (apk!.Value.GetEntry("assets/bundle/content-index.json") is { } indexEntry)
        {
            using var src = indexEntry.Open();
            using var dst = File.Create(indexDest);
            src.CopyTo(dst);
        }
        if (File.Exists(indexDest))
        {
            Environment.SetEnvironmentVariable("SVVE_CONTENT_INDEX_PATH", indexDest);
            Environment.SetEnvironmentVariable("SVVE_CONTENT_INDEX_ROOT", Path.GetTempPath());
        }

        using var layoutStream = isDirectory
            ? File.OpenRead(Path.Combine(args[2], "content-layout.json"))
            : apk!.Value.GetEntry("assets/bundle/content-layout.json")!.Open();
        using var layout = JsonDocument.Parse(layoutStream);
        var files = layout.RootElement.GetProperty("files").EnumerateObject()
            .ToDictionary(
                p => p.Name,
                p => isDirectory ? Path.Combine(args[2], p.Value.GetProperty("name").GetString()!) : "assets/bundle/" + p.Value.GetProperty("name").GetString(),
                StringComparer.OrdinalIgnoreCase);
        Stream Open(string path) => isDirectory ? File.OpenRead(files[path]) : apk!.Value.GetEntry(files[path])!.Open();
        var mods = files.Keys.Where(path => path.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .Select(path =>
            {
                json.ReadJsonAsset(path, () => Open(path), out Manifest manifest);
                return (Path: Path.GetDirectoryName(path), Manifest: manifest);
            })
            .Where(mod => mod.Manifest != null)
            .ToArray();

        var packs = mods.Where(mod => mod.Manifest.ContentPackFor?.UniqueID == "Pathoschild.ContentPatcher")
            .Select(mod => (IContentPack)new BenchPack(mod.Path, mod.Manifest, json, files.ContainsKey, Open))
            .ToArray();
        var assembly = Assembly.LoadFrom(Path.GetFullPath(args[1]));
        Type GetType(string name) => assembly.GetType(name, throwOnError: true);
        var modType = GetType("ContentPatcher.ModEntry");
        var entry = (Mod)Activator.CreateInstance(modType, nonPublic: true);
        var assetName = typeof(Mod).Assembly.GetType("StardewModdingAPI.Framework.Content.AssetName", true);
        var nameConstructor = assetName.GetConstructors().Single();
        var content = BenchProxy.Create<IGameContentHelper>((method, arguments) =>
            method.Name == nameof(IGameContentHelper.ParseAssetName)
                ? nameConstructor.Invoke([arguments[0], null, null])
                : BenchProxy.Default(method));
        var helper = BenchProxy.Create<IModHelper>((method, _) => method.Name switch
        {
            "get_GameContent" => content,
            "get_ContentPacks" => BenchProxy.Create<IContentPackHelper>((_, _) => packs),
            _ => BenchProxy.Default(method)
        });
        var monitor = new BenchMonitor();
        typeof(Mod).GetProperty(nameof(Mod.Helper)).SetValue(entry, helper);
        typeof(Mod).GetProperty(nameof(Mod.Monitor)).SetValue(entry, monitor);

        var invariant = GetType("Pathoschild.Stardew.Common.Utilities.InvariantSet");
        var installed = Activator.CreateInstance(invariant, [mods.Select(mod => mod.Manifest.UniqueID).ToArray()]);
        Game1.game1 = (Game1)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Game1));
        Game1.netWorldState = new(new StardewValley.Network.NetWorldState());
        Game1.uniqueIDForThisGame = 1;
        Game1.content = new LocalizedContentManager(BenchProxy.Create<IServiceProvider>((_, _) => null), "");
        new Harmony("desktop.cp").Patch(AccessTools.PropertyGetter(typeof(Game1), "UseLegacyRandom"),
            prefix: new HarmonyMethod(typeof(Stub), nameof(Stub.Skip)));
        var profiler = Activator.CreateInstance(GetType("Pathoschild.Stardew.Common.Integrations.Profiler.ProfilerIntegration"),
            [BenchProxy.Create<IModRegistry>((_, _) => null), monitor]);
        var screen = Activator.CreateInstance(GetType("ContentPatcher.Framework.ScreenManager"),
            [helper, monitor, installed,
             Array.CreateInstance(GetType("ContentPatcher.Framework.Tokens.ModProvidedToken"), 0),
             Array.CreateInstance(GetType("ContentPatcher.Framework.Validators.IAssetValidator"), 0), profiler]);
        var configType = GetType("ContentPatcher.Framework.ContentConfigBinaryCache");
        var prewarm = Stopwatch.StartNew();
        configType.GetMethod("StartBackgroundPreload").Invoke(null, [packs]);
        if (prewarmMs > 0)
            Thread.Sleep(prewarmMs);
        prewarm.Stop();

        long allocated = GC.GetTotalAllocatedBytes(precise: true);
        var timer = Stopwatch.StartNew();
        var loaded = ((IEnumerable)AccessTools.Method(modType, "GetContentPacks").Invoke(entry, null)).Cast<object>().ToArray();
        var typed = Array.CreateInstance(GetType("ContentPatcher.Framework.LoadedContentPack"), loaded.Length);
        Array.Copy(loaded, typed, typed.Length);
        long packsMs = timer.ElapsedMilliseconds;
        screen.GetType().GetMethod("Initialize").Invoke(screen, [typed, installed]);
        timer.Stop();
        var manager = screen.GetType().GetProperty("PatchManager").GetValue(screen);
        var patches = ((IEnumerable)manager.GetType().GetMethod("GetPatches", Type.EmptyTypes).Invoke(manager, null)).Cast<object>().ToArray();
        var flushSync = configType.GetMethod("FlushAndReleaseSync", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
        if (flushSync != null)
            flushSync.Invoke(null, [monitor]);
        else
            configType.GetMethod("FlushAndReleaseInBackground")?.Invoke(null, [monitor]);
        if (!string.IsNullOrEmpty(exportSeedPath))
        {
            var exportMethod = configType.GetMethod("ExportSeedBundle", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!;
            int exported = (int)exportMethod.Invoke(null, [exportSeedPath])!;
            Console.WriteLine($"cpbinSeedExported={exportSeedPath} packs={exported} bytes={new FileInfo(exportSeedPath).Length}");
        }
        try { if (File.Exists(indexDest)) File.Delete(indexDest); } catch { }
        var fingerprint = new StringBuilder();
        foreach (var patch in patches)
        {
            Type type = patch.GetType();
            foreach (string field in new[] { "Path", "Type", "TargetAsset", "FromAsset", "IsReady" })
                fingerprint.Append(type.GetProperty(field)?.GetValue(patch)).Append('|');
            fingerprint.AppendLine();
        }
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint.ToString())));
        Console.WriteLine($"packs={loaded.Length}/{packs.Length} patches={patches.Length} prewarm={prewarm.ElapsedMilliseconds} packsMs={packsMs} total={timer.ElapsedMilliseconds} alloc={(GC.GetTotalAllocatedBytes() - allocated) / 1048576} peak={Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} hash={hash}");
        if (args.Contains("timechange"))
        {
            var getPatchesToUpdate = manager.GetType().GetMethod("GetPatchesToUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var updateTypeEnum = getPatchesToUpdate.GetParameters()[1].ParameterType;
            object onTimeChange = Enum.Parse(updateTypeEnum, "OnTimeChange");
            object changedTokens = GetType("ContentPatcher.Framework.InvariantSets").GetMethod("From", [typeof(IEnumerable<string>)])!
                .Invoke(null, [new[] { "Time", "Random", "Query", "HasFlag", "HasReadLetter", "HasSeenEvent", "HasActiveQuest", "HasConversationTopic", "Weather", "LocationName" }])!;
            var first = getPatchesToUpdate.Invoke(manager, [changedTokens, onTimeChange])!;
            var countProp = first.GetType().GetProperty("Count")!;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long allocTc = GC.GetTotalAllocatedBytes(precise: true);
            var swTc = Stopwatch.StartNew();
            int matched = 0;
            const int ticks = 1000;
            for (int t = 0; t < ticks; t++)
                matched = (int)countProp.GetValue(getPatchesToUpdate.Invoke(manager, [changedTokens, onTimeChange])!)!;
            swTc.Stop();
            Console.WriteLine($"cp-timechange ticks={ticks} matched_patches={matched} total_ms={swTc.ElapsedMilliseconds} alloc_kb={(GC.GetTotalAllocatedBytes(precise: true) - allocTc) / 1024}");
        }
        if (args.Contains("reads"))
        {
            foreach (var pair in BenchPack.Reads.OrderByDescending(x => x.Value.Count).Take(20))
                Console.WriteLine($"read {pair.Value.Count}x {pair.Value.Bytes}B {pair.Key}");
        }
        if (patches.Length < 1000 || loaded.Length != packs.Length || monitor.LoadFailures > 0)
            throw new InvalidDataException("Incomplete Content Patcher initialization");
    }
}

internal sealed class BenchMonitor : IMonitor
{
    public bool IsVerbose => true;
    public int LoadFailures;

    public void Log(string message, LogLevel level = LogLevel.Trace)
    {
        bool failed = message.StartsWith("Error loading content pack") || message.StartsWith("Could not load content pack");
        if (failed)
            Interlocked.Increment(ref this.LoadFailures);
        if (message.StartsWith("Patch load") || message.StartsWith("ContentConfigBinaryCache:") || failed)
            Console.WriteLine(message);
    }

    public void LogOnce(string message, LogLevel level = LogLevel.Trace) => this.Log(message, level);
    public void VerboseLog(string message) => this.Log(message);
    public void VerboseLog(ref VerboseLogStringHandler message) => this.Log(message.ToString());
}

internal sealed class BenchPack : IContentPack
{
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int Count, long Bytes)> Reads = new();
    private static readonly bool MeasureReads = Environment.GetCommandLineArgs().Contains("reads");
    public string DirectoryPath { get; }
    public IManifest Manifest { get; }
    public ITranslationHelper Translation { get; }
    public IModContentHelper ModContent { get; } = BenchProxy.Create<IModContentHelper>((method, _) => BenchProxy.Default(method));
    private readonly JsonHelper Json;
    private readonly string Pack;
    private readonly Func<string, bool> Exists;
    private readonly Func<string, Stream> Open;

    public BenchPack(string pack, IManifest manifest, JsonHelper json, Func<string, bool> exists, Func<string, Stream> open)
    {
        this.DirectoryPath = Path.Combine(Path.GetTempPath(), pack);
        this.Manifest = manifest;
        this.Json = json;
        this.Pack = pack;
        this.Exists = exists;
        this.Open = open;
        var translations = new Dictionary<string, IDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string locale in new[] { "default", "en" })
        {
            if (this.ReadJsonFile<Dictionary<string, string>>($"i18n/{locale}.json") is { } values)
                translations[locale] = values;
        }
        var translationType = typeof(Mod).Assembly.GetType("StardewModdingAPI.Framework.ModHelpers.TranslationHelper", true);
        this.Translation = (ITranslationHelper)Activator.CreateInstance(translationType, [null, "en", LocalizedContentManager.LanguageCode.en]);
        AccessTools.Method(translationType, "SetTranslations").Invoke(this.Translation, [translations]);
    }

    public bool HasFile(string path) => this.Exists(this.GetPath(path));

    public T ReadJsonFile<T>(string path) where T : class
    {
        string full = this.GetPath(path);
        if (!this.Exists(full))
            return null;
        return this.Json.ReadJsonAsset(full, () =>
        {
            var stream = this.Open(full);
            if (MeasureReads)
                Reads.AddOrUpdate(full, (1, 0), (_, previous) => (previous.Count + 1, 0));
            return stream;
        }, out T model) ? model : null;
    }

    public void WriteJsonFile<T>(string path, T data) where T : class { }

    private string GetPath(string path) => $"{this.Pack}/{path.Replace('\\', '/')}";
}

public class BenchProxy : DispatchProxy
{
    private Func<MethodInfo, object[], object> Handler;

    public static T Create<T>(Func<MethodInfo, object[], object> handler) where T : class
    {
        var proxy = Create<T, BenchProxy>();
        ((BenchProxy)(object)proxy).Handler = handler;
        return proxy;
    }

    public static object Default(MethodInfo method)
        => method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;

    protected override object Invoke(MethodInfo method, object[] arguments) => this.Handler(method, arguments);
}
