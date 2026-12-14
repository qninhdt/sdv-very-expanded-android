using System.Text;
using System.Xml;
using System.Xml.Serialization;
using System.Reflection;
using StardewValley;
using StardewValley.SaveSerialization;
using System.Diagnostics;
using HarmonyLib;
AppDomain.CurrentDomain.AssemblyResolve += (_, e) => e.Name.StartsWith("MonoGame.Framework,") ? typeof(Microsoft.Xna.Framework.Vector2).Assembly : null;
AppDomain.CurrentDomain.AssemblyResolve += (_, e) => e.Name.StartsWith("Mono.Cecil,") ? System.Reflection.Assembly.LoadFile(Path.GetFullPath("../../smapi/src/SMAPI/bin/Android Release/Mono.Cecil.dll")) : null;
if (Environment.GetEnvironmentVariable("LOADING_BENCH_GAME_LIB") is { Length: > 0 } globalGameLib)
{
    AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
    {
        string path = Path.Combine(globalGameLib, new AssemblyName(e.Name).Name + ".dll");
        return File.Exists(path) ? Assembly.LoadFrom(Path.GetFullPath(path)) : null;
    };
}
if (args[0] == "maps") { StardewModdingAPI.Mobile.Optimizer.FastMapCache.Replay(args[1], args[2], args.Contains("verify")); return; }
if (args[0] == "cp") { ContentPatcherBench.Run(args); return; }
if (args[0] is "boot" or "boot-faults") { BootBench.Run(args); return; }
if (args[0] == "audio") { AudioBench.Run(args); return; }
if (args[0].StartsWith("perf-", StringComparison.Ordinal)) { PerfBench.Run(args); return; }
var h = new Harmony("desktop");
void Skip(string target) => h.Patch(AccessTools.Method(target), prefix: new HarmonyMethod(typeof(Stub), "Skip"));
Skip("StardewValley.BellsAndWhistles.PlayerStatusList:AddSpriteDefinition");
Game1.game1 = (Game1)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Game1));
Skip("StardewValley.Game1:getLocationFromNameInLocationsList");
Skip("StardewValley.Farmer:LearnDefaultRecipes");
Skip("StardewValley.AnimatedSprite:LoadTexture");
Skip("StardewValley.Game1:get_HostPaused");
foreach (var name in File.ReadLines("skip")) Skip("StardewValley." + name);
Game1.bigCraftableData = new Dictionary<string, StardewValley.GameData.BigCraftables.BigCraftableData>();
Game1.objectData = new Dictionary<string, StardewValley.GameData.Objects.ObjectData>();
Game1.content = (EmptyContent)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EmptyContent));
Game1.player = new Farmer();
Game1.netWorldState = new(new StardewValley.Network.NetWorldState());
var asm = Assembly.LoadFrom(Path.GetFullPath(args[0]));
var manager = Activator.CreateInstance(asm.GetType("SpaceCore.Framework.SerializerManager", true), DispatchProxy.Create<StardewModdingAPI.IModRegistry, Registry>());
var patch = asm.GetType("SpaceCore.Patches.SaveGamePatcher", true);
Activator.CreateInstance(patch, manager);
asm.GetType("SpaceShared.Log").GetField("Monitor").SetValue(null, DispatchProxy.Create<StardewModdingAPI.IMonitor, Registry>());
var api = Activator.CreateInstance(asm.GetType("SpaceCore.Api"));
api.GetType().GetMethod("RegisterSerializerType").Invoke(api, [asm.GetType("SpaceCore.Dungeons.SetPieceNetData", true)]);
h.Patch(AccessTools.Method(typeof(SaveSerializer), "GetSerializer"), prefix: new HarmonyMethod(patch, "Before_GetSerializer"));
if (args.Contains("trace-ser"))
{
    var initSer = AccessTools.Method(asm.GetType("SpaceCore.Framework.SerializerManager", true), "InitializeSerializer", [typeof(Type), typeof(Type[]), typeof(bool), typeof(Type[])]);
    h.Patch(initSer, prefix: new HarmonyMethod(typeof(Stub), "TraceSerPre"), postfix: new HarmonyMethod(typeof(Stub), "TraceSerPost"));
}
bool verify = args.Contains("verify");
if (verify)
{
    api.GetType().GetMethod("RegisterSerializerType").Invoke(api, [typeof(TestItem)]);
    api.GetType().GetMethod("RegisterCustomProperty").Invoke(api, [typeof(Farmer), "BenchmarkValue", typeof(int), null, typeof(Stub).GetMethod("Set")]);
    h.Patch(AccessTools.Method(patch, "HandleVanillaUnknownElement"), prefix: new HarmonyMethod(typeof(Stub), "Unknown"));
}
var proxy = AccessTools.Method(patch, "DeserializeProxy").MakeGenericMethod(typeof(SaveGame));
var temp = Directory.CreateTempSubdirectory();
var path = Path.Combine(temp.FullName, "SaveGameInfo");
try
{
    if (args.Contains("menu"))
    {
        var xml = File.ReadAllText(args[1]);
        var farmer = xml[xml.IndexOf("<player>", StringComparison.Ordinal)..xml.IndexOf("</player>", StringComparison.Ordinal)];
        using var info = new MemoryStream(Encoding.UTF8.GetBytes(farmer.Replace("<player>", "<Farmer xmlns:xsd='http://www.w3.org/2001/XMLSchema' xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance'>") + "</Farmer>"));
        var menu = AccessTools.Method(patch, "DeserializeProxy").MakeGenericMethod(typeof(Farmer));
        var timer = Stopwatch.StartNew();
        var player = (Farmer)menu.Invoke(null, [info, path, false]);
        Console.WriteLine($"menu ms={timer.ElapsedMilliseconds}");
        if (string.IsNullOrEmpty(player.Name)) throw new InvalidDataException();
    }
    for (int i = 0; i < 2; i++)
    {
        using var f = File.OpenRead(args[1]);
        var alloc = GC.GetTotalAllocatedBytes();
        var gc = Enumerable.Range(0, 3).Select(GC.CollectionCount).ToArray();
        var w = Stopwatch.StartNew();
        var save = (SaveGame)proxy.Invoke(null, [f, path, false]);
        w.Stop();
        Console.WriteLine($"read{i} ms={w.ElapsedMilliseconds} alloc={(GC.GetTotalAllocatedBytes() - alloc) / 1048576} gc={string.Join('/', gc.Select((v, g) => GC.CollectionCount(g) - v))} peak={Process.GetCurrentProcess().PeakWorkingSet64 / 1048576}");
        if (save.locations.Count != 440) throw new InvalidDataException();
        if (verify)
        {
            if (i == 0) { Skip("StardewValley.LocalMultiplayer:IsLocalMultiplayer"); Skip("StardewValley.LocalizedContentManager:LoadBaseStringOrNull"); }
            using var stream = new MemoryStream();
            if (i == 0 && args.Contains("warm"))
            {
                var warm = Stopwatch.StartNew();
                manager.GetType().GetMethod("RunTaskInitializeSerializers").Invoke(manager, null);
                asm.GetType("SpaceCore.Framework.SaveReadSerializer")?.GetMethod("WarmWriters").Invoke(null, null);
                ((Task)AccessTools.Field(manager.GetType(), "m_taskInitializeSerializers").GetValue(manager)).Wait();
                Console.WriteLine($"warm ms={warm.ElapsedMilliseconds}");
            }
            var writing = Stopwatch.StartNew();
            using (var writer = XmlWriter.Create(stream)) SaveSerializer.GetSerializer(typeof(SaveGame)).Serialize(writer, save);
            Console.WriteLine($"write{i} ms={writing.ElapsedMilliseconds}");
            Console.WriteLine(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream.ToArray())));
            stream.Position = 0;
            var again = (SaveGame)proxy.Invoke(null, [stream, path, false]);
            if (again.locations.Count != save.locations.Count || again.player.Name != save.player.Name) throw new InvalidDataException();
        }
    }
    if (verify)
    {
        SaveGame Parse(string xml)
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            return (SaveGame)proxy.Invoke(null, [input, path, false]);
        }
        try { Parse("<SaveGame>"); throw new InvalidDataException("Accepted malformed XML"); }
        catch (TargetInvocationException ex) when (ex.GetBaseException() is XmlException) { }
        Parse("<SaveGame><player><BenchmarkValue>42</BenchmarkValue></player></SaveGame>");
        if (Stub.Count != 1) throw new InvalidDataException("Custom property callback");
        File.WriteAllText(Path.Combine(temp.FullName, "spacecore-serialization-farmer.json"),
            """[{"Key":"/1/1/0/0/0","Value":"<Item xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance' xsi:type='Mods_LoadTest'><Score>37</Score></Item>"}]""");
        var modded = Parse("<?xml version='1.0'?><SaveGame><player><items/></player></SaveGame>");
        if (modded.player.Items[0] is not TestItem { Score: 37 }) throw new InvalidDataException("Mod item");
        Console.WriteLine("verified");
    }
}
finally { temp.Delete(true); }
[XmlType("Mods_LoadTest")]
public class TestItem : StardewValley.Object { public int Score { get; set; } }
class Stub
{
    public static int Count;
    public static void Set(Farmer player, int value) { if (value == 42) Count++; }
    public static void Unknown(XmlElementEventArgs __1) => Console.WriteLine("unknown " + __1.Element.Name);
    public static bool Skip() => false;
    public static void TraceSerPre(out Stopwatch __state) => __state = Stopwatch.StartNew();
    public static void TraceSerPost(Type baseType, Stopwatch __state)
    {
        if (__state.ElapsedMilliseconds >= 1)
            Console.WriteLine($"  [InitSer] {baseType.FullName} {__state.ElapsedMilliseconds}ms");
    }
}
class EmptyContent() : LocalizedContentManager(null, "") { public override T Load<T>(string name) => typeof(T) == typeof(Dictionary<string, string>) ? (T)(object)new Dictionary<string, string>() : default; }
public class Registry : DispatchProxy
{
    protected override object Invoke(MethodInfo method, object[] args)
    {
        if (args.FirstOrDefault() is string msg && method.Name == "Log") Console.WriteLine(msg);
        return method.ReturnType == typeof(bool) ? false : null;
    }
}
