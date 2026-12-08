using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
    /// <summary>Internal cache directory for pre-rewritten mod assemblies on Android.</summary>
    private readonly string? RewriteCacheDir;

    /// <summary>Fingerprint of the current SMAPI build and rewrite configuration to invalidate stale cached DLLs.</summary>
    private readonly string RewriteCacheStamp;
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
        try
        {
            string? cacheBase = Android.App.Application.Context?.CacheDir?.AbsolutePath;
            if (!string.IsNullOrEmpty(cacheBase))
            {
                this.RewriteCacheDir = Path.Combine(cacheBase, "smapi-rewritten-v1");
                Directory.CreateDirectory(this.RewriteCacheDir);
            }
        }
        catch
        {
            this.RewriteCacheDir = null;
        }

        // L6: Key rewrite cache by explicit rewriter engine version (not SMAPI DLL mtime/size),
        // so SMAPI-only APK updates get 0/51 mod DLL rewrite misses!
        const string RewriteEngineVersion = "v4-coreclr-net11";
        this.RewriteCacheStamp = $"{RewriteEngineVersion}|{Constants.ApiVersionForAndroid}|{(rewriteMods ? 1 : 0)}|{(paranoidMode ? 1 : 0)}";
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
        if (this.TryLoadFromRewriteCache(mod, assemblyFile, assumeCompatible, out Assembly? cachedAssembly))
            return cachedAssembly!;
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
                    this.TrySaveAssemblyToCache(assembly.File, bytes);
                    lastAssembly = Assembly.Load(bytes, outSymbolStream.ToArray());
                }
                else
                {
                    assembly.Definition.Write(outAssemblyStream, new WriterParameters { WriteSymbols = false });
                    byte[] bytes = outAssemblyStream.ToArray();
                    string? cachedPath = this.TrySaveAssemblyToCache(assembly.File, bytes);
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
        this.TrySaveModCacheMetadata(mod, assemblyFile, assemblies);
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

    private static string ComputeFastContentFingerprint(FileInfo file)
    {
        // Fast content fingerprint: SHA256(first 4KB + last 4KB) — immune to APK re-extract mtime changes!
        using var fs = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
        long len = fs.Length;
        if (len <= 8192)
        {
            byte[] all = new byte[len];
            int total = 0;
            while (total < all.Length)
            {
                int r = fs.Read(all, total, all.Length - total);
                if (r <= 0) break;
                total += r;
            }
            return Convert.ToHexString(SHA256.HashData(all.AsSpan(0, total)), 0, 8);
        }

        byte[] sample = new byte[8192];
        int head = 0;
        while (head < 4096)
        {
            int r = fs.Read(sample, head, 4096 - head);
            if (r <= 0) break;
            head += r;
        }
        fs.Seek(len - 4096, SeekOrigin.Begin);
        int tail = 0;
        while (tail < 4096)
        {
            int r = fs.Read(sample, 4096 + tail, 4096 - tail);
            if (r <= 0) break;
            tail += r;
        }
        return Convert.ToHexString(SHA256.HashData(sample.AsSpan(0, head + tail)), 0, 8);
    }

    private string GetCacheKey(FileInfo file)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(file.FullName));
        string hex = Convert.ToHexString(hash, 0, 8);
        string safeName = Path.GetFileNameWithoutExtension(file.Name);
        return $"{safeName}_{hex}";
    }

    private string? TrySaveAssemblyToCache(FileInfo sourceFile, byte[] rewrittenBytes)
    {
        if (this.RewriteCacheDir == null)
            return null;

        try
        {
            string key = this.GetCacheKey(sourceFile);
            string dllPath = Path.Combine(this.RewriteCacheDir, key + ".dll");
            string tmpPath = dllPath + ".tmp";
            File.WriteAllBytes(tmpPath, rewrittenBytes);
            File.Move(tmpPath, dllPath, overwrite: true);
            return dllPath;
        }
        catch
        {
            return null;
        }
    }

    private void TrySaveModCacheMetadata(IModMetadata mod, FileInfo rootFile, AssemblyParseResult[] assemblies)
    {
        if (this.RewriteCacheDir == null)
            return;

        try
        {
            string key = this.GetCacheKey(rootFile);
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
                string asmKey = this.GetCacheKey(asm.File);
                string cachedDll = Path.Combine(this.RewriteCacheDir, asmKey + ".dll");
                bool isRewritten = File.Exists(cachedDll);
                // Format: fullPath|length|contentFingerprint|isRewritten|cachedDll
                string fp = ComputeFastContentFingerprint(asm.File);
                lines.Add($"{asm.File.FullName}|{asm.File.Length}|{fp}|{(isRewritten ? 1 : 0)}|{cachedDll}");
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

    private bool TryLoadFromRewriteCache(IModMetadata mod, FileInfo rootFile, bool assumeCompatible, out Assembly? loadedRoot)
    {
        loadedRoot = null;
        if (this.RewriteCacheDir == null || !rootFile.Exists)
            return false;

        try
        {
            string key = this.GetCacheKey(rootFile);
            string metaPath = Path.Combine(this.RewriteCacheDir, key + ".meta");
            if (!File.Exists(metaPath))
                return false;

            string[] lines = File.ReadAllLines(metaPath);
            if (lines.Length < 3 || lines[0] != this.RewriteCacheStamp)
                return false;

            ModWarning savedWarnings = (ModWarning)int.Parse(lines[1]);
            if (!assumeCompatible && savedWarnings.HasFlag(ModWarning.BrokenCodeLoaded))
                return false;

            var entries = new List<(FileInfo src, string loadPath)>(lines.Length - 2);
            for (int i = 2; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('|');
                if (parts.Length != 5)
                    return false;

                var src = new FileInfo(parts[0]);
                if (!src.Exists)
                    return false;
                if (src.Length != long.Parse(parts[1]) || !string.Equals(ComputeFastContentFingerprint(src), parts[2], StringComparison.Ordinal))
                    return false;

                bool isRewritten = parts[3] == "1";
                string loadPath = isRewritten ? parts[4] : src.FullName;
                if (isRewritten && !File.Exists(loadPath))
                    return false;

                entries.Add((src, loadPath));
            }

            if (entries.Count == 0)
                return false;

            // Replay saved warnings
            if (savedWarnings != ModWarning.None)
                mod.SetWarning(savedWarnings);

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
                        return false; // let normal path report duplicate mod error
                    continue;
                }

                last = Assembly.UnsafeLoadFrom(loadPath);
                string? loadedName = last.GetName().Name;
                if (loadedName != null)
                    alreadyLoaded.Add(loadedName);
            }

            if (last == null)
                return false;

            this.Monitor.Log($"      Loaded '{rootFile.Name}' from Android rewrite cache.");
            loadedRoot = last;
            return true;
        }
        catch
        {
            return false;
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
