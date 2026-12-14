#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Serialization;
using Microsoft.Xna.Framework;
using Microsoft.Xml.Serialization.GeneratedAssembly;
using SpaceCore.Patches;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Network;
using StardewValley.Quests;
using StardewValley.TerrainFeatures;

namespace SpaceCore.Framework;

/// <summary>Use the game's compiled readers and zero-RefEmit leaf serializers for the XML stream.</summary>
internal sealed class SaveReadSerializer(Type type, Func<XmlSerializationReader1, object> read) : XmlSerializer
{
    private const string XsiNamespace = "http://www.w3.org/2001/XMLSchema-instance";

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
        [typeof(Options)] = new(typeof(Options), r => r.Read738_Options()),
        [typeof(FarmerPair)] = new(typeof(FarmerPair), r => r.Read553_FarmerPair()),
        [typeof(NetMutex)] = new(typeof(NetMutex), r => r.Read691_NetMutex())
    };

    // Sealed primitive/struct/array types used heavily as keys & values in SerializableDictionary<K, V>
    // (Vector2 alone is deserialized 30,000+ times per save!). They can NEVER hold SpaceCore mod subtypes,
    // so zero-RefEmit direct XML readers/writers work for both reads AND writes without ever invoking TempAssembly.
    private static readonly Dictionary<Type, XmlSerializer> LeafSerializers = new()
    {
        [typeof(Vector2)] = new FastLeafSerializer(typeof(Vector2), ReadVector2, WriteVector2),
        [typeof(Point)] = new FastLeafSerializer(typeof(Point), ReadPoint, WritePoint),
        [typeof(string)] = new FastLeafSerializer(typeof(string), ReadString, WriteString),
        [typeof(int)] = new FastLeafSerializer(typeof(int), ReadInt32, WriteInt32),
        [typeof(long)] = new FastLeafSerializer(typeof(long), ReadInt64, WriteInt64),
        [typeof(bool)] = new FastLeafSerializer(typeof(bool), ReadBoolean, WriteBoolean),
        [typeof(uint)] = new FastLeafSerializer(typeof(uint), ReadUInt32, WriteUInt32),
        [typeof(float)] = new FastLeafSerializer(typeof(float), ReadSingle, WriteSingle),
        [typeof(double)] = new FastLeafSerializer(typeof(double), ReadDouble, WriteDouble),
        [typeof(int[])] = new FastLeafSerializer(typeof(int[]), ReadIntArray, WriteIntArray),
        [typeof(bool[])] = new FastLeafSerializer(typeof(bool[]), ReadBoolArray, WriteBoolArray),
        [typeof(string[])] = new FastLeafSerializer(typeof(string[]), ReadStringArray, WriteStringArray),
        [typeof(long[])] = new FastLeafSerializer(typeof(long[]), ReadLongArray, WriteLongArray),
    };

    private static readonly ConcurrentDictionary<Type, XmlSerializer> XmlSerializableSerializers = new();

    [ThreadStatic] private static XmlReader? input;
    [ThreadStatic] private static Stack<CompiledReader>? available;

    private volatile bool used;

    public static XmlSerializer? ForNestedType(Type type)
    {
        if (LeafSerializers.TryGetValue(type, out var leaf))
            return leaf;

        if (input == null)
            return null;

        if (Nested.TryGetValue(type, out var serializer))
        {
            serializer.used = true;
            return serializer;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(SerializableDictionary<,>))
            return XmlSerializableSerializers.GetOrAdd(type, static t => new FastXmlSerializableSerializer(t));

        return null;
    }

    // Run only from the delayed SaveLoaded warmup. A quick save can still request Full immediately.
    public static void WarmWriters()
    {
        foreach (var serializer in Nested.Values)
        {
            if (serializer.used)
            {
                _ = serializer.Full;
                System.Threading.Thread.Sleep(25);
            }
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

    private static object? ReadString(XmlReader r)
    {
        r.MoveToContent();
        if (r.NodeType != XmlNodeType.Element)
            return null;
        if (r.GetAttribute("nil", XsiNamespace) is "true" or "1")
        {
            r.Skip();
            return null;
        }
        return r.ReadElementContentAsString();
    }

    private static void WriteString(XmlWriter w, object? value)
    {
        if (value is null)
        {
            w.WriteStartElement("string");
            w.WriteAttributeString("xsi", "nil", XsiNamespace, "true");
            w.WriteEndElement();
        }
        else
        {
            w.WriteElementString("string", (string)value);
        }
    }

    private static object ReadInt32(XmlReader r)
    {
        r.MoveToContent();
        return r.ReadElementContentAsInt();
    }

    private static void WriteInt32(XmlWriter w, object? value)
        => w.WriteElementString("int", XmlConvert.ToString((int)value!));

    private static object ReadInt64(XmlReader r)
    {
        r.MoveToContent();
        return r.ReadElementContentAsLong();
    }

    private static void WriteInt64(XmlWriter w, object? value)
        => w.WriteElementString("long", XmlConvert.ToString((long)value!));

    private static object ReadBoolean(XmlReader r)
    {
        r.MoveToContent();
        return r.ReadElementContentAsBoolean();
    }

    private static void WriteBoolean(XmlWriter w, object? value)
        => w.WriteElementString("boolean", XmlConvert.ToString((bool)value!));

    private static object ReadUInt32(XmlReader r)
    {
        r.MoveToContent();
        return XmlConvert.ToUInt32(r.ReadElementContentAsString());
    }

    private static void WriteUInt32(XmlWriter w, object? value)
        => w.WriteElementString("unsignedInt", XmlConvert.ToString((uint)value!));

    private static object ReadSingle(XmlReader r)
    {
        r.MoveToContent();
        return r.ReadElementContentAsFloat();
    }

    private static void WriteSingle(XmlWriter w, object? value)
        => w.WriteElementString("float", XmlConvert.ToString((float)value!));

    private static object ReadDouble(XmlReader r)
    {
        r.MoveToContent();
        return r.ReadElementContentAsDouble();
    }

    private static void WriteDouble(XmlWriter w, object? value)
        => w.WriteElementString("double", XmlConvert.ToString((double)value!));

    private static object ReadVector2(XmlReader r)
    {
        r.MoveToContent();
        if (r.IsEmptyElement)
        {
            r.Read();
            return Vector2.Zero;
        }
        float x = 0f, y = 0f;
        r.ReadStartElement();
        while (r.NodeType != XmlNodeType.EndElement && r.NodeType != XmlNodeType.None)
        {
            if (r.NodeType == XmlNodeType.Element)
            {
                if (r.LocalName == "X")
                    x = r.ReadElementContentAsFloat();
                else if (r.LocalName == "Y")
                    y = r.ReadElementContentAsFloat();
                else
                    r.Skip();
            }
            else
            {
                r.Read();
            }
        }
        if (r.NodeType == XmlNodeType.EndElement)
            r.ReadEndElement();
        return new Vector2(x, y);
    }

    private static void WriteVector2(XmlWriter w, object? value)
    {
        Vector2 v = (Vector2)value!;
        w.WriteStartElement("Vector2");
        w.WriteElementString("X", XmlConvert.ToString(v.X));
        w.WriteElementString("Y", XmlConvert.ToString(v.Y));
        w.WriteEndElement();
    }

    private static object ReadPoint(XmlReader r)
    {
        r.MoveToContent();
        if (r.IsEmptyElement)
        {
            r.Read();
            return Point.Zero;
        }
        int x = 0, y = 0;
        r.ReadStartElement();
        while (r.NodeType != XmlNodeType.EndElement && r.NodeType != XmlNodeType.None)
        {
            if (r.NodeType == XmlNodeType.Element)
            {
                if (r.LocalName == "X")
                    x = r.ReadElementContentAsInt();
                else if (r.LocalName == "Y")
                    y = r.ReadElementContentAsInt();
                else
                    r.Skip();
            }
            else
            {
                r.Read();
            }
        }
        if (r.NodeType == XmlNodeType.EndElement)
            r.ReadEndElement();
        return new Point(x, y);
    }

    private static void WritePoint(XmlWriter w, object? value)
    {
        Point p = (Point)value!;
        w.WriteStartElement("Point");
        w.WriteElementString("X", XmlConvert.ToString(p.X));
        w.WriteElementString("Y", XmlConvert.ToString(p.Y));
        w.WriteEndElement();
    }

    private static object? ReadIntArray(XmlReader r)
    {
        r.MoveToContent();
        if (r.GetAttribute("nil", XsiNamespace) is "true" or "1") { r.Skip(); return null; }
        if (r.IsEmptyElement) { r.Read(); return Array.Empty<int>(); }
        var list = new List<int>();
        r.ReadStartElement();
        while (r.NodeType != XmlNodeType.EndElement && r.NodeType != XmlNodeType.None)
        {
            if (r.NodeType == XmlNodeType.Element)
            {
                if (r.LocalName == "int") list.Add(r.ReadElementContentAsInt());
                else r.Skip();
            }
            else r.Read();
        }
        if (r.NodeType == XmlNodeType.EndElement) r.ReadEndElement();
        return list.ToArray();
    }

    private static void WriteIntArray(XmlWriter w, object? value)
    {
        if (value is not int[] arr)
        {
            w.WriteStartElement("ArrayOfInt");
            w.WriteAttributeString("xsi", "nil", XsiNamespace, "true");
            w.WriteEndElement();
            return;
        }
        w.WriteStartElement("ArrayOfInt");
        for (int i = 0; i < arr.Length; i++)
            w.WriteElementString("int", XmlConvert.ToString(arr[i]));
        w.WriteEndElement();
    }

    private static object? ReadBoolArray(XmlReader r)
    {
        r.MoveToContent();
        if (r.GetAttribute("nil", XsiNamespace) is "true" or "1") { r.Skip(); return null; }
        if (r.IsEmptyElement) { r.Read(); return Array.Empty<bool>(); }
        var list = new List<bool>();
        r.ReadStartElement();
        while (r.NodeType != XmlNodeType.EndElement && r.NodeType != XmlNodeType.None)
        {
            if (r.NodeType == XmlNodeType.Element)
            {
                if (r.LocalName == "boolean") list.Add(r.ReadElementContentAsBoolean());
                else r.Skip();
            }
            else r.Read();
        }
        if (r.NodeType == XmlNodeType.EndElement) r.ReadEndElement();
        return list.ToArray();
    }

    private static void WriteBoolArray(XmlWriter w, object? value)
    {
        if (value is not bool[] arr)
        {
            w.WriteStartElement("ArrayOfBoolean");
            w.WriteAttributeString("xsi", "nil", XsiNamespace, "true");
            w.WriteEndElement();
            return;
        }
        w.WriteStartElement("ArrayOfBoolean");
        for (int i = 0; i < arr.Length; i++)
            w.WriteElementString("boolean", XmlConvert.ToString(arr[i]));
        w.WriteEndElement();
    }

    private static object? ReadStringArray(XmlReader r)
    {
        r.MoveToContent();
        if (r.GetAttribute("nil", XsiNamespace) is "true" or "1") { r.Skip(); return null; }
        if (r.IsEmptyElement) { r.Read(); return Array.Empty<string>(); }
        var list = new List<string?>();
        r.ReadStartElement();
        while (r.NodeType != XmlNodeType.EndElement && r.NodeType != XmlNodeType.None)
        {
            if (r.NodeType == XmlNodeType.Element)
            {
                if (r.LocalName == "string") list.Add((string?)ReadString(r));
                else r.Skip();
            }
            else r.Read();
        }
        if (r.NodeType == XmlNodeType.EndElement) r.ReadEndElement();
        return list.ToArray();
    }

    private static void WriteStringArray(XmlWriter w, object? value)
    {
        if (value is not string?[] arr)
        {
            w.WriteStartElement("ArrayOfString");
            w.WriteAttributeString("xsi", "nil", XsiNamespace, "true");
            w.WriteEndElement();
            return;
        }
        w.WriteStartElement("ArrayOfString");
        for (int i = 0; i < arr.Length; i++)
            WriteString(w, arr[i]);
        w.WriteEndElement();
    }

    private static object? ReadLongArray(XmlReader r)
    {
        r.MoveToContent();
        if (r.GetAttribute("nil", XsiNamespace) is "true" or "1") { r.Skip(); return null; }
        if (r.IsEmptyElement) { r.Read(); return Array.Empty<long>(); }
        var list = new List<long>();
        r.ReadStartElement();
        while (r.NodeType != XmlNodeType.EndElement && r.NodeType != XmlNodeType.None)
        {
            if (r.NodeType == XmlNodeType.Element)
            {
                if (r.LocalName == "long") list.Add(r.ReadElementContentAsLong());
                else r.Skip();
            }
            else r.Read();
        }
        if (r.NodeType == XmlNodeType.EndElement) r.ReadEndElement();
        return list.ToArray();
    }

    private static void WriteLongArray(XmlWriter w, object? value)
    {
        if (value is not long[] arr)
        {
            w.WriteStartElement("ArrayOfLong");
            w.WriteAttributeString("xsi", "nil", XsiNamespace, "true");
            w.WriteEndElement();
            return;
        }
        w.WriteStartElement("ArrayOfLong");
        for (int i = 0; i < arr.Length; i++)
            w.WriteElementString("long", XmlConvert.ToString(arr[i]));
        w.WriteEndElement();
    }

    private sealed class FastLeafSerializer(Type type, Func<XmlReader, object?> readValue, Action<XmlWriter, object?> writeValue) : XmlSerializer
    {
        [ThreadStatic] private static ForwardReader? cachedReader;
        [ThreadStatic] private static ForwardWriter? cachedWriter;

        public override bool CanDeserialize(XmlReader xmlReader) => true;

        protected override XmlSerializationReader CreateReader()
            => cachedReader ??= new ForwardReader();

        protected override object Deserialize(XmlSerializationReader reader)
            => readValue(((ForwardReader)reader).Source)!;

        protected override XmlSerializationWriter CreateWriter()
            => cachedWriter ??= new ForwardWriter();

        protected override void Serialize(object? value, XmlSerializationWriter writer)
            => writeValue(((ForwardWriter)writer).Output, value);

        public override string ToString() => $"FastLeafSerializer<{type.Name}>";
    }

    private sealed class FastXmlSerializableSerializer(Type type) : XmlSerializer
    {
        [ThreadStatic] private static ForwardReader? cachedReader;

        private XmlSerializer Full => SaveGamePatcher.SerializerManager.InitializeSerializer(type);

        public override bool CanDeserialize(XmlReader xmlReader) => Full.CanDeserialize(xmlReader);

        protected override XmlSerializationReader CreateReader()
            => cachedReader ??= new ForwardReader();

        protected override object Deserialize(XmlSerializationReader reader)
        {
            XmlReader r = ((ForwardReader)reader).Source;
            r.MoveToContent();
            if (r.GetAttribute("nil", XsiNamespace) is "true" or "1")
            {
                r.Skip();
                return null!;
            }
            var obj = (IXmlSerializable)Activator.CreateInstance(type)!;
            obj.ReadXml(r);
            return obj;
        }

        protected override XmlSerializationWriter CreateWriter() => new ForwardWriter();

        protected override void Serialize(object? value, XmlSerializationWriter writer)
            => Full.Serialize(((ForwardWriter)writer).Output, value);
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
