using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Serialization;
using HarmonyLib;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Newtonsoft.Json;
using Spacechase.Shared.Patching;
using SpaceCore.Framework;
using SpaceCore.Framework.Serialization;
using SpaceShared;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Menus;
using StardewValley.SaveSerialization;

namespace SpaceCore.Patches
{
    /// <summary>Applies Harmony patches to <see cref="SaveGame"/>.</summary>
    [SuppressMessage("ReSharper", "InconsistentNaming", Justification = DiagnosticMessages.NamedForHarmony)]
    internal class SaveGamePatcher : BasePatcher
    {
        /*********
        ** Fields
        *********/
        /// <summary>Manages the custom save serialization.</summary>
        internal static SerializerManager SerializerManager;


        /*********
        ** Public methods
        *********/
        /// <summary>Construct an instance.</summary>
        /// <param name="serializerManager">Manages the custom save serialization.</param>
        public SaveGamePatcher(SerializerManager serializerManager)
        {
            SaveGamePatcher.SerializerManager = serializerManager;
        }

        /// <inheritdoc />
        public override void Apply(Harmony harmony, IMonitor monitor)
        {
            // Warm up SpaceCore's RefEmit serializers lazily AFTER save load completes (idle in-game),
            // because Load_ReadSave & LoadGameMenu now use vanilla pre-compiled SaveGameSerializer/FarmerSerializer!
            SpaceCore.Instance.Helper.Events.GameLoop.SaveLoaded += GameLoop_SaveLoaded;

            harmony.Patch(
                original: AccessTools.Method(typeof(SaveSerializer), nameof(SaveSerializer.GetSerializer)),
                prefix: this.GetHarmonyMethod(nameof(Before_GetSerializer))
            );

            harmony.Patch(
                original: this.RequireMethod<SaveGame>(nameof(SaveGame.Load)),
                prefix: this.GetHarmonyMethod(nameof(Before_Load), priority: Priority.First)
            );

            harmony.Patch(
                original: this.RequireMethod<SaveGameMenu>(nameof(SaveGameMenu.update)),
                transpiler: this.GetHarmonyMethod(nameof(Transpile_SaveGameMenuUpdate))
            );

            harmony.Patch(
                original: this.RequireMethod<SaveGame>(nameof(SaveGame.loadDataToLocations)),
                prefix: this.GetHarmonyMethod(nameof(Before_LoadDataToLocations))
            );

            foreach (var method in SaveGamePatcher.GetLoadEnumeratorMethods())
            {
                harmony.Patch(
                    original: method,
                    transpiler: this.GetHarmonyMethod(nameof(Transpile_GetLoadEnumerator))
                );
            }

            // fixme
            foreach (var method in SaveGamePatcher.GetSaveEnumeratorMethods())
            {
                harmony.Patch(
                    original: method,
                    transpiler: this.GetHarmonyMethod(nameof(Transpile_GetSaveEnumerator))
                );
            }

        }

        private static int _warmupScheduled;

        void GameLoop_SaveLoaded(object sender, SaveLoadedEventArgs e)
        {
            if (System.Threading.Interlocked.Exchange(ref _warmupScheduled, 1) != 0)
                return;

            // Defer the cost of building writers until after gameplay stabilizes, on a lowest-priority thread
            // so it never starves the 2 big ARM64 cores and causes 60->40fps lag spikes right after loading.
            var warmupThread = new System.Threading.Thread(() =>
            {
                try
                {
                    System.Threading.Thread.Sleep(12000);
                    SerializerManager.RunTaskInitializeSerializers();
                    SaveReadSerializer.WarmWriters();
                }
                catch (Exception ex)
                {
                    Log.Trace($"Save serializer warmup failed, will retry on demand: {ex.Message}");
                }
            })
            {
                IsBackground = true,
                Priority = System.Threading.ThreadPriority.Lowest,
                Name = "SpaceCore-SerializerWarmup"
            };
            warmupThread.Start();
        }

        /// <summary>Get the <see cref="SaveGame.getLoadEnumerator"/> methods that should be patched.</summary>
        public static IEnumerable<MethodBase> GetLoadEnumeratorMethods()
        {
            List<MethodBase> ret = new List<MethodBase>();
            foreach (var type in typeof(SaveGame).GetNestedTypes(BindingFlags.NonPublic))
            {
                if (type.Name.Contains("getLoadEnumerator"))
                {
                    // Primary enumerator method
                    ret.Add(type.GetMethod("MoveNext", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance));
                }
                else if (type.Name.Contains("<>") && type.Name != "<>c")
                {
                    foreach (var meth in type.GetMethods(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (meth.Name.Contains("getLoadEnumerator") && meth.GetParameters().Length == 0) // Latter check is to avoid things like the `<getLoadEnumerator>b__5` method introduced in 1.6.14
                        {
                            // A lambda inside the enumerator
                            ret.Add(meth);
                            break;
                        }
                    }
                }
            }
            foreach (var meth in typeof(LoadGameMenu).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (meth.Name.Contains("<FindSaveGames>") && (meth.Name.Contains("TryReadSaveData") || meth.Name.Contains("TryReadSaveInfo")))
                {
                    ret.Add(meth);
                }
            }
            // don't warning on android
            //if (ret.Count != 4)
            //{
            //    Log.Warn($"{nameof(GetLoadEnumeratorMethods)}: Found {ret.Count} transpiler targets, expected 4");
            //    foreach (var meth in ret)
            //    {
            //        Log.Trace("\t" + meth.Name + " " + meth);
            //    }
            //}
            ret.Add(AccessTools.Method(typeof(SaveGame), nameof(SaveGame.TryReadSaveFile)));
            return ret;
        }

        /// <summary>Get the <see cref="SaveGame.getSaveEnumerator"/> methods that should be patched.</summary>
        public static IEnumerable<MethodBase> GetSaveEnumeratorMethods()
        {
            List<MethodBase> ret = new List<MethodBase>();
            foreach (var type in typeof(SaveGame).GetNestedTypes(BindingFlags.NonPublic))
            {
                if (type.Name.Contains("getSaveEnumerator"))
                {
                    // Primary enumerator method
                    ret.Add(type.GetMethod("MoveNext", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance));
                }
            }
            if (ret.Count != 1)
            {
                Log.Warn($"{nameof(GetSaveEnumeratorMethods)}: Found {ret.Count} transpiler targets, expected 1");
                foreach (var meth in ret)
                {
                    Log.Trace("\t" + meth.Name + " " + meth);
                }
            }
            return ret;
        }


        /*********
        ** Private methods
        *********/
        /****
        ** Patches
        ****/
        /// <summary>The method to call before <see cref="SaveGame.GetSerializer"/>.</summary>
        private static bool Before_GetSerializer(Type type, ref XmlSerializer __result)
        {
            __result = SaveReadSerializer.ForNestedType(type) ?? SaveGamePatcher.SerializerManager.InitializeSerializer(type);
            return false;
        }

        /// <summary>The method to call before <see cref="SaveGame.Load"/>.</summary>
        private static void Before_Load(string filename)
        {
            // Ensure all deferred SpaceCore in-game Harmony patchers are installed before save load starts.
            SpaceCore.Instance?.FlushDeferredInGamePatchers();
            // Do NOT block waiting on RefEmit serializer initialization here: DeserializeProxy<SaveGame> uses
            // vanilla pre-compiled SaveGameSerializer for the 99% zero-modNodes fast path (with automatic fallback).
            SaveGamePatcher.SerializerManager.LoadFileContext = filename;
        }

        /// <summary>The method to call before <see cref="SaveGame.Save"/>.</summary>
        private static void Before_Save()
        {
            // Save is done as well for the case of creating a new save without loading one

            SaveGamePatcher.SerializerManager.InitializeSerializers();
        }

        /// <summary>The method to call before <see cref="SaveGame.loadDataToLocations"/>.</summary>
        private static void Before_LoadDataToLocations(List<GameLocation> fromLocations)
        {
            List<Microsoft.Xna.Framework.Vector2>? toRemove = null;
            foreach (var loc in fromLocations)
            {
                toRemove?.Clear();
                foreach (var pair in loc.netObjects.Pairs)
                {
                    if (pair.Value == null)
                        (toRemove ??= new()).Add(pair.Key);
                }
                if (toRemove != null && toRemove.Count > 0)
                {
                    foreach (var key in toRemove)
                        loc.netObjects.Remove(key);
                }

                toRemove?.Clear();
                foreach (var pair in loc.terrainFeatures.Pairs)
                {
                    if (pair.Value == null)
                        (toRemove ??= new()).Add(pair.Key);
                }
                if (toRemove != null && toRemove.Count > 0)
                {
                    foreach (var key in toRemove)
                        loc.terrainFeatures.Remove(key);
                }
            }
        }

        /// <summary>The method which transpiles <see cref="SaveGame.Save"/>.</summary>
        internal static IEnumerable<CodeInstruction> Transpile_SaveGameMenuUpdate(ILGenerator gen, MethodBase original, IEnumerable<CodeInstruction> insns)
        {
            List<CodeInstruction> newInsns = new();
            foreach (var insn in insns)
            {
                if (insn.opcode == OpCodes.Call && insn.operand is MethodInfo minfo && minfo.DeclaringType == typeof(SaveGame) && minfo.Name == nameof(SaveGame.Save))
                    newInsns.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SaveGamePatcher), nameof(Before_Save))));
                newInsns.Add(insn);
            }
            return newInsns;
        }

        /// <summary>The method which transpiles <see cref="SaveGame.getLoadEnumerator"/>.</summary>
        internal static IEnumerable<CodeInstruction> Transpile_GetLoadEnumerator(ILGenerator gen, MethodBase original, IEnumerable<CodeInstruction> insns)
        {
            var newInsns = new List<CodeInstruction>();
            foreach (var insn in insns)
            {
                if (insn.opcode == OpCodes.Call && (insn.operand as MethodInfo).Name == nameof(SaveSerializer.Deserialize))
                {
                    var mtype = (insn.operand as MethodInfo).GetGenericArguments()[0];

                    insn.opcode = OpCodes.Call;
                    insn.operand = typeof(SaveGamePatcher).GetMethod(nameof(DeserializeProxy), BindingFlags.NonPublic | BindingFlags.Static).MakeGenericMethod(mtype);

                    // We'll need the file path too since we can't use the current save constant.
                    if (original.DeclaringType == typeof(LoadGameMenu))
                    {
                        newInsns.Add(new CodeInstruction(OpCodes.Ldfld, original.GetParameters().Last().ParameterType.GetField("pathToFile")));
                        newInsns.Add(new CodeInstruction(OpCodes.Ldc_I4_0));
                    }
                    else
                    {
                        newInsns.Add(new CodeInstruction(OpCodes.Ldnull));
                        newInsns.Add(new CodeInstruction(OpCodes.Ldc_I4_1));
                    }
                }
                newInsns.Add(insn);
            }

            return newInsns;
        }

        /// <summary>The method which transpiles <see cref="SaveGame.getSaveEnumerator"/>.</summary>
        internal static IEnumerable<CodeInstruction> Transpile_GetSaveEnumerator(ILGenerator gen, MethodBase original, IEnumerable<CodeInstruction> insns)
        {
            int skip = 0;

            var newInsns = new List<CodeInstruction>();
            foreach (var insn in insns)
            {
                if (skip > 0)
                {
                    --skip;
                    continue;
                }

                if (insn.opcode == OpCodes.Call && (insn.operand as MethodInfo).Name == "Serialize")
                {
                    insn.opcode = OpCodes.Call;
                    insn.operand = PatchHelper.RequireMethod<SaveGamePatcher>(nameof(SerializeProxy));

                    // So, I couldn't figure out how to get SerializeProxy to not write the start/end tags of SaveGame
                    // So instead, remove when SaveGame does it.
                    // Search a few instructions before since one occurs at a different distance than the other.
                    for (int i = 1; i < 6; ++i)
                    {
                        if (newInsns[newInsns.Count - i].opcode == OpCodes.Callvirt && (newInsns[newInsns.Count - i].operand as MethodInfo).Name == "WriteStartDocument")
                        {
                            newInsns.RemoveAt(newInsns.Count - i);
                            newInsns.RemoveAt(newInsns.Count - i);
                            skip = 2;
                            break;
                        }
                    }
                }
                newInsns.Add(insn);
            }

            return newInsns;
        }

        /****
        ** GetLoadEnumerator helpers
        ****/
        private static Type FindModType(string xmlType)
        {
            return SpaceCore.ModTypes.SingleOrDefault(t => t.GetCustomAttribute<XmlTypeAttribute>().TypeName == xmlType);
        }

        /// <summary>Recursively restore custom mod types in the save XML.</summary>
        /// <param name="doc">The XML document to scan.</param>
        /// <param name="node">The subtree node from which to scan.</param>
        /// <param name="modNodes">The custom mod elements to insert.</param>
        /// <param name="curPath">The <see cref="OptimizedModNode.Path"/> value for the current subtree root.</param>
        private static void RestoreModNodes(XmlDocument doc, XmlNode node, OptimizedModNodeList modNodes, string curPath)
        {
            // skip subtree if it doesn't contain any mod nodes
            if (!modNodes.AncestorPaths.Contains(curPath))
                return;

            // insert elements into this node
            if (modNodes.ModNodesByParent.TryGetValue(curPath, out OptimizedModNode[] nodes))
            {
                foreach (OptimizedModNode modNode in nodes.OrderBy(p => p.Index))
                {
                    // load XML element to insert
                    var newDoc = new XmlDocument();
                    newDoc.LoadXml(modNode.XmlNode);

                    // skip if the mod isn't installed
                    XmlAttribute attr = newDoc.DocumentElement.Attributes["xsi:type"];
                    if (attr == null || SaveGamePatcher.FindModType(attr.Value) == null)
                        continue;

                    // insert mod node
                    var newNode = doc.ImportNode(newDoc.DocumentElement, true);
                    if (modNode.Index == 0)
                        node.PrependChild(newNode);
                    else
                        node.InsertAfter(newNode, node.ChildNodes[modNode.Index - 1]);
                }
            }

            // scan children
            for (int i = 0; i < node.ChildNodes.Count; ++i)
                SaveGamePatcher.RestoreModNodes(doc: doc, node: node.ChildNodes[i], modNodes: modNodes, curPath: $"{curPath}/{i}");
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type PropType, string XmlName), XmlSerializer> CustomPropSerializers = new();

        private static XmlSerializer? TryGetVanillaSerializer(Type type)
        {
            if (type == typeof(SaveGame))
                return SaveReadSerializer.Save;
            if (type == typeof(Farmer))
                return SaveReadSerializer.Player;
            return null;
        }

        private static CustomPropertyInfo? FindCustomProperty(Type? declaringType, string elementName)
        {
            while (declaringType != null)
            {
                if (SpaceCore.CustomProperties.TryGetValue(declaringType, out var props) && props.TryGetValue(elementName, out var cp))
                    return cp;
                declaringType = declaringType.BaseType;
            }
            return null;
        }

        private static void HandleVanillaUnknownElement(object? sender, XmlElementEventArgs e)
        {
            if (e.ObjectBeingDeserialized == null || e.Element == null || SpaceCore.CustomProperties.Count == 0)
                return;

            CustomPropertyInfo? cp = FindCustomProperty(e.ObjectBeingDeserialized.GetType(), e.Element.LocalName);
            if (cp == null)
                return;

            // 99% of custom properties (ExtraEquippables, PersonalCurrencies, questionsAsked) are empty elements
            if (!e.Element.HasChildNodes)
                return;

            try
            {
                XmlSerializer propSer = CustomPropSerializers.GetOrAdd((cp.PropertyType, cp.Name), static key =>
                {
                    Type[] extra = key.PropType.IsGenericType
                        ? new[] { typeof(Item), typeof(Character), typeof(StardewValley.TerrainFeatures.TerrainFeature) }.Concat(SpaceCore.ModTypes).ToArray()
                        : Type.EmptyTypes;
                    return new XmlSerializer(key.PropType, null, extra, new XmlRootAttribute(key.XmlName), null);
                });

                using var nodeReader = new XmlNodeReader(e.Element);
                object? deserialized = propSer.Deserialize(nodeReader);
                if (deserialized == null)
                    return;

                ApplyDeserializedCustomProperty(e.ObjectBeingDeserialized, cp, deserialized);
            }
            catch (Exception ex)
            {
                Log.Warn($"Failed to deserialize SpaceCore custom property '{cp.DeclaringType.Name}.{cp.Name}' via vanilla fast-path: {ex.Message}");
            }
        }

        private static void ApplyDeserializedCustomProperty(object target, CustomPropertyInfo cp, object deserialized)
        {
            object? existing = cp.Getter?.Invoke(null, new[] { target });
            if (existing != null && !ReferenceEquals(existing, deserialized) && existing is Netcode.INetSerializable)
            {
                Type existingType = existing.GetType();

                // NetDictionary (e.g. NetStringDictionary<Item, NetRef<Item>>, NetStringDictionary<int, NetIntDelta>):
                // copy via existing.Set(deserialized.Pairs)
                PropertyInfo? pairsProp = existingType.GetProperty("Pairs", BindingFlags.Public | BindingFlags.Instance);
                if (pairsProp != null)
                {
                    object? pairs = pairsProp.GetValue(deserialized);
                    if (pairs != null)
                    {
                        MethodInfo? setMethod = existingType.GetMethod("Set", new[] { pairsProp.PropertyType })
                            ?? existingType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                                .FirstOrDefault(m => m.Name == "Set" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsAssignableFrom(pairs.GetType()));
                        if (setMethod != null)
                        {
                            setMethod.Invoke(existing, new[] { pairs });
                            return;
                        }
                    }
                }

                // NetList / NetCollection (e.g. NetStringList): copy via existing.Set(deserialized)
                MethodInfo? listSet = existingType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == "Set" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsAssignableFrom(deserialized.GetType()));
                if (listSet != null)
                {
                    listSet.Invoke(existing, new[] { deserialized });
                    return;
                }

                // NetFieldBase<T, TSelf> (e.g. NetInt, NetString, NetBool): copy Value property
                PropertyInfo? valProp = existingType.GetProperty("Value", BindingFlags.Public | BindingFlags.Instance);
                if (valProp != null && valProp.CanRead && valProp.CanWrite)
                {
                    valProp.SetValue(existing, valProp.GetValue(deserialized));
                    return;
                }
            }

            cp.Setter?.Invoke(null, new[] { target, deserialized });
        }

        private static object DeserializeProxy<SType>(Stream stream, string farmerPath, bool fromSaveGame)
        {
            try
            {
                // get path to serialized SpaceCore data file FIRST before touching the stream
                string filePath;
                if (fromSaveGame)
                {
                    farmerPath = Path.Combine(Constants.SavesPath, SaveGamePatcher.SerializerManager.LoadFileContext);
                    string filename = typeof(SType) == typeof(Farmer)
                        ? SaveGamePatcher.SerializerManager.FarmerFilename
                        : SaveGamePatcher.SerializerManager.Filename;
                    filePath = Path.Combine(farmerPath, filename);
                }
                else
                {
                    filePath = Path.Combine(Path.GetDirectoryName(farmerPath), SaveGamePatcher.SerializerManager.FarmerFilename);
                }

                // load SpaceCore mod nodes metadata (typically empty [])
                OptimizedModNodeList modNodes = OptimizedModNodeList.LoadFromFile(filePath);

                // ULTRA-FAST PATH (99% of saves): zero RefEmit, zero XmlDocument DOM, zero 80 MB OuterXml!
                // Uses StardewValley.dll's pre-compiled C# SaveGameSerializer / FarmerSerializer directly
                // while preserving all SpaceCore.CustomProperties via OnUnknownElement.
                if (!modNodes.ModNodes.Any())
                {
                    XmlSerializer? vanillaSerializer = TryGetVanillaSerializer(typeof(SType));
                    if (vanillaSerializer != null)
                    {
                        long startPos = stream.CanSeek ? stream.Position : 0;
                        try
                        {
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            var events = new XmlDeserializationEvents
                            {
                                OnUnknownElement = HandleVanillaUnknownElement
                            };
                            var readerSettings = new XmlReaderSettings
                            {
                                CloseInput = false,
                                CheckCharacters = false,
                                DtdProcessing = DtdProcessing.Ignore
                            };
                            using var directReader = XmlReader.Create(stream, readerSettings);
                            object result = SaveReadSerializer.Read(vanillaSerializer, directReader, events);
                            Log.Trace($"DeserializeProxy<{typeof(SType).Name}> (vanilla pre-compiled fast-path): {sw.ElapsedMilliseconds}ms");
                            return result;
                        }
                        catch (Exception vanillaEx) when (stream.CanSeek)
                        {
                            Log.Trace($"Vanilla fast-path fallback for {typeof(SType).Name} ({vanillaEx.InnerException?.Message ?? vanillaEx.Message}); retrying with SpaceCore serializer.");
                            stream.Position = startPos;
                        }
                    }

                    // Fallback streaming path with SpaceCore's RefEmit serializer
                    var fallbackSerializer = SaveSerializer.GetSerializer(typeof(SType));
                    var swFallback = System.Diagnostics.Stopwatch.StartNew();
                    var fbSettings = new XmlReaderSettings
                    {
                        CloseInput = false,
                        CheckCharacters = false,
                        DtdProcessing = DtdProcessing.Ignore
                    };
                    using var directReaderFb = XmlReader.Create(stream, fbSettings);
                    object resultFb = fallbackSerializer.Deserialize(directReaderFb)!;
                    Log.Trace($"DeserializeProxy<{typeof(SType).Name}> (streaming zero-DOM): {swFallback.ElapsedMilliseconds}ms");
                    return resultFb;
                }

                // Non-empty SpaceCore mod nodes: inject via DOM, then read directly via XmlNodeReader
                // (still eliminates the 40-80 MB doc.OuterXml LOH string & 2nd XML text parse!)
                var serializer = SaveSerializer.GetSerializer(typeof(SType));
                XmlDocument doc = new();
                doc.Load(stream);
                SaveGamePatcher.RestoreModNodes(doc, doc, modNodes, "/1"); // <?xml ... ?> is 1

                using var nodeReader = new XmlNodeReader(doc);
                return serializer.Deserialize(nodeReader)!;
            }
            catch (Exception e)
            {
                Log.Warn("Failed to put mod data back into save, trying without it: " + e);
                stream.Position = 0;
                var serializer = SaveSerializer.GetSerializer(typeof(SType));
                using var reader = new XmlTextReader(stream);
                return serializer.Deserialize(reader)!;
            }
        }

        /****
        ** GetSaveEnumerator helpers
        ****/
        private static bool FindAndRemoveModNodes(XmlNode node, List<KeyValuePair<string, string>> modNodes, string currPath = "")
        {
            if (node.HasChildNodes)
            {
                for (int i = node.ChildNodes.Count - 1; i >= 0; --i)
                {
                    var child = node.ChildNodes[i];
                    if (SaveGamePatcher.FindAndRemoveModNodes(child, modNodes, $"{currPath}/{i}"))
                    {
                        modNodes.Add(new KeyValuePair<string, string>($"{currPath}/{i}", child.OuterXml));
                        node.RemoveChild(child);
                    }
                }
            }

            var attr = node.Attributes?["xsi:type"];
            if (attr == null)
                return false;

            if (attr.Value.StartsWith("Mods_"))
                return true;
            return false;
        }

        private static void SerializeProxy(XmlWriter origWriter, object obj)
        {
            Log.Info("starting SerializeProxy for obj: " + obj);

            var serializer = SaveSerializer.GetSerializer(obj.GetType());
            var modNodes = new List<KeyValuePair<string, string>>();

            // Stream directly to origWriter, diverting only xsi:type="Mods_*" subtrees (0 MemoryStream, 0 XmlDocument DOM!)
            using (var streamingWriter = new ModNodeExtractingXmlWriter(origWriter, modNodes))
            {
                serializer.Serialize(streamingWriter, obj);
                streamingWriter.Flush();
            }

            // To fix serialize bug in mobile platform
            if (Constants.TargetPlatform == GamePlatform.Android)
            {
                origWriter.Flush();
            }

            string filename = obj.GetType() == typeof(Farmer)
                ? SaveGamePatcher.SerializerManager.FarmerFilename
                : SaveGamePatcher.SerializerManager.Filename;

            // fix for android
            #region AndroidFix
            string saveGameName = Game1.GetSaveGameName();
            string filenameNoTmpString = saveGameName + "_" + Game1.uniqueIDForThisGame;
            string savesPath = AccessTools.Field(typeof(Game1), "savesPath").GetValue(null) as string;
            string saveGameFolderFullPath = Path.Combine(savesPath, filenameNoTmpString);
            if (Directory.Exists(saveGameFolderFullPath) is false)
            {
                Directory.CreateDirectory(saveGameFolderFullPath);
            }

            string writeTextAtFilePath = Path.Combine(saveGameFolderFullPath, filename);

            File.WriteAllText(
                writeTextAtFilePath,
                modNodes.Count == 0 ? "[]" : JsonConvert.SerializeObject(modNodes)
            );
            #endregion
            Log.Info("Saved serialize proxy for obj: " + obj);
        }

        /// <summary>
        /// Streaming <see cref="XmlWriter"/> wrapper that forwards normal elements directly to the underlying writer
        /// and diverts only <c>xsi:type="Mods_*"</c> subtrees into <c>modNodes</c>, eliminating the 20 MB MemoryStream
        /// and 500k-node XmlDocument DOM build on every Save &amp; QuickSave.
        /// </summary>
        private sealed class ModNodeExtractingXmlWriter : XmlWriter
        {
            private const string XsiNamespace = "http://www.w3.org/2001/XMLSchema-instance";

            private struct ElementFrame
            {
                public string Path;
                public int ChildCount;
            }

            private struct PendingAttr
            {
                public string? Prefix;
                public string LocalName;
                public string? Ns;
                public string Value;
            }

            private readonly XmlWriter Orig;
            private readonly List<KeyValuePair<string, string>> ModNodes;
            private readonly Stack<ElementFrame> Frames = new(32);
            private readonly List<PendingAttr> PendingAttrs = new(8);
            private readonly System.Text.StringBuilder AttrValueBuf = new(64);

            private bool HasPendingStart;
            private string? PendingPrefix;
            private string PendingLocalName = "";
            private string? PendingNs;
            private string PendingPath = "";

            private bool InPendingAttr;
            private string? CurAttrPrefix;
            private string CurAttrLocalName = "";
            private string? CurAttrNs;

            private int DivertDepth;
            private StringWriter? DivertBuf;
            private XmlWriter? DivertWriter;
            private string DivertPath = "";

            public ModNodeExtractingXmlWriter(XmlWriter orig, List<KeyValuePair<string, string>> modNodes)
            {
                this.Orig = orig;
                this.ModNodes = modNodes;
                // Root document frame: <?xml ...?> is child 0, root element (<SaveGame>/<Farmer>) is child 1 -> "/1/1"
                this.Frames.Push(new ElementFrame { Path = "/1", ChildCount = 1 });
            }

            private XmlWriter Active => this.DivertDepth > 0 ? this.DivertWriter! : this.Orig;

            private void FlushPendingStart()
            {
                if (!this.HasPendingStart)
                    return;
                this.HasPendingStart = false;

                bool isModNode = false;
                bool hasXsiDecl = false;
                for (int i = 0; i < this.PendingAttrs.Count; i++)
                {
                    var a = this.PendingAttrs[i];
                    if (a.LocalName == "xsi" && a.Prefix == "xmlns")
                        hasXsiDecl = true;
                    if (a.LocalName == "type"
                        && (a.Prefix == "xsi" || a.Ns == XsiNamespace)
                        && a.Value.StartsWith("Mods_", StringComparison.Ordinal))
                    {
                        isModNode = true;
                    }
                }

                if (isModNode)
                {
                    this.DivertPath = this.PendingPath;
                    this.DivertBuf = new StringWriter();
                    this.DivertWriter = XmlWriter.Create(this.DivertBuf, new XmlWriterSettings
                    {
                        OmitXmlDeclaration = true,
                        ConformanceLevel = ConformanceLevel.Fragment
                    });
                    this.DivertDepth = 1;

                    this.DivertWriter.WriteStartElement(this.PendingPrefix, this.PendingLocalName, this.PendingNs);
                    if (!hasXsiDecl)
                        this.DivertWriter.WriteAttributeString("xmlns", "xsi", null, XsiNamespace);
                    for (int i = 0; i < this.PendingAttrs.Count; i++)
                    {
                        var a = this.PendingAttrs[i];
                        this.DivertWriter.WriteAttributeString(a.Prefix, a.LocalName, a.Ns, a.Value);
                    }
                    this.PendingAttrs.Clear();
                    return;
                }

                this.Orig.WriteStartElement(this.PendingPrefix, this.PendingLocalName, this.PendingNs);
                for (int i = 0; i < this.PendingAttrs.Count; i++)
                {
                    var a = this.PendingAttrs[i];
                    this.Orig.WriteAttributeString(a.Prefix, a.LocalName, a.Ns, a.Value);
                }
                this.PendingAttrs.Clear();
                this.Frames.Push(new ElementFrame { Path = this.PendingPath, ChildCount = 0 });
            }

            public override System.Xml.WriteState WriteState =>
                this.InPendingAttr ? System.Xml.WriteState.Attribute :
                this.HasPendingStart ? System.Xml.WriteState.Element :
                this.Active.WriteState;

            public override void WriteStartDocument() => this.Orig.WriteStartDocument();
            public override void WriteStartDocument(bool standalone) => this.Orig.WriteStartDocument(standalone);
            public override void WriteEndDocument()
            {
                this.FlushPendingStart();
                this.Orig.WriteEndDocument();
            }
            public override void WriteDocType(string name, string? pubid, string? sysid, string? subset) =>
                this.Orig.WriteDocType(name, pubid, sysid, subset);

            public override void WriteStartElement(string? prefix, string localName, string? ns)
            {
                if (this.DivertDepth > 0)
                {
                    this.DivertDepth++;
                    this.DivertWriter!.WriteStartElement(prefix, localName, ns);
                    return;
                }

                this.FlushPendingStart();

                var parent = this.Frames.Pop();
                int idx = parent.ChildCount++;
                this.Frames.Push(parent);

                this.HasPendingStart = true;
                this.PendingPrefix = prefix;
                this.PendingLocalName = localName;
                this.PendingNs = ns;
                this.PendingPath = $"{parent.Path}/{idx}";
                this.PendingAttrs.Clear();
            }

            public override void WriteEndElement()
            {
                this.FlushPendingStart();
                if (this.DivertDepth > 0)
                {
                    this.DivertWriter!.WriteEndElement();
                    if (--this.DivertDepth == 0)
                    {
                        this.DivertWriter.Flush();
                        this.DivertWriter.Dispose();
                        this.ModNodes.Add(new KeyValuePair<string, string>(this.DivertPath, this.DivertBuf!.ToString()));
                        this.DivertWriter = null;
                        this.DivertBuf = null;
                    }
                    return;
                }

                this.Orig.WriteEndElement();
                if (this.Frames.Count > 1)
                    this.Frames.Pop();
            }

            public override void WriteFullEndElement()
            {
                this.FlushPendingStart();
                if (this.DivertDepth > 0)
                {
                    this.DivertWriter!.WriteFullEndElement();
                    if (--this.DivertDepth == 0)
                    {
                        this.DivertWriter.Flush();
                        this.DivertWriter.Dispose();
                        this.ModNodes.Add(new KeyValuePair<string, string>(this.DivertPath, this.DivertBuf!.ToString()));
                        this.DivertWriter = null;
                        this.DivertBuf = null;
                    }
                    return;
                }

                this.Orig.WriteFullEndElement();
                if (this.Frames.Count > 1)
                    this.Frames.Pop();
            }

            public override void WriteStartAttribute(string? prefix, string localName, string? ns)
            {
                if (this.HasPendingStart)
                {
                    this.InPendingAttr = true;
                    this.CurAttrPrefix = prefix;
                    this.CurAttrLocalName = localName;
                    this.CurAttrNs = ns;
                    this.AttrValueBuf.Clear();
                    return;
                }

                this.Active.WriteStartAttribute(prefix, localName, ns);
            }

            public override void WriteEndAttribute()
            {
                if (this.InPendingAttr)
                {
                    this.InPendingAttr = false;
                    this.PendingAttrs.Add(new PendingAttr
                    {
                        Prefix = this.CurAttrPrefix,
                        LocalName = this.CurAttrLocalName,
                        Ns = this.CurAttrNs,
                        Value = this.AttrValueBuf.ToString()
                    });
                    return;
                }

                this.Active.WriteEndAttribute();
            }

            public override void WriteString(string? text)
            {
                if (this.InPendingAttr)
                {
                    this.AttrValueBuf.Append(text);
                    return;
                }

                this.FlushPendingStart();
                this.Active.WriteString(text);
            }

            public override void WriteCData(string? text) { this.FlushPendingStart(); this.Active.WriteCData(text); }
            public override void WriteComment(string? text) { this.FlushPendingStart(); this.Active.WriteComment(text); }
            public override void WriteProcessingInstruction(string name, string? text) { this.FlushPendingStart(); this.Active.WriteProcessingInstruction(name, text); }
            public override void WriteEntityRef(string name)
            {
                if (this.InPendingAttr) { this.AttrValueBuf.Append('&').Append(name).Append(';'); return; }
                this.FlushPendingStart();
                this.Active.WriteEntityRef(name);
            }
            public override void WriteCharEntity(char ch)
            {
                if (this.InPendingAttr) { this.AttrValueBuf.Append(ch); return; }
                this.FlushPendingStart();
                this.Active.WriteCharEntity(ch);
            }
            public override void WriteWhitespace(string? ws)
            {
                if (this.InPendingAttr) { this.AttrValueBuf.Append(ws); return; }
                this.FlushPendingStart();
                this.Active.WriteWhitespace(ws);
            }
            public override void WriteSurrogateCharEntity(char lowChar, char highChar)
            {
                if (this.InPendingAttr) { this.AttrValueBuf.Append(highChar).Append(lowChar); return; }
                this.FlushPendingStart();
                this.Active.WriteSurrogateCharEntity(lowChar, highChar);
            }
            public override void WriteChars(char[] buffer, int index, int count)
            {
                if (this.InPendingAttr) { this.AttrValueBuf.Append(buffer, index, count); return; }
                this.FlushPendingStart();
                this.Active.WriteChars(buffer, index, count);
            }
            public override void WriteRaw(char[] buffer, int index, int count)
            {
                if (this.InPendingAttr) { this.AttrValueBuf.Append(buffer, index, count); return; }
                this.FlushPendingStart();
                this.Active.WriteRaw(buffer, index, count);
            }
            public override void WriteRaw(string data)
            {
                if (this.InPendingAttr) { this.AttrValueBuf.Append(data); return; }
                this.FlushPendingStart();
                this.Active.WriteRaw(data);
            }
            public override void WriteBase64(byte[] buffer, int index, int count)
            {
                if (this.InPendingAttr) { this.AttrValueBuf.Append(Convert.ToBase64String(buffer, index, count)); return; }
                this.FlushPendingStart();
                this.Active.WriteBase64(buffer, index, count);
            }

            public override string? LookupPrefix(string ns)
            {
                if (this.HasPendingStart)
                {
                    for (int i = 0; i < this.PendingAttrs.Count; i++)
                    {
                        var a = this.PendingAttrs[i];
                        if (a.Prefix == "xmlns" && a.Value == ns)
                            return a.LocalName;
                        if (a.LocalName == "xmlns" && string.IsNullOrEmpty(a.Prefix) && a.Value == ns)
                            return "";
                    }
                }
                return this.Active.LookupPrefix(ns);
            }

            public override void Flush()
            {
                this.FlushPendingStart();
                this.Active.Flush();
            }

            public override void Close()
            {
                // Do not close origWriter; caller owns it
                this.FlushPendingStart();
            }
        }
    }

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.WriteXml))]
    // *grumbles something about inlining and MacOS*
    public static class RedirectGetSerializerForNonWindowsPatch1
    {
        public static IEnumerable<CodeInstruction> Transpiler(ILGenerator gen, MethodBase original, IEnumerable<CodeInstruction> insns)
        {
            List<CodeInstruction> ret = new();

            foreach (var insn in insns)
            {
                if (insn.operand is MethodInfo meth && meth == AccessTools.Method(typeof(SaveSerializer), nameof(SaveSerializer.GetSerializer)))
                {
                    insn.operand = AccessTools.Method(typeof(RedirectGetSerializerForNonWindowsPatch1), nameof(RedirectGetSerializerForNonWindowsPatch1.GetSerializerProxy));
                }
                ret.Add(insn);
            }

            return ret;
        }

        public static XmlSerializer GetSerializerProxy(Type type)
        {
            return SaveGamePatcher.SerializerManager.InitializeSerializer(type);
        }
    }
    [HarmonyPatch(typeof(Inventory), nameof(Inventory.ReadXml))]
    public static class RedirectGetSerializerForNonWindowsPatch2
    {
        public static IEnumerable<CodeInstruction> Transpiler(ILGenerator gen, MethodBase original, IEnumerable<CodeInstruction> insns)
        {
            return RedirectGetSerializerForNonWindowsPatch1.Transpiler(gen, original, insns);
        }
    }
}
