using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;
using StardewModdingAPI.Framework.Exceptions;
using StardewModdingAPI.Framework.ModLoading.Framework;
using StardewModdingAPI.Framework.ModLoading.Symbols;
using StardewModdingAPI.Metadata;
using StardewModdingAPI.Mobile;
using StardewModdingAPI.Toolkit.Framework.ModData;
using StardewModdingAPI.Toolkit.Utilities;

namespace StardewModdingAPI.Framework.ModLoading;

/// <summary>Preprocesses and loads mod assemblies.</summary>
internal class AssemblyLoader : IDisposable
{
    /*********
    ** Fields
    *********/
    /// <summary>Encapsulates monitoring and logging.</summary>
    private readonly IMonitor Monitor;

    /// <summary>The target game platform.</summary>
    private readonly Platform TargetPlatform;

    /// <summary>Whether to detect paranoid mode issues.</summary>
    private readonly bool ParanoidMode;

    /// <summary>Whether the heavy Cecil rewriting pipeline has been initialized.</summary>
    private bool CecilInitialized;

    /// <summary>Metadata for mapping assemblies to the current platform.</summary>
    private PlatformAssemblyMap? AssemblyMap;

    /// <summary>A type => assembly lookup for types which should be rewritten.</summary>
    private IDictionary<string, Assembly>? TypeAssemblies;

    /// <summary>A minimal assembly definition resolver which resolves references to known loaded assemblies.</summary>
    private readonly AssemblyDefinitionResolver AssemblyDefinitionResolver;

    /// <summary>Provides assembly symbol readers for Mono.Cecil.</summary>
    private readonly SymbolReaderProvider SymbolReaderProvider = new();

    /// <summary>Provides assembly symbol writers for Mono.Cecil.</summary>
    private readonly SymbolWriterProvider SymbolWriterProvider = new();

    /// <summary>The objects to dispose as part of this instance.</summary>
    private readonly HashSet<IDisposable> Disposables = [];

    /// <summary>The instruction finders and rewriters to apply.</summary>
    private IInstructionHandler[]? InstructionHandlers;

    /// <summary>Whether to rewrite mods for compatibility.</summary>
    private readonly bool RewriteMods;

    /// <summary>Whether to include more technical details about broken mods in the TRACE logs. This is mainly useful for creating compatibility rewriters.</summary>
    private readonly bool LogTechnicalDetailsForBrokenMods;

#if SMAPI_FOR_ANDROID
    private const string RewriteEngineVersion = "v5-coreclr-net11";
    private const string SeedManifestFileName = "seed-manifest.txt";
    private static readonly Lazy<string> RuntimeAssemblyFingerprint = new(ComputeRuntimeAssemblyFingerprint);

    /// <summary>Internal cache directory for pre-rewritten mod assemblies on Android.</summary>
    private readonly string? RewriteCacheDir;

    /// <summary>Fingerprint of the current SMAPI build, game assembly, and rewrite configuration to invalidate stale cached DLLs.</summary>
    private readonly string RewriteCacheStamp;

    private int RewriteCacheHits;
    private int RewriteCacheMisses;
    private long TotalRewriteElapsedMs;
    private readonly Dictionary<string, int> RewriteCacheMissReasons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (long Length, long Ticks, string Sha256)> WarmStatCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> CachedEntryTypeNames = new(StringComparer.OrdinalIgnoreCase);
    private bool WarmStatDirty;
    private bool EntryTypesDirty;

    internal string CurrentRewriteCacheStamp => this.RewriteCacheStamp;
    internal string? CurrentRewriteCacheDir => this.RewriteCacheDir;

    internal bool TryGetCachedEntryTypeName(Assembly assembly, out string? typeName)
    {
        string? name = assembly.GetName().Name;
        if (name != null && this.CachedEntryTypeNames.TryGetValue(name, out typeName))
            return true;
        typeName = null;
        return false;
    }

    internal void RememberEntryTypeName(Assembly assembly, string typeName)
    {
        string? name = assembly.GetName().Name;
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(typeName))
            return;
        if (!this.CachedEntryTypeNames.TryGetValue(name, out string? existing) || !string.Equals(existing, typeName, StringComparison.Ordinal))
        {
            this.CachedEntryTypeNames[name] = typeName;
            this.EntryTypesDirty = true;
        }
    }
#endif


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="targetPlatform">The current game platform.</param>
    /// <param name="monitor">Encapsulates monitoring and logging.</param>
    /// <param name="paranoidMode">Whether to detect paranoid mode issues.</param>
    /// <param name="rewriteMods">Whether to rewrite mods for compatibility.</param>
    /// <param name="logTechnicalDetailsForBrokenMods">Whether to include more technical details about broken mods in the TRACE logs. This is mainly useful for creating compatibility rewriters.</param>
    public AssemblyLoader(Platform targetPlatform, IMonitor monitor, bool paranoidMode, bool rewriteMods, bool logTechnicalDetailsForBrokenMods)
    {
        this.TargetPlatform = targetPlatform;
        this.ParanoidMode = paranoidMode;
        this.Monitor = monitor;
        this.RewriteMods = rewriteMods;
        this.LogTechnicalDetailsForBrokenMods = logTechnicalDetailsForBrokenMods;

        // init resolver (cheap; Cecil map + instruction handlers are initialized lazily on first cache miss)
        this.AssemblyDefinitionResolver = this.TrackForDisposal(new AssemblyDefinitionResolver());
        Constants.ConfigureAssemblyResolver(this.AssemblyDefinitionResolver);

#if SMAPI_FOR_ANDROID
        string? resolvedCacheDir = null;
        string? overrideDir = Environment.GetEnvironmentVariable("SMAPI_REWRITE_CACHE_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDir))
        {
            resolvedCacheDir = Path.GetFullPath(overrideDir);
        }
        else
        {
            resolvedCacheDir = TryGetAndroidCacheDir();
        }

        if (!string.IsNullOrEmpty(resolvedCacheDir))
        {
            try
            {
                RecoverInterruptedCacheSwap(resolvedCacheDir);
                Directory.CreateDirectory(resolvedCacheDir);
                this.RewriteCacheDir = resolvedCacheDir;
            }
            catch
            {
                this.RewriteCacheDir = null;
            }
        }

        this.RewriteCacheStamp = $"{RewriteEngineVersion}|{Constants.ApiVersionForAndroid}|{(rewriteMods ? 1 : 0)}|{(paranoidMode ? 1 : 0)}|{ComputeRuntimeAssemblyFingerprintCached(this.RewriteCacheDir)}";

        if (this.RewriteCacheDir != null)
        {
            this.TryInstallBundledSeedIfEmpty();
            this.LoadWarmStatAndEntryTypeCaches();
        }
#else
        this.EnsureCecilInitialized();
#endif
    }

    /// <summary>Lazily initialize the Mono.Cecil assembly map and instruction handlers (skipped completely when all mod DLLs hit the rewrite cache).</summary>
    private void EnsureCecilInitialized()
    {
        if (this.CecilInitialized)
            return;
        this.CecilInitialized = true;

        this.AssemblyMap = this.TrackForDisposal(Constants.GetAssemblyMap(this.TargetPlatform));

        // generate type => assembly lookup for types which should be rewritten
        this.TypeAssemblies = new Dictionary<string, Assembly>();
        foreach (Assembly assembly in this.AssemblyMap.Targets)
        {
            ModuleDefinition module = this.AssemblyMap.TargetModules[assembly];
            foreach (TypeDefinition type in module.GetTypes())
            {
                if (!type.IsPublic)
                    continue; // no need to rewrite
                if (type.Namespace.Contains("<"))
                    continue; // ignore assembly metadata
                this.TypeAssemblies[type.FullName] = assembly;
            }
        }

        // init rewriters
        Stopwatch? timer = null;
        if (this.LogTechnicalDetailsForBrokenMods)
        {
            timer = new();
            timer.Start();
        }
        this.InstructionHandlers = new InstructionMetadata().GetHandlers(this.ParanoidMode, this.RewriteMods, this.LogTechnicalDetailsForBrokenMods).ToArray();
        if (this.LogTechnicalDetailsForBrokenMods)
        {
            timer!.Stop();
            this.Monitor.Log($"[SMAPI] Initialized rewriters in {timer.ElapsedMilliseconds}ms");
        }
    }

    /// <summary>Preprocess and load an assembly.</summary>
    /// <param name="mod">The mod for which the assembly is being loaded.</param>
    /// <param name="assemblyFile">The assembly file.</param>
    /// <param name="assumeCompatible">Assume the mod is compatible, even if incompatible code is detected.</param>
    /// <returns>Returns the rewrite metadata for the preprocessed assembly.</returns>
    /// <exception cref="IncompatibleInstructionException">An incompatible CIL instruction was found while rewriting the assembly.</exception>
    public Assembly Load(IModMetadata mod, FileInfo assemblyFile, bool assumeCompatible)
    {
#if SMAPI_FOR_ANDROID
        if (this.TryLoadFromRewriteCache(mod, assemblyFile, assumeCompatible, out Assembly? cachedAssembly, out string missReason))
        {
            this.RewriteCacheHits++;
            return cachedAssembly!;
        }
        this.RewriteCacheMisses++;
        this.RewriteCacheMissReasons.TryGetValue(missReason, out int prevMissCount);
        this.RewriteCacheMissReasons[missReason] = prevMissCount + 1;
        Stopwatch rewriteTimer = Stopwatch.StartNew();
        Dictionary<string, (string FileName, string Sha256)> rewrittenOutputs = new(StringComparer.OrdinalIgnoreCase);
#endif
        this.EnsureCecilInitialized();

        // get referenced local assemblies
        AssemblyParseResult[] assemblies;
        {
            HashSet<string> visitedAssemblyNames = new( // don't try loading assemblies that are already loaded
                from assembly in AppDomain.CurrentDomain.GetAssemblies()
                let name = assembly.GetName().Name
                where name != null
                select name
            );
            assemblies = this.GetReferencedLocalAssemblies(assemblyFile, visitedAssemblyNames, this.AssemblyDefinitionResolver).ToArray();
        }

        // validate load
        if (!assemblies.Any() || assemblies[0].Status == AssemblyLoadStatus.Failed)
        {
            throw new SAssemblyLoadFailedException(!assemblyFile.Exists
                ? $"Could not load '{assemblyFile.FullName}' because it doesn't exist."
                : $"Could not load '{assemblyFile.FullName}'."
            );
        }
        if (assemblies.Last().Status == AssemblyLoadStatus.AlreadyLoaded) // mod assembly is last in dependency order
            throw new SAssemblyLoadFailedException($"Could not load '{assemblyFile.FullName}' because it was already loaded. Do you have two copies of this mod?");

        // rewrite & load assemblies in leaf-to-root order
        bool oneAssembly = assemblies.Length == 1;
        Assembly? lastAssembly = null;
        HashSet<string> loggedMessages = [];
        foreach (AssemblyParseResult assembly in assemblies)
        {
            if (!assembly.HasDefinition)
                continue;

            // rewrite assembly
            bool changed = this.RewriteAssembly(mod, assembly.Definition, loggedMessages, logPrefix: "      ");

            // detect broken assembly reference
            foreach (AssemblyNameReference reference in assembly.Definition.MainModule.AssemblyReferences)
            {
                if (!reference.Name.StartsWith("System.") && !this.IsAssemblyLoaded(reference))
                {
                    this.Monitor.LogOnce(loggedMessages, $"      Broken code in {assembly.File.Name}: reference to missing assembly '{reference.FullName}'.");
                    if (!assumeCompatible)
                        throw new IncompatibleInstructionException($"Found a reference to missing assembly '{reference.FullName}' while loading assembly {assembly.File.Name}.");
                    mod.SetWarning(ModWarning.BrokenCodeLoaded);
                    break;
                }
            }

#if SMAPI_FOR_ANDROID
            if (mod.Warnings != ModWarning.BrokenCodeLoaded)
            {
                AndroidModFixManager.Instance.TryRewriteMod(assembly, out bool hasRewriteMod, out var err);
                if (err != null)
                {
                    mod.SetWarning(ModWarning.BrokenCodeLoaded);
                }
                else if (hasRewriteMod)
                {
                    changed = true;
                }
            }

            if (EnsureIgnoresAccessChecksTo(assembly.Definition))
                changed = true;

            if (EnsureMobileMinigameMethods(assembly.Definition))
                changed = true;
#endif

            // load assembly
            if (changed)
            {
                if (!oneAssembly)
                    this.Monitor.Log($"      Loading assembly '{assembly.File.Name}' (rewritten)...");

#if SMAPI_FOR_ANDROID
                using MemoryStream outAssemblyStream = new();
                bool writeSymbols = Debugger.IsAttached;
                if (writeSymbols)
                {
                    using MemoryStream outSymbolStream = new();
                    assembly.Definition.Write(outAssemblyStream, new WriterParameters { WriteSymbols = true, SymbolStream = outSymbolStream, SymbolWriterProvider = this.SymbolWriterProvider });
                    byte[] bytes = outAssemblyStream.ToArray();
                    if (this.TrySaveAssemblyToCache(mod, assembly.File, bytes, out string? cachedFileName, out string? cachedSha256) != null && cachedFileName != null && cachedSha256 != null)
                        rewrittenOutputs[assembly.File.FullName] = (cachedFileName, cachedSha256);
                    lastAssembly = Assembly.Load(bytes, outSymbolStream.ToArray());
                }
                else
                {
                    assembly.Definition.Write(outAssemblyStream, new WriterParameters { WriteSymbols = false });
                    byte[] bytes = outAssemblyStream.ToArray();
                    string? cachedPath = this.TrySaveAssemblyToCache(mod, assembly.File, bytes, out string? cachedFileName, out string? cachedSha256);
                    if (cachedPath != null && cachedFileName != null && cachedSha256 != null)
                        rewrittenOutputs[assembly.File.FullName] = (cachedFileName, cachedSha256);
                    lastAssembly = cachedPath != null
                        ? Assembly.UnsafeLoadFrom(cachedPath)
                        : Assembly.Load(bytes);
                }
#else
                // load assembly
                using MemoryStream outAssemblyStream = new();
                using MemoryStream outSymbolStream = new();
                assembly.Definition.Write(outAssemblyStream, new WriterParameters { WriteSymbols = true, SymbolStream = outSymbolStream, SymbolWriterProvider = this.SymbolWriterProvider });
                byte[] bytes = outAssemblyStream.ToArray();
                lastAssembly = Assembly.Load(bytes, outSymbolStream.ToArray());
#endif
            }
            else
            {
                if (!oneAssembly)
                    this.Monitor.Log($"      Loading assembly '{assembly.File.Name}'...");
                lastAssembly = Assembly.UnsafeLoadFrom(assembly.File.FullName);
            }

            // track loaded assembly for definition resolution
            this.AssemblyDefinitionResolver.Add(assembly.Definition);
        }

        // throw if incompatibilities detected
        if (!assumeCompatible && mod.Warnings.HasFlag(ModWarning.BrokenCodeLoaded))
            throw new IncompatibleInstructionException();

#if SMAPI_FOR_ANDROID
        this.TrySaveModCacheMetadata(mod, assemblyFile, assemblies, rewrittenOutputs);
        rewriteTimer.Stop();
        long rewriteMs = rewriteTimer.ElapsedMilliseconds;
        this.TotalRewriteElapsedMs += rewriteMs;
        this.Monitor.Log($"      [RewriteCache] miss ({missReason}) for '{assemblyFile.Name}' — rewrote in {rewriteMs}ms.", LogLevel.Trace);
#endif

        // last assembly loaded is the root
        return lastAssembly!;
    }

#if SMAPI_FOR_ANDROID
    private static readonly string[] CoreClrAccessCheckTargets =
    [
        "StardewValley",
        "StardewValley.GameData",
        "MonoGame.Framework",
        "xTile",
        "StardewModdingAPI",
        "SMAPIGameLoader"
    ];

    /// <summary>Inject [assembly: IgnoresAccessChecksTo(...)] on CoreCLR so mods accessing non-public game/engine members work without runtime binary patches.</summary>
    private static bool EnsureIgnoresAccessChecksTo(AssemblyDefinition assembly)
    {
        const string attrNs = "System.Runtime.CompilerServices";
        const string attrName = "IgnoresAccessChecksToAttribute";
        const string attrFullName = attrNs + "." + attrName;

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CustomAttribute ca in assembly.CustomAttributes)
        {
            if (ca.AttributeType.FullName == attrFullName && ca.ConstructorArguments.Count == 1 && ca.ConstructorArguments[0].Value is string targetName)
                existing.Add(targetName);
        }

        List<string>? missing = null;
        foreach (string target in CoreClrAccessCheckTargets)
        {
            if (!existing.Contains(target))
                (missing ??= []).Add(target);
        }
        if (missing == null)
            return false;

        ModuleDefinition module = assembly.MainModule;
        MethodReference? ctorRef = null;

        TypeDefinition? attrType = module.GetType(attrFullName);
        if (attrType != null)
        {
            MethodDefinition? existingCtor = attrType.Methods.FirstOrDefault(m =>
                m.IsConstructor && !m.IsStatic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.String");
            if (existingCtor != null)
                ctorRef = existingCtor;
        }

        if (ctorRef == null)
        {
            TypeReference attrBase = module.ImportReference(typeof(Attribute));
            TypeReference stringType = module.TypeSystem.String;
            TypeReference voidType = module.TypeSystem.Void;

            attrType = new TypeDefinition(
                attrNs,
                attrName,
                Mono.Cecil.TypeAttributes.NotPublic | Mono.Cecil.TypeAttributes.Sealed | Mono.Cecil.TypeAttributes.BeforeFieldInit,
                attrBase
            );
            var ctor = new MethodDefinition(
                ".ctor",
                Mono.Cecil.MethodAttributes.Public | Mono.Cecil.MethodAttributes.HideBySig | Mono.Cecil.MethodAttributes.SpecialName | Mono.Cecil.MethodAttributes.RTSpecialName,
                voidType
            );
            ctor.Parameters.Add(new ParameterDefinition("assemblyName", Mono.Cecil.ParameterAttributes.None, stringType));
            ILProcessor il = ctor.Body.GetILProcessor();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, module.ImportReference(typeof(Attribute).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null)!));
            il.Emit(OpCodes.Ret);
            attrType.Methods.Add(ctor);
            module.Types.Add(attrType);
            ctorRef = ctor;
        }

        TypeReference strRef = module.TypeSystem.String;
        foreach (string target in missing)
        {
            var ca = new CustomAttribute(ctorRef);
            ca.ConstructorArguments.Add(new CustomAttributeArgument(strRef, target));
            assembly.CustomAttributes.Add(ca);
        }

        return true;
    }

    /// <summary>
    /// On Stardew Mobile, StardewValley.Minigames.IMinigame adds float GetForcedScaleFactor().
    /// Mono silently ignored missing interface methods until invoked, whereas CoreCLR throws TypeLoadException
    /// on GetDefinedTypes(). Inject public float GetForcedScaleFactor() => -1f into any PC mod type
    /// implementing IMinigame without it (e.g. Sword &amp; Sorcery's FinalePhase1Minigame / RPGMinigame).
    /// </summary>
    private static bool EnsureMobileMinigameMethods(AssemblyDefinition assembly)
    {
        const string minigameIface = "StardewValley.Minigames.IMinigame";
        const string methodName = "GetForcedScaleFactor";
        bool modified = false;

        ModuleDefinition module = assembly.MainModule;
        foreach (TypeDefinition type in module.GetTypes())
        {
            if (type.IsInterface || type.IsAbstract || !type.HasInterfaces)
                continue;

            bool implementsMinigame = false;
            foreach (InterfaceImplementation iface in type.Interfaces)
            {
                if (iface.InterfaceType.FullName == minigameIface)
                {
                    implementsMinigame = true;
                    break;
                }
            }
            if (!implementsMinigame)
                continue;

            bool hasMethod = false;
            foreach (MethodDefinition m in type.Methods)
            {
                if ((m.Name == methodName || m.Name.EndsWith("." + methodName, StringComparison.Ordinal)) && m.Parameters.Count == 0)
                {
                    hasMethod = true;
                    break;
                }
            }
            if (hasMethod)
                continue;

            var stub = new MethodDefinition(
                methodName,
                Mono.Cecil.MethodAttributes.Public | Mono.Cecil.MethodAttributes.Final | Mono.Cecil.MethodAttributes.HideBySig | Mono.Cecil.MethodAttributes.NewSlot | Mono.Cecil.MethodAttributes.Virtual,
                module.TypeSystem.Single
            );
            ILProcessor il = stub.Body.GetILProcessor();
            il.Emit(OpCodes.Ldc_R4, -1f);
            il.Emit(OpCodes.Ret);
            type.Methods.Add(stub);
            modified = true;
        }

        return modified;
    }

    private static string ResolveGameDataAssemblyPath()
    {
        string path = typeof(StardewValley.GameData.Objects.ObjectData).Assembly.Location;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            path = Path.Combine(EarlyConstants.GamePath, "StardewValley.GameData.dll");
        return path;
    }

    private static string ComputeRuntimeAssemblyFingerprintCached(string? cacheDir)
    {
        // Hash StardewValley.GameData.dll (never rewritten by GameCloner, byte-identical between
        // build machine and Android devices) + StardewModdingAPI.dll + Game1 assembly version so
        // prebuilt boot-seed.zip matches every Android device 100% deterministically.
        string gameDataPath = ResolveGameDataAssemblyPath();
        string smapiPath = typeof(AssemblyLoader).Assembly.Location;
        string gameVer = typeof(StardewValley.Game1).Assembly.GetName().Version?.ToString() ?? "0";

        if (!string.IsNullOrEmpty(cacheDir) && !string.IsNullOrEmpty(gameDataPath) && File.Exists(gameDataPath)
            && !string.IsNullOrEmpty(smapiPath) && File.Exists(smapiPath))
        {
            try
            {
                var gfi = new FileInfo(gameDataPath);
                var sfi = new FileInfo(smapiPath);
                string stampFile = Path.Combine(cacheDir, "runtime-fingerprint-v2.txt");
                if (File.Exists(stampFile))
                {
                    string[] p = File.ReadAllText(stampFile).Trim().Split('|');
                    if (p.Length == 7
                        && p[0] == gameVer
                        && long.TryParse(p[1], out long gl) && gl == gfi.Length
                        && long.TryParse(p[2], out long gt) && gt == gfi.LastWriteTimeUtc.Ticks
                        && long.TryParse(p[3], out long sl) && sl == sfi.Length
                        && long.TryParse(p[4], out long st) && st == sfi.LastWriteTimeUtc.Ticks
                        && p[5].Length == 64 && p[6].Length == 64)
                    {
                        return $"{gameVer}|{p[5]}|{p[6]}";
                    }
                }

                string gHash = ComputeFullSha256(gameDataPath);
                string sHash = ComputeFullSha256(smapiPath);
                try
                {
                    File.WriteAllText(stampFile + ".tmp", $"{gameVer}|{gfi.Length}|{gfi.LastWriteTimeUtc.Ticks}|{sfi.Length}|{sfi.LastWriteTimeUtc.Ticks}|{gHash}|{sHash}");
                    File.Move(stampFile + ".tmp", stampFile, overwrite: true);
                }
                catch { }
                return $"{gameVer}|{gHash}|{sHash}";
            }
            catch { }
        }

        return RuntimeAssemblyFingerprint.Value;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static string? TryGetAndroidCacheDir()
    {
        try
        {
            string? cacheBase = Android.App.Application.Context?.CacheDir?.AbsolutePath;
            if (!string.IsNullOrEmpty(cacheBase))
                return Path.Combine(cacheBase, "smapi-rewritten-v1");
        }
        catch { }
        return null;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static Stream? TryOpenBundledSeedAsset()
    {
        try
        {
            return Android.App.Application.Context?.Assets?.Open("bundle/boot-seed.zip");
        }
        catch
        {
            return null;
        }
    }

    private void TryInstallBundledSeedIfEmpty()
    {
        if (this.RewriteCacheDir == null)
            return;
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SMAPI_REWRITE_CACHE_DIR")))
            return;

        try
        {
            // Only attempt bundled seed installation when cache has no matching .meta files (fresh install / post-update).
            bool hasCurrentMeta = false;
            foreach (string metaFile in Directory.EnumerateFiles(this.RewriteCacheDir, "*.meta"))
            {
                using var sr = new StreamReader(metaFile);
                if (string.Equals(sr.ReadLine(), this.RewriteCacheStamp, StringComparison.Ordinal))
                {
                    hasCurrentMeta = true;
                    break;
                }
            }
            if (hasCurrentMeta)
                return;

            string tmpZip = Path.Combine(this.RewriteCacheDir, ".bundled-boot-seed.zip");
            try
            {
                using Stream? seedStream = TryOpenBundledSeedAsset();
                if (seedStream == null)
                    return;
                using (var fs = new FileStream(tmpZip, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                    seedStream.CopyTo(fs);

                if (TryInstallSeedArchive(tmpZip, this.RewriteCacheDir, EarlyConstants.AndroidModsPath, this.RewriteCacheStamp, this.Monitor, out string reason))
                    this.Monitor.Log("[RewriteCache] Installed bundled boot-seed.zip (verified full SHA-256).", LogLevel.Trace);
                else
                    this.Monitor.Log($"[RewriteCache] Skipped bundled boot-seed.zip ({reason}).", LogLevel.Trace);
            }
            catch
            {
                // Asset may not exist in Dev builds; fall back cleanly to normal Cecil rewrite
            }
            finally
            {
                try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
            }
        }
        catch { }
    }

    private void LoadWarmStatAndEntryTypeCaches()
    {
        if (this.RewriteCacheDir == null)
            return;

        try
        {
            string statPath = Path.Combine(this.RewriteCacheDir, "warm-stat-v1.txt");
            if (File.Exists(statPath))
            {
                string[] lines = File.ReadAllLines(statPath);
                if (lines.Length > 1 && string.Equals(lines[0], this.RewriteCacheStamp, StringComparison.Ordinal))
                {
                    for (int i = 1; i < lines.Length; i++)
                    {
                        string[] p = lines[i].Split('|');
                        if (p.Length == 4 && long.TryParse(p[1], out long len) && long.TryParse(p[2], out long ticks) && p[3].Length == 64)
                            this.WarmStatCache[p[0]] = (len, ticks, p[3]);
                    }
                }
            }
        }
        catch { }

        try
        {
            string entryPath = Path.Combine(this.RewriteCacheDir, "entry-types-v1.txt");
            if (File.Exists(entryPath))
            {
                string[] lines = File.ReadAllLines(entryPath);
                if (lines.Length > 1 && string.Equals(lines[0], this.RewriteCacheStamp, StringComparison.Ordinal))
                {
                    for (int i = 1; i < lines.Length; i++)
                    {
                        int bar = lines[i].IndexOf('|');
                        if (bar > 0 && bar + 1 < lines[i].Length)
                            this.CachedEntryTypeNames[lines[i][..bar]] = lines[i][(bar + 1)..];
                    }
                }
            }
        }
        catch { }
    }

    private void SaveWarmStatAndEntryTypeCaches()
    {
        if (this.RewriteCacheDir == null)
            return;

        if (this.WarmStatDirty && this.WarmStatCache.Count > 0)
        {
            try
            {
                string statPath = Path.Combine(this.RewriteCacheDir, "warm-stat-v1.txt");
                var lines = new List<string>(this.WarmStatCache.Count + 1) { this.RewriteCacheStamp };
                foreach (var kv in this.WarmStatCache)
                    lines.Add($"{kv.Key}|{kv.Value.Length}|{kv.Value.Ticks}|{kv.Value.Sha256}");
                File.WriteAllLines(statPath + ".tmp", lines);
                File.Move(statPath + ".tmp", statPath, overwrite: true);
                this.WarmStatDirty = false;
            }
            catch { }
        }

        if (this.EntryTypesDirty && this.CachedEntryTypeNames.Count > 0)
        {
            try
            {
                string entryPath = Path.Combine(this.RewriteCacheDir, "entry-types-v1.txt");
                var lines = new List<string>(this.CachedEntryTypeNames.Count + 1) { this.RewriteCacheStamp };
                foreach (var kv in this.CachedEntryTypeNames)
                    lines.Add($"{kv.Key}|{kv.Value}");
                File.WriteAllLines(entryPath + ".tmp", lines);
                File.Move(entryPath + ".tmp", entryPath, overwrite: true);
                this.EntryTypesDirty = false;
            }
            catch { }
        }
    }

    private string GetOrComputeVerifiedSha256(FileInfo file)
    {
        string full = file.FullName;
        long len = file.Length;
        long ticks = file.LastWriteTimeUtc.Ticks;
        if (this.WarmStatCache.TryGetValue(full, out var entry)
            && entry.Length == len && entry.Ticks == ticks)
        {
            return entry.Sha256;
        }

        string sha = ComputeFullSha256(full);
        this.WarmStatCache[full] = (len, ticks, sha);
        this.WarmStatDirty = true;
        return sha;
    }

    private static string ComputeRuntimeAssemblyFingerprint()
    {
        string gameDataPath = ResolveGameDataAssemblyPath();
        string smapiPath = typeof(AssemblyLoader).Assembly.Location;
        string gameVer = typeof(StardewValley.Game1).Assembly.GetName().Version?.ToString() ?? "0";

        string gameHash = !string.IsNullOrEmpty(gameDataPath) && File.Exists(gameDataPath)
            ? ComputeFullSha256(gameDataPath)
            : "unknown-game";
        string smapiHash = !string.IsNullOrEmpty(smapiPath) && File.Exists(smapiPath)
            ? ComputeFullSha256(smapiPath)
            : "unknown-smapi";
        return $"{gameVer}|{gameHash}|{smapiHash}";
    }

    internal static string ComputeFullSha256(string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    private static string? TryGetRelativePathUnderRoot(string rootDir, string filePath)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(filePath))
            return null;

        string fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string fullFile = Path.GetFullPath(filePath);
        string rootPrefix = fullRoot + Path.DirectorySeparatorChar;
        if (!fullFile.StartsWith(rootPrefix, StringComparison.Ordinal))
            return null;

        string rel = fullFile[rootPrefix.Length..].Replace('\\', '/');
        return IsSafeRelativePath(rel) ? rel : null;
    }

    private static bool IsSafeRelativePath(string relPath)
    {
        if (string.IsNullOrWhiteSpace(relPath) || Path.IsPathRooted(relPath) || relPath.Contains('\0'))
            return false;
        if (relPath.StartsWith('/') || relPath.StartsWith('\\'))
            return false;

        foreach (string seg in relPath.Split('/', '\\'))
        {
            if (seg.Length == 0 || seg == "." || seg == "..")
                return false;
        }
        return true;
    }

    private static string? TryResolvePathUnderRoot(string rootDir, string relPath)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || !IsSafeRelativePath(relPath))
            return null;

        string fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string candidate = Path.GetFullPath(Path.Combine(fullRoot, relPath.Replace('/', Path.DirectorySeparatorChar)));
        string rootPrefix = fullRoot + Path.DirectorySeparatorChar;
        return candidate.StartsWith(rootPrefix, StringComparison.Ordinal) ? candidate : null;
    }

    private static bool IsSafeFlatFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Contains('\0'))
            return false;
        if (fileName.IndexOfAny(['/', '\\']) >= 0)
            return false;
        if (fileName is "." or ".." || fileName.Contains("..", StringComparison.Ordinal))
            return false;
        return string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal);
    }

    private static void RecoverInterruptedCacheSwap(string targetCacheDir)
    {
        string fullTarget = Path.GetFullPath(targetCacheDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? parentDir = Path.GetDirectoryName(fullTarget);
        string baseName = Path.GetFileName(fullTarget);
        string backupDir = fullTarget + ".bak";

        if (!Directory.Exists(fullTarget) && Directory.Exists(backupDir))
        {
            Directory.Move(backupDir, fullTarget);
        }
        else if (Directory.Exists(fullTarget) && Directory.Exists(backupDir))
        {
            try { Directory.Delete(backupDir, recursive: true); } catch { }
        }

        if (!string.IsNullOrEmpty(parentDir) && Directory.Exists(parentDir))
        {
            foreach (string staleStage in Directory.EnumerateDirectories(parentDir, baseName + ".stage.*"))
            {
                try { Directory.Delete(staleStage, recursive: true); } catch { }
            }
        }
    }

    private static string GetCacheKey(IModMetadata mod, FileInfo file)
    {
        string identity = TryGetRelativePathUnderRoot(mod.RootPath, file.FullName) ?? file.FullName;
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        string hex = Convert.ToHexString(hash, 0, 8);
        string safeName = Path.GetFileNameWithoutExtension(file.Name);
        return $"{safeName}_{hex}";
    }

    private string? TrySaveAssemblyToCache(IModMetadata mod, FileInfo sourceFile, byte[] rewrittenBytes, out string? cachedFileName, out string? cachedSha256)
    {
        cachedFileName = null;
        cachedSha256 = null;
        if (this.RewriteCacheDir == null)
            return null;

        try
        {
            string key = GetCacheKey(mod, sourceFile);
            string fileName = key + ".dll";
            string dllPath = Path.Combine(this.RewriteCacheDir, fileName);
            string tmpPath = dllPath + ".tmp";
            File.WriteAllBytes(tmpPath, rewrittenBytes);
            File.Move(tmpPath, dllPath, overwrite: true);
            cachedFileName = fileName;
            cachedSha256 = Convert.ToHexString(SHA256.HashData(rewrittenBytes));
            return dllPath;
        }
        catch
        {
            return null;
        }
    }

    private void TrySaveModCacheMetadata(IModMetadata mod, FileInfo rootFile, AssemblyParseResult[] assemblies, Dictionary<string, (string FileName, string Sha256)> rewrittenOutputs)
    {
        if (this.RewriteCacheDir == null)
            return;

        try
        {
            string key = GetCacheKey(mod, rootFile);
            string metaPath = Path.Combine(this.RewriteCacheDir, key + ".meta");
            var lines = new List<string>
            {
                this.RewriteCacheStamp,
                ((int)mod.Warnings).ToString()
            };

            foreach (AssemblyParseResult asm in assemblies)
            {
                if (!asm.HasDefinition)
                    continue;

                string? relSource = TryGetRelativePathUnderRoot(mod.RootPath, asm.File.FullName);
                if (relSource == null)
                    return; // do not cache assemblies outside the allowed mods root

                string sourceSha = ComputeFullSha256(asm.File.FullName);
                bool isRewritten = rewrittenOutputs.TryGetValue(asm.File.FullName, out var output);
                string cachedName = isRewritten ? output.FileName : string.Empty;
                string cachedSha = isRewritten ? output.Sha256 : string.Empty;
                // Format v5: relSourcePath|length|sourceFullSha256|isRewritten|cachedDllFileName|cachedDllFullSha256
                lines.Add($"{relSource}|{asm.File.Length}|{sourceSha}|{(isRewritten ? 1 : 0)}|{cachedName}|{cachedSha}");
            }

            string tmpPath = metaPath + ".tmp";
            File.WriteAllLines(tmpPath, lines);
            File.Move(tmpPath, metaPath, overwrite: true);
        }
        catch
        {
            // non-fatal; next boot will simply rewrite normally
        }
    }

    private bool TryLoadFromRewriteCache(IModMetadata mod, FileInfo rootFile, bool assumeCompatible, out Assembly? loadedRoot, out string missReason)
    {
        loadedRoot = null;
        missReason = "unknown";
        if (this.RewriteCacheDir == null)
        {
            missReason = "cache-disabled";
            return false;
        }
        if (!rootFile.Exists)
        {
            missReason = "source-missing";
            return false;
        }

        try
        {
            string key = GetCacheKey(mod, rootFile);
            string metaPath = Path.Combine(this.RewriteCacheDir, key + ".meta");
            if (!File.Exists(metaPath))
            {
                missReason = "meta-missing";
                return false;
            }

            string[] lines = File.ReadAllLines(metaPath);
            if (lines.Length < 3)
            {
                missReason = "meta-invalid";
                return false;
            }
            if (!string.Equals(lines[0], this.RewriteCacheStamp, StringComparison.Ordinal))
            {
                missReason = "stamp-mismatch";
                return false;
            }

            if (!int.TryParse(lines[1], out int rawWarnings))
            {
                missReason = "meta-invalid";
                return false;
            }
            ModWarning savedWarnings = (ModWarning)rawWarnings;
            if (!assumeCompatible && savedWarnings.HasFlag(ModWarning.BrokenCodeLoaded))
            {
                missReason = "broken-code-not-assumed";
                return false;
            }

            var entries = new List<(FileInfo src, string loadPath)>(lines.Length - 2);
            for (int i = 2; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('|');
                if (parts.Length != 6)
                {
                    missReason = "format-invalid";
                    return false;
                }

                string? resolvedSrc = TryResolvePathUnderRoot(mod.RootPath, parts[0]);
                if (resolvedSrc == null)
                {
                    missReason = "path-invalid";
                    return false;
                }

                var src = new FileInfo(resolvedSrc);
                if (!src.Exists)
                {
                    missReason = "source-missing";
                    return false;
                }
                if (!long.TryParse(parts[1], out long expectedLength) || src.Length != expectedLength)
                {
                    missReason = "source-size-mismatch";
                    return false;
                }
                if (!string.Equals(this.GetOrComputeVerifiedSha256(src), parts[2], StringComparison.OrdinalIgnoreCase))
                {
                    missReason = "source-hash-mismatch";
                    return false;
                }

                bool isRewritten = parts[3] == "1";
                string loadPath;
                if (isRewritten)
                {
                    string cachedFileName = parts[4];
                    string expectedCachedSha = parts[5];
                    if (!IsSafeFlatFileName(cachedFileName) || expectedCachedSha.Length != 64)
                    {
                        missReason = "cached-dll-invalid";
                        return false;
                    }

                    string? resolvedCached = TryResolvePathUnderRoot(this.RewriteCacheDir, cachedFileName);
                    if (resolvedCached == null || !File.Exists(resolvedCached))
                    {
                        missReason = "cached-dll-missing";
                        return false;
                    }
                    var cachedFi = new FileInfo(resolvedCached);
                    if (!string.Equals(this.GetOrComputeVerifiedSha256(cachedFi), expectedCachedSha, StringComparison.OrdinalIgnoreCase))
                    {
                        missReason = "cached-dll-hash-mismatch";
                        return false;
                    }
                    loadPath = resolvedCached;
                }
                else
                {
                    loadPath = src.FullName;
                }

                entries.Add((src, loadPath));
            }

            if (entries.Count == 0)
            {
                missReason = "meta-empty";
                return false;
            }

            if (!string.Equals(Path.GetFullPath(entries[^1].src.FullName), Path.GetFullPath(rootFile.FullName), StringComparison.Ordinal))
            {
                missReason = "root-mismatch";
                return false;
            }

            // Load assemblies in leaf-to-root order, avoiding duplicates
            HashSet<string> alreadyLoaded = new(
                AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetName().Name)
                    .Where(n => n != null)!,
                StringComparer.OrdinalIgnoreCase
            );

            Assembly? last = null;
            foreach (var (src, loadPath) in entries)
            {
                // Make this directory searchable in case a later uncached mod resolves against it
                if (!string.IsNullOrEmpty(src.DirectoryName))
                    this.AssemblyDefinitionResolver.TryAddSearchDirectory(src.DirectoryName);

                string simpleName = Path.GetFileNameWithoutExtension(src.Name);
                if (alreadyLoaded.Contains(simpleName))
                {
                    if (ReferenceEquals(src, entries[^1].src))
                    {
                        missReason = "duplicate-root";
                        return false; // let normal path report duplicate mod error
                    }
                    continue;
                }

                last = Assembly.UnsafeLoadFrom(loadPath);
                string? loadedName = last.GetName().Name;
                if (loadedName != null)
                    alreadyLoaded.Add(loadedName);
            }

            if (last == null)
            {
                missReason = "load-empty";
                return false;
            }

            // Replay saved warnings only after cache validation and load succeed
            if (savedWarnings != ModWarning.None)
                mod.SetWarning(savedWarnings);

            this.Monitor.Log($"      Loaded '{rootFile.Name}' from Android rewrite cache.");
            loadedRoot = last;
            missReason = "hit";
            return true;
        }
        catch (Exception ex)
        {
            missReason = $"exception:{ex.GetType().Name}";
            return false;
        }
    }

    /// <summary>Package a verified rewrite cache directory into a portable seed archive with full SHA-256 manifest.</summary>
    internal static int CreateSeedArchive(string sourceCacheDir, string modsRootPath, string expectedStamp, string outputZipPath)
    {
        if (!Directory.Exists(sourceCacheDir))
            throw new DirectoryNotFoundException(sourceCacheDir);

        string tmpZip = outputZipPath + ".tmp";
        File.Delete(tmpZip);
        try
        {
            var manifestLines = new List<string> { $"SEED_V1|{expectedStamp}" };
            var filesToPack = Directory.EnumerateFiles(sourceCacheDir)
                .Where(p => p.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                .OrderBy(Path.GetFileName, StringComparer.Ordinal)
                .ToArray();

            int metaCount = 0;
            using (var zip = ZipFile.Open(tmpZip, ZipArchiveMode.Create))
            {
                foreach (string fullPath in filesToPack)
                {
                    string fileName = Path.GetFileName(fullPath);
                    if (!IsSafeFlatFileName(fileName))
                        continue;

                    if (fileName.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] lines = File.ReadAllLines(fullPath);
                        if (lines.Length < 3 || !string.Equals(lines[0], expectedStamp, StringComparison.Ordinal))
                            throw new InvalidDataException($"Stale or invalid metadata '{fileName}'.");
                        // Ensure all entries reference files inside modsRootPath
                        for (int i = 2; i < lines.Length; i++)
                        {
                            string[] parts = lines[i].Split('|');
                            if (parts.Length != 6 || TryResolvePathUnderRoot(modsRootPath, parts[0]) == null)
                                throw new InvalidDataException($"Invalid path in '{fileName}'.");
                        }
                        metaCount++;
                    }

                    var fi = new FileInfo(fullPath);
                    string sha = ComputeFullSha256(fullPath);
                    manifestLines.Add($"{fileName}|{fi.Length}|{sha}");
                    zip.CreateEntryFromFile(fullPath, fileName, CompressionLevel.Optimal);
                }

                ZipArchiveEntry manifestEntry = zip.CreateEntry(SeedManifestFileName, CompressionLevel.Optimal);
                using var writer = new StreamWriter(manifestEntry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                foreach (string line in manifestLines)
                    writer.WriteLine(line);
            }

            File.Move(tmpZip, outputZipPath, overwrite: true);
            return metaCount;
        }
        catch
        {
            try { File.Delete(tmpZip); } catch { }
            throw;
        }
    }

    /// <summary>
    /// Extract, verify (manifest + stamp + full SHA-256 of every source mod DLL and rewritten DLL),
    /// and atomically activate a rewrite-cache seed archive. Leaves any existing cache intact on failure.
    /// </summary>
    internal static bool TryInstallSeedArchive(
        string seedZipPath,
        string targetCacheDir,
        string modsRootPath,
        string expectedStamp,
        IMonitor? monitor,
        out string reason)
    {
        reason = "unknown";
        if (string.IsNullOrWhiteSpace(seedZipPath) || !File.Exists(seedZipPath))
        {
            reason = "seed-missing";
            return false;
        }

        string fullTarget = Path.GetFullPath(targetCacheDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        RecoverInterruptedCacheSwap(fullTarget);

        string stagingDir = fullTarget + ".stage." + Guid.NewGuid().ToString("N");
        string backupDir = fullTarget + ".bak";

        try
        {
            Directory.CreateDirectory(stagingDir);
            var extractedFiles = new HashSet<string>(StringComparer.Ordinal);

            // 1. Safe flat extraction into staging directory
            using (ZipArchive zip = ZipFile.OpenRead(seedZipPath))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name) || entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                    {
                        reason = "seed-invalid-entry";
                        return false;
                    }
                    if (!string.Equals(entry.FullName, entry.Name, StringComparison.Ordinal) || !IsSafeFlatFileName(entry.Name))
                    {
                        reason = "seed-path-traversal";
                        return false;
                    }
                    bool allowed = string.Equals(entry.Name, SeedManifestFileName, StringComparison.Ordinal)
                        || entry.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)
                        || entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
                    if (!allowed)
                    {
                        reason = "seed-unexpected-file";
                        return false;
                    }
                    if (!extractedFiles.Add(entry.Name))
                    {
                        reason = "seed-duplicate-entry";
                        return false;
                    }

                    string? destPath = TryResolvePathUnderRoot(stagingDir, entry.Name);
                    if (destPath == null)
                    {
                        reason = "seed-path-traversal";
                        return false;
                    }
                    entry.ExtractToFile(destPath, overwrite: false);
                }
            }

            // 2. Verify seed-manifest.txt and full SHA-256 of every staged artifact
            string manifestPath = Path.Combine(stagingDir, SeedManifestFileName);
            if (!File.Exists(manifestPath))
            {
                reason = "seed-manifest-missing";
                return false;
            }

            string[] manifestLines = File.ReadAllLines(manifestPath);
            if (manifestLines.Length < 2 || !string.Equals(manifestLines[0], $"SEED_V1|{expectedStamp}", StringComparison.Ordinal))
            {
                reason = "seed-stamp-mismatch";
                return false;
            }

            var stagedHashes = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 1; i < manifestLines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(manifestLines[i]))
                    continue;
                string[] parts = manifestLines[i].Split('|');
                if (parts.Length != 3 || !IsSafeFlatFileName(parts[0]) || !long.TryParse(parts[1], out long expectedLen) || parts[2].Length != 64)
                {
                    reason = "seed-manifest-invalid";
                    return false;
                }
                string? stagedPath = TryResolvePathUnderRoot(stagingDir, parts[0]);
                if (stagedPath == null || !File.Exists(stagedPath))
                {
                    reason = "seed-file-missing";
                    return false;
                }
                var fi = new FileInfo(stagedPath);
                if (fi.Length != expectedLen)
                {
                    reason = "seed-file-size-mismatch";
                    return false;
                }
                string actualSha = ComputeFullSha256(stagedPath);
                if (!string.Equals(actualSha, parts[2], StringComparison.OrdinalIgnoreCase))
                {
                    reason = "seed-file-hash-mismatch";
                    return false;
                }
                if (!stagedHashes.TryAdd(parts[0], actualSha))
                {
                    reason = "seed-manifest-duplicate";
                    return false;
                }
            }

            // Reject any unmanifested file in staging
            foreach (string fileName in extractedFiles)
            {
                if (!string.Equals(fileName, SeedManifestFileName, StringComparison.Ordinal) && !stagedHashes.ContainsKey(fileName))
                {
                    reason = "seed-unlisted-file";
                    return false;
                }
            }

            // 3. Cross-verify every .meta in staging against actual mod DLLs in modsRootPath and staged rewritten DLLs
            int verifiedMetaCount = 0;
            var sourceHashMemo = new Dictionary<string, (long Length, string Sha256)>(StringComparer.Ordinal);
            foreach (string fileName in stagedHashes.Keys)
            {
                if (!fileName.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    continue;

                string[] lines = File.ReadAllLines(Path.Combine(stagingDir, fileName));
                if (lines.Length < 3 || !string.Equals(lines[0], expectedStamp, StringComparison.Ordinal) || !int.TryParse(lines[1], out _))
                {
                    reason = "seed-meta-invalid";
                    return false;
                }

                for (int i = 2; i < lines.Length; i++)
                {
                    string[] parts = lines[i].Split('|');
                    if (parts.Length != 6 || !long.TryParse(parts[1], out long expectedSrcLen) || parts[2].Length != 64)
                    {
                        reason = "seed-meta-format";
                        return false;
                    }

                    string? resolvedSrc = TryResolvePathUnderRoot(modsRootPath, parts[0]);
                    if (resolvedSrc == null || !File.Exists(resolvedSrc))
                    {
                        reason = "seed-source-missing";
                        return false;
                    }
                    if (!sourceHashMemo.TryGetValue(resolvedSrc, out var srcInfo))
                    {
                        var srcFi = new FileInfo(resolvedSrc);
                        srcInfo = (srcFi.Length, ComputeFullSha256(resolvedSrc));
                        sourceHashMemo[resolvedSrc] = srcInfo;
                    }
                    if (srcInfo.Length != expectedSrcLen || !string.Equals(srcInfo.Sha256, parts[2], StringComparison.OrdinalIgnoreCase))
                    {
                        reason = "seed-source-hash-mismatch";
                        return false;
                    }

                    if (parts[3] == "1")
                    {
                        string cachedDllName = parts[4];
                        string expectedCachedSha = parts[5];
                        if (!IsSafeFlatFileName(cachedDllName)
                            || !stagedHashes.TryGetValue(cachedDllName, out string? actualCachedSha)
                            || !string.Equals(actualCachedSha, expectedCachedSha, StringComparison.OrdinalIgnoreCase))
                        {
                            reason = "seed-output-hash-mismatch";
                            return false;
                        }
                    }
                }
                verifiedMetaCount++;
            }

            if (verifiedMetaCount == 0)
            {
                reason = "seed-empty";
                return false;
            }

            // 4. Atomic swap with rollback on failure
            bool movedOld = false;
            if (Directory.Exists(fullTarget))
            {
                if (Directory.Exists(backupDir))
                    Directory.Delete(backupDir, recursive: true);
                Directory.Move(fullTarget, backupDir);
                movedOld = true;
            }

            try
            {
                Directory.Move(stagingDir, fullTarget);
            }
            catch
            {
                if (movedOld && Directory.Exists(backupDir) && !Directory.Exists(fullTarget))
                {
                    try { Directory.Move(backupDir, fullTarget); } catch { }
                }
                throw;
            }

            if (movedOld && Directory.Exists(backupDir))
            {
                try { Directory.Delete(backupDir, recursive: true); } catch { }
            }

            reason = $"ok:{verifiedMetaCount}";
            monitor?.Log($"[RewriteCache] Installed verified seed archive ({verifiedMetaCount} mod entries).", LogLevel.Trace);
            return true;
        }
        catch (Exception ex)
        {
            reason = $"exception:{ex.GetType().Name}";
            monitor?.Log($"[RewriteCache] Seed archive rejected ({reason}); falling back to normal rewrite.", LogLevel.Warn);
            return false;
        }
        finally
        {
            if (Directory.Exists(stagingDir))
            {
                try { Directory.Delete(stagingDir, recursive: true); } catch { }
            }
        }
    }
#endif

    /// <summary>Get whether an assembly is loaded.</summary>
    /// <param name="reference">The assembly name reference.</param>
    public bool IsAssemblyLoaded(AssemblyNameReference reference)
    {
        try
        {
            _ = this.AssemblyDefinitionResolver.Resolve(reference);
            return true;
        }
        catch (AssemblyResolutionException)
        {
            return false;
        }
    }

    /// <summary>Resolve an assembly by its name.</summary>
    /// <param name="name">The assembly name.</param>
    /// <remarks>
    /// This implementation returns the first loaded assembly which matches the short form of
    /// the assembly name, to resolve assembly resolution issues when rewriting
    /// assemblies (especially with Mono). Since this is meant to be called on <see cref="AppDomain.AssemblyResolve"/>,
    /// the implicit assumption is that loading the exact assembly failed.
    /// </remarks>
    public static Assembly? ResolveAssembly(string name)
    {
        string shortName = name.Split(',', 2).First(); // get simple name (without version and culture)
        return AppDomain.CurrentDomain
            .GetAssemblies()
            .FirstOrDefault(p => p.GetName().Name == shortName);
    }

    /// <summary>Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.</summary>
    public void Dispose()
    {
#if SMAPI_FOR_ANDROID
        this.SaveWarmStatAndEntryTypeCaches();
        if (this.RewriteCacheHits > 0 || this.RewriteCacheMisses > 0)
        {
            string reasons = this.RewriteCacheMissReasons.Count > 0
                ? string.Join(", ", this.RewriteCacheMissReasons.OrderByDescending(p => p.Value).Select(p => $"{p.Key}={p.Value}"))
                : "none";
            this.Monitor.Log($"[RewriteCache] summary: hits={this.RewriteCacheHits}, misses={this.RewriteCacheMisses}, rewriteMs={this.TotalRewriteElapsedMs}, reasons=[{reasons}]", LogLevel.Trace);
        }
#endif
        foreach (IDisposable instance in this.Disposables)
            instance.Dispose();
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Track an object for disposal as part of the assembly loader.</summary>
    /// <typeparam name="T">The instance type.</typeparam>
    /// <param name="instance">The disposable instance.</param>
    private T TrackForDisposal<T>(T instance)
        where T : IDisposable
    {
        this.Disposables.Add(instance);
        return instance;
    }

    /****
    ** Assembly parsing
    ****/
    /// <summary>Get a list of referenced local assemblies starting from the mod assembly, ordered from leaf to root.</summary>
    /// <param name="file">The assembly file to load.</param>
    /// <param name="visitedAssemblyNames">The assembly names that should be skipped.</param>
    /// <param name="assemblyResolver">A resolver which resolves references to known assemblies.</param>
    /// <returns>Returns the rewrite metadata for the preprocessed assembly.</returns>
    private IEnumerable<AssemblyParseResult> GetReferencedLocalAssemblies(FileInfo file, HashSet<string> visitedAssemblyNames, IAssemblyResolver assemblyResolver)
    {
        // validate
        if (file.Directory == null)
            throw new InvalidOperationException($"Could not get directory from file path '{file.FullName}'.");
        if (!file.Exists)
            yield break; // not a local assembly

        // add the assembly's directory temporarily if needed
        // this is needed by F# mods which bundle FSharp.Core.dll, for example
        string? temporarySearchDir = null;
        if (this.AssemblyDefinitionResolver.TryAddSearchDirectory(file.DirectoryName))
            temporarySearchDir = file.DirectoryName;

        // read assembly
        AssemblyDefinition assembly;
        try
        {
            byte[] assemblyBytes = File.ReadAllBytes(file.FullName);
            Stream readStream = this.TrackForDisposal(new MemoryStream(assemblyBytes));

            try
            {
                // read assembly with symbols
                FileInfo symbolsFile = new(Path.Combine(Path.GetDirectoryName(file.FullName)!, Path.GetFileNameWithoutExtension(file.FullName)) + ".pdb");
                if (symbolsFile.Exists)
                    this.SymbolReaderProvider.TryAddSymbolData(file.Name, () => this.TrackForDisposal(symbolsFile.OpenRead()));
                assembly = this.TrackForDisposal(AssemblyDefinition.ReadAssembly(readStream, new ReaderParameters(ReadingMode.Immediate) { AssemblyResolver = assemblyResolver, InMemory = true, ReadSymbols = true, SymbolReaderProvider = this.SymbolReaderProvider }));
            }
            catch (SymbolsNotMatchingException ex)
            {
                // read assembly without symbols
                this.Monitor.Log($"      Failed loading PDB for '{file.Name}'. Technical details:\n{ex}");
                readStream.Position = 0;
                assembly = this.TrackForDisposal(AssemblyDefinition.ReadAssembly(readStream, new ReaderParameters(ReadingMode.Immediate) { AssemblyResolver = assemblyResolver, InMemory = true }));
            }
        }
        finally
        {
            // clean up temporary search directory
            if (temporarySearchDir is not null)
                this.AssemblyDefinitionResolver.RemoveSearchDirectory(temporarySearchDir);
        }

        // skip if already visited
        if (!visitedAssemblyNames.Add(assembly.Name.Name))
        {
            yield return new AssemblyParseResult(file, null, AssemblyLoadStatus.AlreadyLoaded);
            yield break;
        }

        // yield referenced assemblies
        foreach (AssemblyNameReference dependency in assembly.MainModule.AssemblyReferences)
        {
            FileInfo dependencyFile = new(Path.Combine(file.Directory.FullName, $"{dependency.Name}.dll"));
            foreach (AssemblyParseResult result in this.GetReferencedLocalAssemblies(dependencyFile, visitedAssemblyNames, assemblyResolver))
                yield return result;
        }

        // yield assembly
        yield return new AssemblyParseResult(file, assembly, AssemblyLoadStatus.Okay);
    }

    /****
    ** Assembly rewriting
    ****/
    /// <summary>Rewrite the types referenced by an assembly.</summary>
    /// <param name="mod">The mod for which the assembly is being loaded.</param>
    /// <param name="assembly">The assembly to rewrite.</param>
    /// <param name="loggedMessages">The messages that have already been logged for this mod.</param>
    /// <param name="logPrefix">A string to prefix to log messages.</param>
    /// <returns>Returns whether the assembly was modified.</returns>
    /// <exception cref="IncompatibleInstructionException">An incompatible CIL instruction was found while rewriting the assembly.</exception>
    private bool RewriteAssembly(IModMetadata mod, AssemblyDefinition assembly, HashSet<string> loggedMessages, string logPrefix)
    {
        ModuleDefinition module = assembly.MainModule;
        string filename = $"{assembly.Name.Name}.dll";

        // swap assembly references if needed (e.g. XNA => MonoGame)
        bool platformChanged = false;
        if (this.RewriteMods)
        {
            for (int i = 0; i < module.AssemblyReferences.Count; i++)
            {
                // remove old assembly reference
                if (this.AssemblyMap.RemoveNames.Any(name => module.AssemblyReferences[i].Name == name))
                {
                    platformChanged = true;
                    module.AssemblyReferences.RemoveAt(i);
                    i--;
                    this.Monitor.LogOnce(loggedMessages, $"{logPrefix}Rewrote {filename} for OS...");
                }
            }
            if (platformChanged)
            {
                // add target assembly references
                foreach (AssemblyNameReference target in this.AssemblyMap.TargetReferences.Values)
                    module.AssemblyReferences.Add(target);

                // rewrite type scopes to use target assemblies
                IEnumerable<TypeReference> typeReferences = module.GetTypeReferences().OrderBy(p => p.FullName);
                foreach (TypeReference type in typeReferences)
                    this.ChangeTypeScope(type);

                // rewrite types using custom attributes
                foreach (TypeDefinition type in module.GetTypes())
                {
                    foreach (CustomAttribute attr in type.CustomAttributes)
                    {
                        foreach (CustomAttributeArgument conField in attr.ConstructorArguments)
                        {
                            if (conField.Value is TypeReference typeRef)
                                this.ChangeTypeScope(typeRef);
                        }
                    }
                }
            }
        }

        // reset instruction handlers
        IInstructionHandler[] handlers = this.InstructionHandlers;
        foreach (IInstructionHandler handler in handlers)
            handler.Reset();

        // find or rewrite code
        RecursiveRewriter rewriter = new(
            module: module,
            rewriteModule: curModule =>
            {
                bool rewritten = false;
                foreach (IInstructionHandler handler in handlers)
                    rewritten |= handler.Handle(curModule);
                return rewritten;
            },
            rewriteType: (type, replaceWith) =>
            {
                bool rewritten = false;
                foreach (IInstructionHandler handler in handlers)
                    rewritten |= handler.Handle(module, type, replaceWith);
                return rewritten;
            },
            rewriteInstruction: (ref Instruction instruction, ILProcessor cil) =>
            {
                bool rewritten = false;
                foreach (IInstructionHandler handler in handlers)
                    rewritten |= handler.Handle(module, cil, instruction);
                return rewritten;
            }
        );
        bool anyRewritten = rewriter.RewriteModule();

        // handle rewrite flags
        foreach (IInstructionHandler handler in handlers)
        {
            foreach (var flag in handler.Flags)
                this.ProcessInstructionHandleResult(mod, handler, flag, loggedMessages, logPrefix, filename);
        }

        return platformChanged || anyRewritten;
    }

    /// <summary>Process the result from an instruction handler.</summary>
    /// <param name="mod">The mod being analyzed.</param>
    /// <param name="handler">The instruction handler.</param>
    /// <param name="result">The result returned by the handler.</param>
    /// <param name="loggedMessages">The messages already logged for the current mod.</param>
    /// <param name="logPrefix">A string to prefix to log messages.</param>
    /// <param name="filename">The assembly filename for log messages.</param>
    private void ProcessInstructionHandleResult(IModMetadata mod, IInstructionHandler handler, InstructionHandleResult result, HashSet<string> loggedMessages, string logPrefix, string filename)
    {
        // get message template
        // ($phrase is replaced with the noun phrase or messages)
        string? template = null;
        switch (result)
        {
            case InstructionHandleResult.Rewritten:
                template = $"{logPrefix}Rewrote {filename} to fix $phrase...";
                break;

            case InstructionHandleResult.NotCompatible:
                template = $"{logPrefix}Broken code in {filename}: $phrase.";
                mod.SetWarning(ModWarning.BrokenCodeLoaded);
                break;

            case InstructionHandleResult.DetectedGamePatch:
                template = $"{logPrefix}Detected game patcher in assembly {filename}."; // no need for phrase, which would confusingly be 'Harmony 1.x' here
                mod.SetWarning(ModWarning.PatchesGame);
                break;

            case InstructionHandleResult.DetectedSaveSerializer:
                template = $"{logPrefix}Detected possible save serializer change ($phrase) in assembly {filename}.";
                mod.SetWarning(ModWarning.ChangesSaveSerializer);
                break;

            case InstructionHandleResult.DetectedUnvalidatedUpdateTick:
                template = $"{logPrefix}Detected reference to $phrase in assembly {filename}.";
                mod.SetWarning(ModWarning.UsesUnvalidatedUpdateTick);
                break;

            case InstructionHandleResult.DetectedConsoleAccess:
                template = $"{logPrefix}Detected direct console access ($phrase) in assembly {filename}.";
                mod.SetWarning(ModWarning.AccessesConsole);
                break;

            case InstructionHandleResult.DetectedFilesystemAccess:
                template = $"{logPrefix}Detected filesystem access ($phrase) in assembly {filename}.";
                mod.SetWarning(ModWarning.AccessesFilesystem);
                break;

            case InstructionHandleResult.DetectedShellAccess:
                template = $"{logPrefix}Detected shell or process access ($phrase) in assembly {filename}.";
                mod.SetWarning(ModWarning.AccessesShell);
                break;

            case InstructionHandleResult.None:
                break;

            default:
                throw new NotSupportedException($"Unrecognized instruction handler result '{result}'.");
        }
        if (template == null)
            return;

        // format messages
        string phrase;
        if (!handler.Phrases.Any())
            phrase = handler.DefaultPhrase;
        else if (this.LogTechnicalDetailsForBrokenMods && result == InstructionHandleResult.NotCompatible)
            phrase = "\n - " + string.Join(";\n - ", handler.Phrases.OrderBy(p => p, StringComparer.OrdinalIgnoreCase));
        else
            phrase = string.Join(", ", handler.Phrases.OrderBy(p => p, StringComparer.OrdinalIgnoreCase));

        this.Monitor.LogOnce(loggedMessages, template.Replace("$phrase", phrase));
    }

    /// <summary>Get the correct reference to use for compatibility with the current platform.</summary>
    /// <param name="type">The type reference to rewrite.</param>
    private void ChangeTypeScope(TypeReference? type)
    {
        // check skip conditions
        if (type == null || type.FullName.StartsWith("System."))
            return;

        // get assembly
        if (!this.TypeAssemblies.TryGetValue(type.FullName, out Assembly? assembly))
            return;

        // replace scope
        AssemblyNameReference assemblyRef = this.AssemblyMap.TargetReferences[assembly];
        type.Scope = assemblyRef;
    }
}
