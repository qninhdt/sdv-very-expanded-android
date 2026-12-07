using Mono.Cecil;
using Mono.Cecil.Cil;

// Fast static compatibility verifier for Android StardewValley.dll:
// Checks all mod DLLs in staging for:
//   1. Broken [HarmonyPatch(typeof(StardewType), "MethodName")] targets missing from Android game DLLs
//   2. Any unpatched GetLocalIndexForMethod calls (always null on Android SMAPI SpaceCoreFix)

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: HarmonyVerifier <staged-mods-dir> <game-refs-dir>");
    return 1;
}

string modsDir = Path.GetFullPath(args[0]);
string refsDir = Path.GetFullPath(args[1]);
string? sdkDir = args.Length >= 3 ? Path.GetFullPath(args[2]) : null;

var resolver = new VersionTolerantResolver();
resolver.AddSearchDirectory(refsDir);
if (!string.IsNullOrEmpty(sdkDir) && Directory.Exists(sdkDir))
    resolver.AddSearchDirectory(sdkDir);

var gameTypes = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
foreach (string dll in Directory.GetFiles(refsDir, "*.dll"))
{
    using var gAsm = AssemblyDefinition.ReadAssembly(dll, new ReaderParameters { AssemblyResolver = resolver });
    foreach (var t in EnumerateTypes(gAsm.MainModule.Types))
        gameTypes[t.FullName] = t;
}
Console.WriteLine($"Loaded {gameTypes.Count} game types from {refsDir}");

// Keep game assemblies open for inspecting members
var loadedGameAsms = Directory.GetFiles(refsDir, "*.dll")
    .Select(d => AssemblyDefinition.ReadAssembly(d, new ReaderParameters { AssemblyResolver = resolver }))
    .ToList();
gameTypes.Clear();
foreach (var gAsm in loadedGameAsms)
    foreach (var t in EnumerateTypes(gAsm.MainModule.Types))
        gameTypes[t.FullName] = t;

int dllCount = 0;
int patchChecked = 0;
int warnings = 0;
int errors = 0;

var dllFiles = Directory.GetFiles(modsDir, "*.dll", SearchOption.AllDirectories)
    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
    .ToList();

foreach (string dll in dllFiles)
{
    string rel = Path.GetRelativePath(modsDir, dll);
    // Skip third-party library DLLs that aren't SMAPI mods
    string fileName = Path.GetFileName(dll);
    if (fileName.StartsWith("System.") || fileName.StartsWith("Microsoft.") || fileName.StartsWith("Newtonsoft.") ||
        fileName.StartsWith("0Harmony") || fileName.StartsWith("Mono.") || fileName.StartsWith("MonoMod."))
        continue;

    var modResolver = new VersionTolerantResolver();
    modResolver.AddSearchDirectory(Path.GetDirectoryName(dll)!);
    modResolver.AddSearchDirectory(refsDir);
    if (!string.IsNullOrEmpty(sdkDir) && Directory.Exists(sdkDir))
        modResolver.AddSearchDirectory(sdkDir);

    AssemblyDefinition asm;
    try
    {
        asm = AssemblyDefinition.ReadAssembly(dll, new ReaderParameters { AssemblyResolver = modResolver });
    }
    catch
    {
        continue;
    }

    using (asm)
    {
        dllCount++;
        foreach (var type in EnumerateTypes(asm.MainModule.Types))
        {
            // Check 1: SpaceCore GetLocalIndexForMethod calls (except SpaceCore itself)
            if (!fileName.Equals("SpaceCore.dll", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var m in type.Methods.Where(x => x.HasBody))
                {
                    foreach (var ins in m.Body.Instructions)
                    {
                        if (ins.Operand is MethodReference mr && mr.Name == "GetLocalIndexForMethod")
                        {
                            Console.WriteLine($"[ERROR] {rel}: {type.FullName}.{m.Name} calls SpaceCore.GetLocalIndexForMethod (returns null on Android!)");
                            errors++;
                        }
                    }
                }
            }

            // Check 2: [HarmonyPatch(typeof(GameType), "MethodName")] on classes and methods
            CheckHarmonyAttributes(rel, type.FullName, type.CustomAttributes, null);
            foreach (var m in type.Methods)
                CheckHarmonyAttributes(rel, $"{type.FullName}.{m.Name}", m.CustomAttributes, type.CustomAttributes);
        }
    }
}

foreach (var a in loadedGameAsms) a.Dispose();

Console.WriteLine($"\n=== Harmony Static Verify Summary ===");
Console.WriteLine($"  Mod DLLs scanned : {dllCount}");
Console.WriteLine($"  Harmony targets  : {patchChecked}");
Console.WriteLine($"  Warnings         : {warnings}");
Console.WriteLine($"  Errors           : {errors}");
return errors > 0 ? 1 : 0;

void CheckHarmonyAttributes(
    string rel,
    string site,
    Mono.Collections.Generic.Collection<CustomAttribute> attrs,
    Mono.Collections.Generic.Collection<CustomAttribute>? parentAttrs)
{
    TypeReference? targetType = null;
    string? targetMethod = null;
    bool isCtor = false;
    bool isGetter = false;
    bool isSetter = false;

    void ReadAttrs(Mono.Collections.Generic.Collection<CustomAttribute>? list)
    {
        if (list == null) return;
        foreach (var ca in list)
        {
            if (ca.AttributeType.Name != "HarmonyPatchAttribute" && ca.AttributeType.Name != "HarmonyPatch")
                continue;
            Mono.Collections.Generic.Collection<CustomAttributeArgument> ctorArgs;
            try { ctorArgs = ca.ConstructorArguments; }
            catch { continue; }
            foreach (var arg in ctorArgs)
            {
                if (arg.Value is TypeReference tr)
                    targetType = tr;
                else if (arg.Value is string s && !string.IsNullOrEmpty(s))
                    targetMethod = s;
                else if (arg.Type.Name == "MethodType" && arg.Value is int mt)
                {
                    if (mt == 1) isGetter = true;
                    else if (mt == 2) isSetter = true;
                    else if (mt == 3 || mt == 4) isCtor = true;
                }
            }
        }
    }

    ReadAttrs(parentAttrs);
    ReadAttrs(attrs);

    if (targetType == null || (targetMethod == null && !isCtor))
        return;

    string fullTypeName = targetType.FullName.Replace('/', '+');
    if (!gameTypes.TryGetValue(fullTypeName, out var gType))
        return;

    patchChecked++;
    string lookupName = isCtor ? ".ctor"
        : isGetter ? $"get_{targetMethod}"
        : isSetter ? $"set_{targetMethod}"
        : targetMethod!;

    bool found = FindMemberInHierarchy(gType, lookupName);
    if (!found)
    {
        Console.WriteLine($"[WARN] {rel}: {site} targets {fullTypeName}.{lookupName} (not found directly in Android game DLL)");
        warnings++;
    }
}

bool FindMemberInHierarchy(TypeDefinition t, string methodName)
{
    TypeDefinition? cur = t;
    while (cur != null)
    {
        if (cur.Methods.Any(m => m.Name == methodName))
            return true;
        if (cur.BaseType != null && gameTypes.TryGetValue(cur.BaseType.FullName.Replace('/', '+'), out var parent))
            cur = parent;
        else
            break;
    }
    return false;
}

static IEnumerable<TypeDefinition> EnumerateTypes(IEnumerable<TypeDefinition> types)
{
    foreach (var t in types)
    {
        yield return t;
        if (t.HasNestedTypes)
            foreach (var nt in EnumerateTypes(t.NestedTypes))
                yield return nt;
    }
}

sealed class VersionTolerantResolver : DefaultAssemblyResolver
{
    public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
    {
        try { return base.Resolve(name, parameters); }
        catch
        {
            string lookupName = name.Name == "Stardew Valley" ? "StardewValley" : name.Name;
            foreach (var dir in GetSearchDirectories())
            {
                string candidate = Path.Combine(dir, lookupName + ".dll");
                if (File.Exists(candidate))
                    return AssemblyDefinition.ReadAssembly(candidate, parameters);
            }
            throw;
        }
    }
}
