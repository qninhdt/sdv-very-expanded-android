#nullable enable
using System;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Serialization;
using Microsoft.Xml.Serialization.GeneratedAssembly;
using SpaceCore.Patches;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Network;
using StardewValley.Quests;
using StardewValley.TerrainFeatures;

namespace SpaceCore.Framework;

/// <summary>Use the game's compiled readers only for the zero-mod-node XML stream.</summary>
internal sealed class SaveReadSerializer(Type type, Func<XmlSerializationReader1, object> read) : XmlSerializer
{
    // The generated serializer constructors call XmlSerializer(Type), which builds an unused second serializer.
    public static readonly XmlSerializer Save = new SaveReadSerializer(typeof(SaveGame), r => r.Read762_SaveGame());
    public static readonly XmlSerializer Player = new SaveReadSerializer(typeof(Farmer), r => r.Read552_Farmer());

    private static readonly Dictionary<Type, SaveReadSerializer> Nested = new()
    {
        [typeof(Item)] = new(typeof(Item), r => r.Read571_Item()),
        [typeof(StardewValley.Object)] = new(typeof(StardewValley.Object), r => r.Read702_Object()),
        [typeof(TerrainFeature)] = new(typeof(TerrainFeature), r => r.Read810_TerrainFeature()),
        [typeof(DescriptionElement)] = new(typeof(DescriptionElement), r => r.Read747_DescriptionElement()),
        [typeof(Inventory)] = new(typeof(Inventory), r => r.Read568_items()),
        [typeof(Friendship)] = new(typeof(Friendship), r => r.Read560_Friendship()),
        [typeof(FarmAnimal)] = new(typeof(FarmAnimal), r => r.Read551_FarmAnimal()),
        [typeof(LocationWeather)] = new(typeof(LocationWeather), r => r.Read682_LocationWeather()),
        [typeof(Options)] = new(typeof(Options), r => r.Read738_Options())
    };

    [ThreadStatic] private static XmlReader? input;
    [ThreadStatic] private static Stack<CompiledReader>? available;

    private volatile bool used;

    public static XmlSerializer? ForNestedType(Type type)
    {
        if (input == null || !Nested.TryGetValue(type, out var serializer))
            return null;
        serializer.used = true;
        return serializer;
    }

    // Run only from the delayed SaveLoaded warmup. A quick save can still request Full immediately.
    public static void WarmWriters()
    {
        foreach (var serializer in Nested.Values)
        {
            if (serializer.used)
                _ = serializer.Full;
        }
    }

    public static object Read(XmlSerializer serializer, XmlReader source, XmlDeserializationEvents events)
    {
        var previous = (input, available);
        input = source;
        available = new();
        try { return serializer.Deserialize(source, events)!; }
        finally { (input, available) = previous; }
    }

    // SerializableDictionary caches serializers in static fields. All writes and other streams
    // must still use SpaceCore's full serializer, including types registered by mods.
    private XmlSerializer Full => SaveGamePatcher.SerializerManager.InitializeSerializer(type);
    public override bool CanDeserialize(XmlReader xmlReader) => Full.CanDeserialize(xmlReader);
    protected override XmlSerializationWriter CreateWriter() => new ForwardWriter();
    protected override void Serialize(object? value, XmlSerializationWriter writer)
        => Full.Serialize(((ForwardWriter)writer).Output, value);

    protected override XmlSerializationReader CreateReader()
        => available == null ? new ForwardReader()
            : available.TryPop(out var reader) ? reader : new CompiledReader();

    protected override object Deserialize(XmlSerializationReader reader)
    {
        if (reader is ForwardReader forward)
            return Full.Deserialize(forward.Source)!;

        var compiled = (CompiledReader)reader;
        if (compiled.Source != input)
            return Full.Deserialize(compiled.Source)!;

        object result = read(compiled);
        available!.Push(compiled);
        return result;
    }

    private sealed class CompiledReader : XmlSerializationReader1
    {
        public XmlReader Source => Reader;
        private XmlNameTable? names;

        protected override void InitIDs()
        {
            // Generated IDs are interned strings. Only reuse them within the same name table.
            if (names != null && names == Reader.NameTable)
                return;
            base.InitIDs();
            names = Reader.NameTable;
        }
    }

    private sealed class ForwardReader : XmlSerializationReader
    {
        public XmlReader Source => Reader;
        protected override void InitIDs() { }
        protected override void InitCallbacks() { }
    }

    private sealed class ForwardWriter : XmlSerializationWriter
    {
        public XmlWriter Output => Writer;
        protected override void InitCallbacks() { }
    }
}
