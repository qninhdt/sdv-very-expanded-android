using Mono.Cecil;
using Mono.Cecil.Cil;

// Patches ItsStardewTime.dll for Android:
// Disables DayTimeMoneyBoxPatches.Initialize() so it stops drawing PC desktop DayTimeMoneyBox
// sprites/coordinates over Android's HUD (which map to Ginger Island parrots on Android Cursors),
// while keeping all time-speed & freeze mechanics intact.

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: PatchItsStardewTime <input.dll> <output.dll> [game-refs-dir]");
    return 1;
}

string inputPath = args[0];
string outputPath = args[1];
string? refsDir = args.Length >= 3 ? args[2] : null;

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(inputPath))!);
if (!string.IsNullOrEmpty(refsDir) && Directory.Exists(refsDir))
    resolver.AddSearchDirectory(refsDir);

using var asm = AssemblyDefinition.ReadAssembly(inputPath, new ReaderParameters { AssemblyResolver = resolver, ReadWrite = false });

var patchType = asm.MainModule.GetType("ItsStardewTime.Patches.TimeDisplayPatches.DayTimeMoneyBoxPatches");
if (patchType == null)
{
    Console.Error.WriteLine("ERROR: DayTimeMoneyBoxPatches type not found in ItsStardewTime.dll");
    return 2;
}

var initMethod = patchType.Methods.FirstOrDefault(m => m.Name == "Initialize" && m.HasBody);
if (initMethod == null)
{
    Console.Error.WriteLine("ERROR: DayTimeMoneyBoxPatches.Initialize not found");
    return 3;
}

initMethod.Body.ExceptionHandlers.Clear();
initMethod.Body.Variables.Clear();
initMethod.Body.Instructions.Clear();
initMethod.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));

string tmpOut = outputPath + ".tmp";
asm.Write(tmpOut);
File.Move(tmpOut, outputPath, overwrite: true);
Console.WriteLine("  [patched] ItsStardewTime DayTimeMoneyBoxPatches.Initialize -> ret (Android HUD clean).");
return 0;
