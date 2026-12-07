using Mono.Cecil;
using Mono.Cecil.Cil;

// Patches SwordAndSorcerySMAPI.dll for Android SMAPI (SpaceCoreFix disables GatherLocals on Android).
// Replaces ModSnS.SpaceCore.GetLocalIndexForMethod(original, varName)[0] with verified local indices
// in Android StardewValley.dll 1.6.15.3:
//   - LevelUpMenuRevalidateHealthPatch.Transpiler ("expected_max_health")      -> V_0 (0)
//   - LevelUpMenuRevalidateHealthPatchAgain.Transpiler ("expected_max_health") -> V_0 (0)
//   - DualWieldingOffhandParryPatch.Transpiler ("playerParryable")             -> V_2 (2)

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: PatchSwordAndSorcery <input.dll> <output.dll> [game-refs-dir]");
    return 1;
}

string inputPath = args[0];
string outputPath = args[1];
string? refsDir = args.Length >= 3 ? args[2] : null;

var targets = new Dictionary<string, (string ExpectedVar, int LocalIndex)>
{
    ["SwordAndSorcerySMAPI.Framework.ModSkills.LevelUpMenuRevalidateHealthPatch"] = ("expected_max_health", 0),
    ["SwordAndSorcerySMAPI.Framework.ModSkills.LevelUpMenuRevalidateHealthPatchAgain"] = ("expected_max_health", 0),
    ["SwordAndSorcerySMAPI.Framework.DualWieldingAndWeapons.DualWieldingOffhandParryPatch"] = ("playerParryable", 2),
};

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(inputPath))!);
if (!string.IsNullOrEmpty(refsDir) && Directory.Exists(refsDir))
    resolver.AddSearchDirectory(refsDir);

var readerParams = new ReaderParameters { AssemblyResolver = resolver, ReadWrite = false };
using var asm = AssemblyDefinition.ReadAssembly(inputPath, readerParams);

int patchedCount = 0;

foreach (var type in asm.MainModule.Types)
{
    if (!targets.TryGetValue(type.FullName, out var spec))
        continue;

    var method = type.Methods.FirstOrDefault(m => m.Name == "Transpiler" && m.HasBody);
    if (method == null)
    {
        Console.Error.WriteLine($"ERROR: Transpiler not found in {type.FullName}");
        return 2;
    }

    var il = method.Body.Instructions;
    bool found = false;
    for (int i = 0; i < il.Count - 5; i++)
    {
        // Pattern:
        //   i+0: call ISpaceCoreApi ModSnS::get_SpaceCore()
        //   i+1: ldarg.0 or ldarg.1
        //   i+2: ldstr <ExpectedVar>
        //   i+3: callvirt List<int> ISpaceCoreApi::GetLocalIndexForMethod(MethodBase, string)
        //   i+4: ldc.i4.0
        //   i+5: callvirt !0 List<int>::get_Item(int)
        if (il[i + 0].OpCode == OpCodes.Call &&
            il[i + 2].OpCode == OpCodes.Ldstr &&
            il[i + 2].Operand as string == spec.ExpectedVar &&
            il[i + 3].OpCode == OpCodes.Callvirt &&
            il[i + 3].Operand is MethodReference mr1 &&
            mr1.Name == "GetLocalIndexForMethod" &&
            il[i + 4].OpCode == OpCodes.Ldc_I4_0 &&
            il[i + 5].OpCode == OpCodes.Callvirt &&
            il[i + 5].Operand is MethodReference mr2 &&
            mr2.Name == "get_Item")
        {
            il[i].OpCode = OpCodes.Ldc_I4;
            il[i].Operand = spec.LocalIndex;
            for (int k = 1; k <= 5; k++)
            {
                il[i + k].OpCode = OpCodes.Nop;
                il[i + k].Operand = null;
            }
            found = true;
            patchedCount++;
            Console.WriteLine($"  [patched] {type.Name}.Transpiler ({spec.ExpectedVar}) -> V_{spec.LocalIndex}");
            break;
        }
    }

    if (!found)
    {
        Console.Error.WriteLine($"ERROR: Expected GetLocalIndexForMethod pattern not found in {type.FullName}");
        return 3;
    }
}

if (patchedCount != targets.Count)
{
    Console.Error.WriteLine($"ERROR: Expected {targets.Count} patches, applied {patchedCount}");
    return 4;
}

foreach (var type in asm.MainModule.Types)
{
    foreach (var m in type.Methods.Where(x => x.HasBody))
    {
        foreach (var ins in m.Body.Instructions)
        {
            if (ins.Operand is MethodReference mr && mr.Name == "GetLocalIndexForMethod")
            {
                Console.Error.WriteLine($"ERROR: Remaining unpatched GetLocalIndexForMethod in {type.FullName}.{m.Name}");
                return 5;
            }
        }
    }
}

string tmpOut = outputPath + ".tmp";
asm.Write(tmpOut);
File.Move(tmpOut, outputPath, overwrite: true);
Console.WriteLine($"Successfully patched SwordAndSorcerySMAPI.dll ({patchedCount}/3 transpilers).");
return 0;
