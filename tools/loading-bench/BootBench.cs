using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using StardewModdingAPI;
using StardewModdingAPI.Framework.Logging;

internal static class BootBench
{
    public static void Run(string[] args)
    {
        if (args[0] == "boot-faults")
        {
            RunFaultTests(args[1]);
            return;
        }

        string modsRoot = Path.GetFullPath(args[1]);
        string cacheDir = Path.GetFullPath(args[2]);
        string? seedZip = null;
        string? createSeed = null;
        bool assumeCompatible = false;

        foreach (string arg in args.Skip(3))
        {
            if (arg.StartsWith("seedZip=", StringComparison.Ordinal))
                seedZip = Path.GetFullPath(arg["seedZip=".Length..]);
            else if (arg.StartsWith("createSeed=", StringComparison.Ordinal))
                createSeed = Path.GetFullPath(arg["createSeed=".Length..]);
            else if (arg.StartsWith("assumeCompatible=", StringComparison.Ordinal))
                assumeCompatible = bool.Parse(arg["assumeCompatible=".Length..]);
        }

        Environment.SetEnvironmentVariable("SMAPI_REWRITE_CACHE_DIR", cacheDir);
        var smapiAsm = typeof(Constants).Assembly;
        Type loaderType = smapiAsm.GetType("StardewModdingAPI.Framework.ModLoading.AssemblyLoader", true)!;
        Type platformType = loaderType.GetConstructors()[0].GetParameters()[0].ParameterType;
        Type metaType = smapiAsm.GetType("StardewModdingAPI.Framework.ModLoading.ModMetadata", true)!;

        var monitor = new BootMonitor();
        InitModFixManager(smapiAsm, monitor);

        var modFiles = DiscoverModDlls(modsRoot);
        long allocStart = GC.GetTotalAllocatedBytes(precise: true);
        var totalTimer = Stopwatch.StartNew();

        // Construct loader first to get authoritative stamp for current SMAPI + Game DLLs
        using var stampProbe = (IDisposable)Activator.CreateInstance(
            loaderType,
            Enum.ToObject(platformType, 0),
            monitor,
            false,
            true,
            false
        )!;
        string stamp = (string)loaderType.GetProperty("CurrentRewriteCacheStamp", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(stampProbe)!;
        stampProbe.Dispose();

        long seedMs = 0;
        if (seedZip != null)
        {
            var seedTimer = Stopwatch.StartNew();
            var installMethod = loaderType.GetMethod("TryInstallSeedArchive", BindingFlags.NonPublic | BindingFlags.Static)!;
            object?[] invokeArgs = [seedZip, cacheDir, modsRoot, stamp, monitor, null];
            bool ok = (bool)installMethod.Invoke(null, invokeArgs)!;
            seedTimer.Stop();
            seedMs = seedTimer.ElapsedMilliseconds;
            string reason = (string)(invokeArgs[5] ?? "unknown");
            Console.WriteLine($"seed installed={ok} ms={seedMs} reason={reason}");
            if (!ok)
                throw new InvalidDataException($"Seed install failed: {reason}");
        }

        var loadTimer = Stopwatch.StartNew();
        var warningsSb = new StringBuilder();
        var orderSb = new StringBuilder();
        int loaded = 0;
        int failed = 0;

        using (var loader = (IDisposable)Activator.CreateInstance(
            loaderType,
            Enum.ToObject(platformType, 0),
            monitor,
            false,
            true,
            false
        )!)
        {
            var resolver = loaderType.GetField("AssemblyDefinitionResolver", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(loader)!;
            var addSearchDir = resolver.GetType().GetMethod("TryAddSearchDirectory")!;
            foreach (string? dir in modFiles.Select(Path.GetDirectoryName).Distinct())
            {
                if (!string.IsNullOrEmpty(dir))
                    addSearchDir.Invoke(resolver, [dir]);
            }

            var loadMethod = loaderType.GetMethod("Load")!;
            var warningsProp = metaType.GetProperty("Warnings")!;

            foreach (string dllPath in modFiles)
            {
                var mod = Activator.CreateInstance(metaType, Path.GetFileName(dllPath), Path.GetDirectoryName(dllPath), modsRoot, null, null, false)!;
                string relPath = Path.GetRelativePath(modsRoot, dllPath).Replace('\\', '/');
                try
                {
                    var asm = (Assembly)loadMethod.Invoke(loader, [mod, new FileInfo(dllPath), assumeCompatible])!;
                    loaded++;
                    object warnings = warningsProp.GetValue(mod)!;
                    warningsSb.Append(relPath).Append('=').Append(warnings).Append('\n');
                    orderSb.Append(relPath).Append("->").Append(asm.GetName().Name).Append('\n');
                }
                catch (Exception ex)
                {
                    failed++;
                    Console.WriteLine($"FAIL {relPath}: {ex.GetBaseException().GetType().Name}: {ex.GetBaseException().Message}");
                }
            }
        }
        loadTimer.Stop();
        totalTimer.Stop();

        if (createSeed != null)
        {
            var createMethod = loaderType.GetMethod("CreateSeedArchive", BindingFlags.NonPublic | BindingFlags.Static)!;
            int packed = (int)createMethod.Invoke(null, [cacheDir, modsRoot, stamp, createSeed])!;
            Console.WriteLine($"seedCreated={createSeed} entries={packed} bytes={new FileInfo(createSeed).Length}");
        }

        string warningsHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(warningsSb.ToString())));
        string orderHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(orderSb.ToString())));
        long allocMiB = (GC.GetTotalAllocatedBytes(precise: true) - allocStart) / 1048576;
        long peakMiB = Process.GetCurrentProcess().PeakWorkingSet64 / 1048576;

        Console.WriteLine(
            $"boot mods={loaded}/{modFiles.Length} failed={failed} hits={monitor.CacheHits} misses={monitor.CacheMisses} " +
            $"seedMs={seedMs} loadMs={loadTimer.ElapsedMilliseconds} totalMs={totalTimer.ElapsedMilliseconds} " +
            $"alloc={allocMiB} peak={peakMiB} warningsHash={warningsHash[..16]} orderHash={orderHash[..16]}"
        );
        if (failed > 0)
            throw new InvalidDataException($"Boot bench had {failed} failed mods.");
    }

    private static void RunFaultTests(string sourceModsRoot)
    {
        sourceModsRoot = Path.GetFullPath(sourceModsRoot);
        var smapiAsm = typeof(Constants).Assembly;
        Type loaderType = smapiAsm.GetType("StardewModdingAPI.Framework.ModLoading.AssemblyLoader", true)!;
        Type platformType = loaderType.GetConstructors()[0].GetParameters()[0].ParameterType;
        Type metaType = smapiAsm.GetType("StardewModdingAPI.Framework.ModLoading.ModMetadata", true)!;
        var installMethod = loaderType.GetMethod("TryInstallSeedArchive", BindingFlags.NonPublic | BindingFlags.Static)!;
        var createMethod = loaderType.GetMethod("CreateSeedArchive", BindingFlags.NonPublic | BindingFlags.Static)!;
        var loadMethod = loaderType.GetMethod("Load")!;

        string tempRoot = Path.Combine(Path.GetTempPath(), "svve-boot-faults-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            var monitor = new BootMonitor();
            InitModFixManager(smapiAsm, monitor);

            // Pick 3 standalone mods with no external mod dependencies to test safely inside one process
            string[] candidateMods = ["FriendsForever", "FasterPathSpeed", "Sign Lock"];
            string modsCopyA = Path.Combine(tempRoot, "modsA");
            string modsCopyB = Path.Combine(tempRoot, "modsB");
            foreach (string folder in candidateMods)
            {
                string srcDir = Path.Combine(sourceModsRoot, folder);
                if (!Directory.Exists(srcDir))
                    throw new DirectoryNotFoundException(srcDir);
                CopyDir(srcDir, Path.Combine(modsCopyA, folder));
                CopyDir(srcDir, Path.Combine(modsCopyB, folder));
            }

            string[] dllsA = DiscoverModDlls(modsCopyA);
            string[] dllsB = DiscoverModDlls(modsCopyB);
            if (dllsA.Length != 3 || dllsB.Length != 3)
                throw new InvalidDataException($"Expected 3 test mods, found {dllsA.Length}/{dllsB.Length}");

            // Test 1: Cold miss rewrite + verify relative paths & 64-char full SHA-256 in .meta
            string cacheA = Path.Combine(tempRoot, "cacheA");
            Environment.SetEnvironmentVariable("SMAPI_REWRITE_CACHE_DIR", cacheA);
            string stamp;
            using (var loader = (IDisposable)Activator.CreateInstance(loaderType, Enum.ToObject(platformType, 0), monitor, false, true, false)!)
            {
                stamp = (string)loaderType.GetProperty("CurrentRewriteCacheStamp", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(loader)!;
                string f0 = dllsA[0];
                var mod0 = Activator.CreateInstance(metaType, Path.GetFileName(f0), Path.GetDirectoryName(f0), modsCopyA, null, null, false)!;
                loadMethod.Invoke(loader, [mod0, new FileInfo(f0), false]);
            }
            string[] metas = Directory.GetFiles(cacheA, "*.meta");
            if (metas.Length != 1)
                throw new InvalidDataException($"Expected 1 meta, found {metas.Length}");
            string[] metaLines = File.ReadAllLines(metas[0]);
            if (metaLines[0] != stamp || !metaLines[2].Contains('|'))
                throw new InvalidDataException("Invalid v5 meta format");
            string[] metaParts = metaLines[2].Split('|');
            if (metaParts.Length != 6 || Path.IsPathRooted(metaParts[0]) || metaParts[2].Length != 64 || (metaParts[3] == "1" && (metaParts[4].Contains('/') || metaParts[5].Length != 64)))
                throw new InvalidDataException($"Meta failed relative/SHA-256 check: {metaLines[2]}");
            Console.WriteLine("PASS T1: relative path + full SHA-256 metadata");

            // Test 2: Create seed from cacheA and install into cacheB against DIFFERENT root modsCopyB (portability)
            string seedPath = Path.Combine(tempRoot, "seed.zip");
            int packed = (int)createMethod.Invoke(null, [cacheA, modsCopyA, stamp, seedPath])!;
            if (packed != 1)
                throw new InvalidDataException($"Expected 1 packed meta, got {packed}");

            string cacheB = Path.Combine(tempRoot, "cacheB");
            object?[] instArgs = [seedPath, cacheB, modsCopyB, stamp, monitor, null];
            if (!(bool)installMethod.Invoke(null, instArgs)!)
                throw new InvalidDataException($"Portable seed install failed: {instArgs[5]}");
            Console.WriteLine($"PASS T2: portable seed install to different Mods root ({instArgs[5]})");

            // Test 3: Tampered seed archive (corrupt cached DLL inside zip) rejected & existing cacheB stays intact
            string badHashZip = Path.Combine(tempRoot, "bad-hash.zip");
            File.Copy(seedPath, badHashZip);
            using (var z = ZipFile.Open(badHashZip, ZipArchiveMode.Update))
            {
                var dllEntry = z.Entries.First(e => e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
                using var s = dllEntry.Open();
                s.Seek(0, SeekOrigin.Begin);
                s.WriteByte(0xFF);
            }
            instArgs = [badHashZip, cacheB, modsCopyB, stamp, monitor, null];
            if ((bool)installMethod.Invoke(null, instArgs)! || !((string)instArgs[5]!).Contains("hash-mismatch"))
                throw new InvalidDataException($"Expected hash-mismatch rejection, got {instArgs[5]}");
            if (!Directory.Exists(cacheB) || Directory.GetFiles(cacheB, "*.meta").Length != 1)
                throw new InvalidDataException("Existing cacheB was damaged after rejected seed!");
            Console.WriteLine($"PASS T3: tampered DLL in seed rejected ({instArgs[5]}), existing cache preserved");

            // Test 4: Wrong stamp in seed rejected
            instArgs = [seedPath, cacheB, modsCopyB, stamp + "|OLD", monitor, null];
            if ((bool)installMethod.Invoke(null, instArgs)! || (string)instArgs[5]! != "seed-stamp-mismatch")
                throw new InvalidDataException($"Expected seed-stamp-mismatch, got {instArgs[5]}");
            Console.WriteLine($"PASS T4: wrong stamp rejected ({instArgs[5]})");

            // Test 5: Zip-slip / path traversal rejected
            string slipZip = Path.Combine(tempRoot, "slip.zip");
            using (var z = ZipFile.Open(slipZip, ZipArchiveMode.Create))
            {
                var e = z.CreateEntry("../evil.meta");
                using var w = new StreamWriter(e.Open());
                w.WriteLine("x");
            }
            instArgs = [slipZip, cacheB, modsCopyB, stamp, monitor, null];
            if ((bool)installMethod.Invoke(null, instArgs)! || (string)instArgs[5]! != "seed-path-traversal")
                throw new InvalidDataException($"Expected seed-path-traversal, got {instArgs[5]}");
            Console.WriteLine($"PASS T5: zip-slip traversal rejected ({instArgs[5]})");

            // Test 6: Source mod changed after seed creation -> seed rejected
            string modsModified = Path.Combine(tempRoot, "modsModified");
            CopyDir(modsCopyB, modsModified);
            string modToAlter = DiscoverModDlls(modsModified)[0];
            using (var fs = new FileStream(modToAlter, FileMode.Append, FileAccess.Write))
                fs.WriteByte(0x00);
            string cacheMod = Path.Combine(tempRoot, "cacheMod");
            instArgs = [seedPath, cacheMod, modsModified, stamp, monitor, null];
            if ((bool)installMethod.Invoke(null, instArgs)! || (string)instArgs[5]! != "seed-source-hash-mismatch")
                throw new InvalidDataException($"Expected seed-source-hash-mismatch, got {instArgs[5]}");
            Console.WriteLine($"PASS T6: modified source mod DLL rejected ({instArgs[5]})");

            // Test 7: Runtime corrupted cached DLL falls back to Cecil rewrite cleanly (on mod #2)
            string cacheCorrupt = Path.Combine(tempRoot, "cacheCorrupt");
            Environment.SetEnvironmentVariable("SMAPI_REWRITE_CACHE_DIR", cacheCorrupt);
            string f1 = dllsA[1];
            using (var loader = (IDisposable)Activator.CreateInstance(loaderType, Enum.ToObject(platformType, 0), monitor, false, true, false)!)
            {
                var mod1 = Activator.CreateInstance(metaType, Path.GetFileName(f1), Path.GetDirectoryName(f1), modsCopyA, null, null, false)!;
                loadMethod.Invoke(loader, [mod1, new FileInfo(f1), false]);
            }
            // Corrupt the cached DLL for mod #2
            string cachedDll1 = Directory.GetFiles(cacheCorrupt, "*.dll").Single();
            byte[] corruptBytes = File.ReadAllBytes(cachedDll1);
            corruptBytes[0] ^= 0xFF;
            File.WriteAllBytes(cachedDll1, corruptBytes);
            var tryLoadMethod = loaderType.GetMethod("TryLoadFromRewriteCache", BindingFlags.NonPublic | BindingFlags.Instance)!;
            using (var loader = (IDisposable)Activator.CreateInstance(loaderType, Enum.ToObject(platformType, 0), monitor, false, true, false)!)
            {
                var mod1 = Activator.CreateInstance(metaType, Path.GetFileName(f1), Path.GetDirectoryName(f1), modsCopyA, null, null, false)!;
                object?[] tryArgs = [mod1, new FileInfo(f1), false, null, null];
                bool hit = (bool)tryLoadMethod.Invoke(loader, tryArgs)!;
                if (hit || (string)tryArgs[4]! != "cached-dll-hash-mismatch")
                    throw new InvalidDataException($"Expected cached-dll-hash-mismatch, got hit={hit} reason={tryArgs[4]}");
            }
            Console.WriteLine("PASS T7: corrupted cached DLL detected (cached-dll-hash-mismatch) -> fallback");

            // Test 8: assumeCompatible=false refuses BrokenCodeLoaded cached meta
            string meta1Path = Directory.GetFiles(cacheCorrupt, "*.meta").Single();
            string[] m1Lines = File.ReadAllLines(meta1Path);
            m1Lines[1] = "1"; // ModWarning.BrokenCodeLoaded = 1
            File.WriteAllLines(meta1Path, m1Lines);
            using (var loader = (IDisposable)Activator.CreateInstance(loaderType, Enum.ToObject(platformType, 0), monitor, false, true, false)!)
            {
                var mod1 = Activator.CreateInstance(metaType, Path.GetFileName(f1), Path.GetDirectoryName(f1), modsCopyA, null, null, false)!;
                object?[] tryArgs = [mod1, new FileInfo(f1), false, null, null];
                bool hit = (bool)tryLoadMethod.Invoke(loader, tryArgs)!;
                if (hit || (string)tryArgs[4]! != "broken-code-not-assumed")
                    throw new InvalidDataException($"Expected broken-code-not-assumed, got hit={hit} reason={tryArgs[4]}");
            }
            Console.WriteLine("PASS T8: BrokenCodeLoaded refused when assumeCompatible=false");

            // Test 9: Interrupted transaction recovery (.bak exists, target missing, stale .stage exists)
            string cacheRecover = Path.Combine(tempRoot, "cacheRecover");
            string bakDir = cacheRecover + ".bak";
            string staleStage = cacheRecover + ".stage.deadbeef";
            CopyDir(cacheB, bakDir);
            Directory.CreateDirectory(staleStage);
            File.WriteAllText(Path.Combine(staleStage, "partial.tmp"), "junk");
            Environment.SetEnvironmentVariable("SMAPI_REWRITE_CACHE_DIR", cacheRecover);
            using (var loader = (IDisposable)Activator.CreateInstance(loaderType, Enum.ToObject(platformType, 0), monitor, false, true, false)!)
            {
                if (!Directory.Exists(cacheRecover) || Directory.Exists(bakDir) || Directory.Exists(staleStage))
                    throw new InvalidDataException("Interrupted transaction recovery failed");
                if (Directory.GetFiles(cacheRecover, "*.meta").Length != 1)
                    throw new InvalidDataException("Recovered cache missing .meta");
            }
            Console.WriteLine("PASS T9: interrupted swap recovered (.bak restored, stale .stage cleaned)");

            Console.WriteLine("ALL_FAULT_TESTS_PASSED");
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static void InitModFixManager(Assembly smapiAsm, IMonitor monitor)
    {
        Type fixType = smapiAsm.GetType("StardewModdingAPI.Mobile.AndroidModFixManager", true)!;
        object manager = RuntimeHelpers.GetUninitializedObject(fixType);
        fixType.GetProperty("Instance")!.SetValue(null, manager);
        fixType.GetField("monitor")!.SetValue(manager, monitor);
        foreach (string fieldName in new[] { "OnRewriteModDictionary", "OnModLoadedRegistry" })
        {
            FieldInfo? f = fixType.GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null)
                f.SetValue(manager, Activator.CreateInstance(f.FieldType));
        }
    }

    private static string[] DiscoverModDlls(string modsRoot)
    {
        return Directory.GetFiles(modsRoot, "manifest.json", SearchOption.AllDirectories)
            .Select(m =>
            {
                Match match = Regex.Match(File.ReadAllText(m), "\"EntryDll\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                return match.Success ? Path.Combine(Path.GetDirectoryName(m)!, match.Groups[1].Value) : null;
            })
            .Where(p => p != null && File.Exists(p))
            .Select(p => Path.GetFullPath(p!))
            .OrderBy(p => Path.GetRelativePath(modsRoot, p), StringComparer.Ordinal)
            .ToArray();
    }

    private static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (string file in Directory.GetFiles(src))
            File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
        foreach (string dir in Directory.GetDirectories(src))
            CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
    }
}

internal sealed class BootMonitor : IMonitor
{
    public bool IsVerbose => false;
    public int CacheHits;
    public int CacheMisses;

    public void Log(string message, LogLevel level = LogLevel.Trace)
    {
        if (message.Contains("from Android rewrite cache", StringComparison.Ordinal))
            CacheHits++;
        else if (message.Contains("[RewriteCache] miss", StringComparison.Ordinal))
            CacheMisses++;

        if (message.Contains("[RewriteCache] summary", StringComparison.Ordinal)
            || message.Contains("Seed archive rejected", StringComparison.Ordinal)
            || level >= LogLevel.Warn)
            Console.WriteLine(message);
    }

    public void LogOnce(string message, LogLevel level = LogLevel.Trace) => this.Log(message, level);
    public void VerboseLog(string message) { }
    public void VerboseLog(ref VerboseLogStringHandler message) { }
}
