using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BlockBuilder.World
{
    /// <summary>
    /// The NBT tag types, by their on-disk ids (minecraft.wiki, NBT format).
    /// </summary>
    public enum NbtTagType : byte
    {
        End = 0,
        Byte = 1,
        Short = 2,
        Int = 3,
        Long = 4,
        Float = 5,
        Double = 6,
        ByteArray = 7,
        String = 8,
        List = 9,
        Compound = 10,
        IntArray = 11,
        LongArray = 12,
    }

    /// <summary>
    /// One NBT tag. A tag carries its <see cref="Type"/> and a value; the typed
    /// properties return the value when the type matches and throw otherwise, so
    /// a wrong read fails loudly instead of returning a silent default.
    ///
    /// Clean-room: the format is the public one documented on minecraft.wiki.
    /// Nothing here comes from Mojang's or anyone else's code.
    /// </summary>
    public sealed class NbtTag
    {
        public NbtTagType Type { get; }
        private readonly object _value;

        private NbtTag(NbtTagType type, object value)
        {
            Type = type;
            _value = value;
        }

        public static NbtTag Byte(sbyte v) => new NbtTag(NbtTagType.Byte, v);
        public static NbtTag Short(short v) => new NbtTag(NbtTagType.Short, v);
        public static NbtTag Int(int v) => new NbtTag(NbtTagType.Int, v);
        public static NbtTag Long(long v) => new NbtTag(NbtTagType.Long, v);
        public static NbtTag Float(float v) => new NbtTag(NbtTagType.Float, v);
        public static NbtTag Double(double v) => new NbtTag(NbtTagType.Double, v);
        public static NbtTag String(string v) =>
            new NbtTag(NbtTagType.String, v ?? throw new ArgumentNullException(nameof(v)));
        public static NbtTag ByteArray(byte[] v) =>
            new NbtTag(NbtTagType.ByteArray, v ?? throw new ArgumentNullException(nameof(v)));
        public static NbtTag IntArray(int[] v) =>
            new NbtTag(NbtTagType.IntArray, v ?? throw new ArgumentNullException(nameof(v)));
        public static NbtTag LongArray(long[] v) =>
            new NbtTag(NbtTagType.LongArray, v ?? throw new ArgumentNullException(nameof(v)));
        public static NbtTag List(NbtList v) =>
            new NbtTag(NbtTagType.List, v ?? throw new ArgumentNullException(nameof(v)));
        public static NbtTag Compound(NbtCompound v) =>
            new NbtTag(NbtTagType.Compound, v ?? throw new ArgumentNullException(nameof(v)));

        private T As<T>(NbtTagType expected)
        {
            if (Type != expected)
                throw new InvalidOperationException($"tag is {Type}, not {expected}");
            return (T)_value;
        }

        public sbyte AsByte => As<sbyte>(NbtTagType.Byte);
        public short AsShort => As<short>(NbtTagType.Short);
        public int AsInt => As<int>(NbtTagType.Int);
        public long AsLong => As<long>(NbtTagType.Long);
        public float AsFloat => As<float>(NbtTagType.Float);
        public double AsDouble => As<double>(NbtTagType.Double);
        public string AsString => As<string>(NbtTagType.String);
        public byte[] AsByteArray => As<byte[]>(NbtTagType.ByteArray);
        public int[] AsIntArray => As<int[]>(NbtTagType.IntArray);
        public long[] AsLongArray => As<long[]>(NbtTagType.LongArray);
        public NbtList AsList => As<NbtList>(NbtTagType.List);
        public NbtCompound AsCompound => As<NbtCompound>(NbtTagType.Compound);

        /// <summary>A whole-number value from Byte, Short, Int or Long.</summary>
        public long AsIntegral => Type switch
        {
            NbtTagType.Byte => AsByte,
            NbtTagType.Short => AsShort,
            NbtTagType.Int => AsInt,
            NbtTagType.Long => AsLong,
            _ => throw new InvalidOperationException($"tag {Type} is not an integer"),
        };

        public override string ToString() => Type switch
        {
            NbtTagType.ByteArray => $"ByteArray[{AsByteArray.Length}]",
            NbtTagType.IntArray => $"IntArray[{AsIntArray.Length}]",
            NbtTagType.LongArray => $"LongArray[{AsLongArray.Length}]",
            NbtTagType.List => AsList.ToString(),
            NbtTagType.Compound => AsCompound.ToString(),
            _ => $"{Type}({_value})",
        };
    }

    /// <summary>A list of tags, all of one element type (NBT's TAG_List).</summary>
    public sealed class NbtList : IEnumerable<NbtTag>
    {
        public NbtTagType ElementType { get; private set; }
        private readonly List<NbtTag> _items = new List<NbtTag>();

        public NbtList(NbtTagType elementType) => ElementType = elementType;

        public int Count => _items.Count;
        public NbtTag this[int i] => _items[i];

        public void Add(NbtTag tag)
        {
            if (tag == null) throw new ArgumentNullException(nameof(tag));
            // An empty list carries element type End; the first real item sets it.
            if (_items.Count == 0 && ElementType == NbtTagType.End)
                ElementType = tag.Type;
            if (tag.Type != ElementType)
                throw new InvalidOperationException(
                    $"list element is {tag.Type}, list holds {ElementType}");
            _items.Add(tag);
        }

        public IEnumerator<NbtTag> GetEnumerator() => _items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public override string ToString() => $"List<{ElementType}>[{_items.Count}]";
    }

    /// <summary>
    /// A map of name to tag (NBT's TAG_Compound). Key order is preserved so a
    /// read-then-write round-trips to the same bytes.
    /// </summary>
    public sealed class NbtCompound : IEnumerable<KeyValuePair<string, NbtTag>>
    {
        private readonly List<string> _order = new List<string>();
        private readonly Dictionary<string, NbtTag> _map = new Dictionary<string, NbtTag>();

        public int Count => _order.Count;
        public IReadOnlyList<string> Keys => _order;

        public NbtTag this[string key]
        {
            get => _map[key];
            set => Set(key, value);
        }

        public void Set(string key, NbtTag tag)
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (tag == null) throw new ArgumentNullException(nameof(tag));
            if (!_map.ContainsKey(key)) _order.Add(key);
            _map[key] = tag;
        }

        public bool Contains(string key) => _map.ContainsKey(key);
        public bool TryGet(string key, out NbtTag tag) => _map.TryGetValue(key, out tag);

        /// <summary>The tag at <paramref name="key"/>, or null when absent.</summary>
        public NbtTag Get(string key) => _map.TryGetValue(key, out var t) ? t : null;

        public IEnumerator<KeyValuePair<string, NbtTag>> GetEnumerator()
        {
            foreach (var k in _order)
                yield return new KeyValuePair<string, NbtTag>(k, _map[k]);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public override string ToString() => $"Compound[{_order.Count}]";
    }

    /// <summary>How an NBT stream is wrapped.</summary>
    public enum NbtCompression
    {
        None,
        GZip,
        ZLib,
    }

    /// <summary>
    /// Reads and writes NBT. All numbers are big-endian, strings are Java's
    /// modified UTF-8 (minecraft.wiki). <see cref="Read"/> detects gzip, zlib or
    /// an uncompressed stream from its first bytes.
    /// </summary>
    public static class Nbt
    {
        /// <summary>Named root tag: the name NBT stores before the root tag.</summary>
        public readonly struct Root
        {
            public readonly string Name;
            public readonly NbtTag Tag;
            public Root(string name, NbtTag tag) { Name = name; Tag = tag; }
        }

        public static Root Read(byte[] data) => Read(data, out _);

        public static Root Read(byte[] data, out NbtCompression compression)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.Length < 1) throw new NbtFormatException("empty NBT data");

            byte[] plain;
            if (data[0] == 0x1f && data.Length > 1 && data[1] == 0x8b)
            {
                compression = NbtCompression.GZip;
                plain = GZipDecompress(data);
            }
            else if (data[0] == 0x78) // zlib: 0x78 then 0x01/0x5e/0x9c/0xda
            {
                compression = NbtCompression.ZLib;
                plain = ZLib.Decompress(data);
            }
            else
            {
                compression = NbtCompression.None;
                plain = data;
            }
            return ReadUncompressed(plain);
        }

        public static Root ReadUncompressed(byte[] data)
        {
            using var ms = new MemoryStream(data, writable: false);
            var r = new BigEndianReader(ms);
            var type = (NbtTagType)r.ReadByte();
            if (type == NbtTagType.End)
                return new Root(string.Empty, null);
            if (type != NbtTagType.Compound && type != NbtTagType.List)
            {
                // A root can in principle be any tag; most files have a compound.
                string n0 = r.ReadString();
                return new Root(n0, ReadPayload(r, type));
            }
            string name = r.ReadString();
            return new Root(name, ReadPayload(r, type));
        }

        public static byte[] Write(Root root, NbtCompression compression = NbtCompression.None)
        {
            byte[] plain;
            using (var ms = new MemoryStream())
            {
                var w = new BigEndianWriter(ms);
                if (root.Tag == null)
                {
                    w.WriteByte((byte)NbtTagType.End);
                }
                else
                {
                    w.WriteByte((byte)root.Tag.Type);
                    w.WriteString(root.Name ?? string.Empty);
                    WritePayload(w, root.Tag);
                }
                plain = ms.ToArray();
            }
            return compression switch
            {
                NbtCompression.None => plain,
                NbtCompression.GZip => GZipCompress(plain),
                NbtCompression.ZLib => ZLib.Compress(plain),
                _ => throw new ArgumentOutOfRangeException(nameof(compression)),
            };
        }

        // ----------------------------------------------------------- payloads

        private static NbtTag ReadPayload(BigEndianReader r, NbtTagType type)
        {
            switch (type)
            {
                case NbtTagType.Byte: return NbtTag.Byte(unchecked((sbyte)r.ReadByte()));
                case NbtTagType.Short: return NbtTag.Short(r.ReadInt16());
                case NbtTagType.Int: return NbtTag.Int(r.ReadInt32());
                case NbtTagType.Long: return NbtTag.Long(r.ReadInt64());
                case NbtTagType.Float: return NbtTag.Float(r.ReadSingle());
                case NbtTagType.Double: return NbtTag.Double(r.ReadDouble());
                case NbtTagType.String: return NbtTag.String(r.ReadString());
                case NbtTagType.ByteArray:
                {
                    int len = r.ReadInt32();
                    RequireLength(len);
                    return NbtTag.ByteArray(r.ReadBytes(len));
                }
                case NbtTagType.IntArray:
                {
                    int len = r.ReadInt32();
                    RequireLength(len);
                    var a = new int[len];
                    for (int i = 0; i < len; i++) a[i] = r.ReadInt32();
                    return NbtTag.IntArray(a);
                }
                case NbtTagType.LongArray:
                {
                    int len = r.ReadInt32();
                    RequireLength(len);
                    var a = new long[len];
                    for (int i = 0; i < len; i++) a[i] = r.ReadInt64();
                    return NbtTag.LongArray(a);
                }
                case NbtTagType.List:
                {
                    var elem = (NbtTagType)r.ReadByte();
                    int len = r.ReadInt32();
                    RequireLength(len);
                    var list = new NbtList(elem);
                    for (int i = 0; i < len; i++)
                    {
                        if (elem == NbtTagType.End)
                            throw new NbtFormatException("non-empty list of TAG_End");
                        list.Add(ReadPayload(r, elem));
                    }
                    return NbtTag.List(list);
                }
                case NbtTagType.Compound:
                {
                    var c = new NbtCompound();
                    while (true)
                    {
                        var t = (NbtTagType)r.ReadByte();
                        if (t == NbtTagType.End) break;
                        string name = r.ReadString();
                        c.Set(name, ReadPayload(r, t));
                    }
                    return NbtTag.Compound(c);
                }
                default:
                    throw new NbtFormatException($"unknown tag type {(byte)type}");
            }
        }

        private static void WritePayload(BigEndianWriter w, NbtTag tag)
        {
            switch (tag.Type)
            {
                case NbtTagType.Byte: w.WriteByte(unchecked((byte)tag.AsByte)); break;
                case NbtTagType.Short: w.WriteInt16(tag.AsShort); break;
                case NbtTagType.Int: w.WriteInt32(tag.AsInt); break;
                case NbtTagType.Long: w.WriteInt64(tag.AsLong); break;
                case NbtTagType.Float: w.WriteSingle(tag.AsFloat); break;
                case NbtTagType.Double: w.WriteDouble(tag.AsDouble); break;
                case NbtTagType.String: w.WriteString(tag.AsString); break;
                case NbtTagType.ByteArray:
                {
                    var a = tag.AsByteArray;
                    w.WriteInt32(a.Length);
                    w.WriteBytes(a);
                    break;
                }
                case NbtTagType.IntArray:
                {
                    var a = tag.AsIntArray;
                    w.WriteInt32(a.Length);
                    foreach (var v in a) w.WriteInt32(v);
                    break;
                }
                case NbtTagType.LongArray:
                {
                    var a = tag.AsLongArray;
                    w.WriteInt32(a.Length);
                    foreach (var v in a) w.WriteInt64(v);
                    break;
                }
                case NbtTagType.List:
                {
                    var list = tag.AsList;
                    // An empty list writes element type End, matching vanilla.
                    var elem = list.Count == 0 ? NbtTagType.End : list.ElementType;
                    w.WriteByte((byte)elem);
                    w.WriteInt32(list.Count);
                    foreach (var item in list) WritePayload(w, item);
                    break;
                }
                case NbtTagType.Compound:
                {
                    foreach (var kv in tag.AsCompound)
                    {
                        w.WriteByte((byte)kv.Value.Type);
                        w.WriteString(kv.Key);
                        WritePayload(w, kv.Value);
                    }
                    w.WriteByte((byte)NbtTagType.End);
                    break;
                }
                default:
                    throw new NbtFormatException($"cannot write tag type {tag.Type}");
            }
        }

        private static void RequireLength(int len)
        {
            if (len < 0) throw new NbtFormatException($"negative length {len}");
        }

        // --------------------------------------------------------- gzip (std)

        private static byte[] GZipCompress(byte[] plain)
        {
            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                gz.Write(plain, 0, plain.Length);
            return ms.ToArray();
        }

        private static byte[] GZipDecompress(byte[] data)
        {
            using var inMs = new MemoryStream(data, writable: false);
            using var gz = new GZipStream(inMs, CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            gz.CopyTo(outMs);
            return outMs.ToArray();
        }
    }

    /// <summary>Thrown when NBT bytes don't match the format.</summary>
    public sealed class NbtFormatException : Exception
    {
        public NbtFormatException(string message) : base(message) { }
    }
}
