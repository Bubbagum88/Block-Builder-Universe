using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BlockBuilder.World
{
    /// <summary>
    /// Reads big-endian primitives and Java modified UTF-8 strings from a
    /// stream. NBT and the Anvil region header are both big-endian.
    /// </summary>
    internal sealed class BigEndianReader
    {
        private readonly Stream _s;
        public BigEndianReader(Stream s) => _s = s;

        public byte ReadByte()
        {
            int b = _s.ReadByte();
            if (b < 0) throw new EndOfStreamException("NBT ended early");
            return (byte)b;
        }

        public byte[] ReadBytes(int count)
        {
            var buf = new byte[count];
            int off = 0;
            while (off < count)
            {
                int n = _s.Read(buf, off, count - off);
                if (n <= 0) throw new EndOfStreamException("NBT ended early");
                off += n;
            }
            return buf;
        }

        public short ReadInt16()
        {
            var b = ReadBytes(2);
            return (short)((b[0] << 8) | b[1]);
        }

        public ushort ReadUInt16()
        {
            var b = ReadBytes(2);
            return (ushort)((b[0] << 8) | b[1]);
        }

        public int ReadInt32()
        {
            var b = ReadBytes(4);
            return (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
        }

        public long ReadInt64()
        {
            var b = ReadBytes(8);
            long v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | b[i];
            return v;
        }

        public float ReadSingle()
        {
            int bits = ReadInt32();
            return BitConverter.Int32BitsToSingle(bits);
        }

        public double ReadDouble()
        {
            long bits = ReadInt64();
            return BitConverter.Int64BitsToDouble(bits);
        }

        public string ReadString()
        {
            int len = ReadUInt16();
            var bytes = ReadBytes(len);
            return ModifiedUtf8.Decode(bytes);
        }
    }

    /// <summary>Writes big-endian primitives and modified UTF-8 strings.</summary>
    internal sealed class BigEndianWriter
    {
        private readonly Stream _s;
        public BigEndianWriter(Stream s) => _s = s;

        public void WriteByte(byte b) => _s.WriteByte(b);
        public void WriteBytes(byte[] b) => _s.Write(b, 0, b.Length);

        public void WriteInt16(short v)
        {
            _s.WriteByte((byte)(v >> 8));
            _s.WriteByte((byte)v);
        }

        public void WriteUInt16(ushort v)
        {
            _s.WriteByte((byte)(v >> 8));
            _s.WriteByte((byte)v);
        }

        public void WriteInt32(int v)
        {
            _s.WriteByte((byte)(v >> 24));
            _s.WriteByte((byte)(v >> 16));
            _s.WriteByte((byte)(v >> 8));
            _s.WriteByte((byte)v);
        }

        public void WriteInt64(long v)
        {
            for (int i = 7; i >= 0; i--) _s.WriteByte((byte)(v >> (i * 8)));
        }

        public void WriteSingle(float v) => WriteInt32(BitConverter.SingleToInt32Bits(v));
        public void WriteDouble(double v) => WriteInt64(BitConverter.DoubleToInt64Bits(v));

        public void WriteString(string s)
        {
            var bytes = ModifiedUtf8.Encode(s ?? string.Empty);
            if (bytes.Length > ushort.MaxValue)
                throw new NbtFormatException($"string too long ({bytes.Length} bytes)");
            WriteUInt16((ushort)bytes.Length);
            WriteBytes(bytes);
        }
    }

    /// <summary>
    /// Java's "modified UTF-8" as used by NBT: U+0000 is two bytes (0xC0 0x80),
    /// the BMP is 1-3 bytes like standard UTF-8, and characters above the BMP
    /// are written as their UTF-16 surrogate pair, each surrogate encoded in its
    /// own three bytes. (minecraft.wiki / java.io.DataInput spec.)
    /// </summary>
    internal static class ModifiedUtf8
    {
        public static byte[] Encode(string s)
        {
            using var ms = new MemoryStream();
            foreach (char c in s)
            {
                if (c >= '\u0001' && c <= '\u007f')
                {
                    ms.WriteByte((byte)c);
                }
                else if (c == '\u0000' || (c >= '\u0080' && c <= '\u07ff'))
                {
                    ms.WriteByte((byte)(0xC0 | ((c >> 6) & 0x1f)));
                    ms.WriteByte((byte)(0x80 | (c & 0x3f)));
                }
                else
                {
                    ms.WriteByte((byte)(0xE0 | ((c >> 12) & 0x0f)));
                    ms.WriteByte((byte)(0x80 | ((c >> 6) & 0x3f)));
                    ms.WriteByte((byte)(0x80 | (c & 0x3f)));
                }
            }
            return ms.ToArray();
        }

        public static string Decode(byte[] b)
        {
            var sb = new StringBuilder(b.Length);
            int i = 0;
            while (i < b.Length)
            {
                int a = b[i] & 0xff;
                if (a < 0x80)
                {
                    sb.Append((char)a);
                    i += 1;
                }
                else if ((a & 0xE0) == 0xC0)
                {
                    if (i + 1 >= b.Length) throw new NbtFormatException("bad modified UTF-8");
                    int y = b[i + 1] & 0xff;
                    if ((y & 0xC0) != 0x80) throw new NbtFormatException("bad modified UTF-8");
                    sb.Append((char)(((a & 0x1f) << 6) | (y & 0x3f)));
                    i += 2;
                }
                else if ((a & 0xF0) == 0xE0)
                {
                    if (i + 2 >= b.Length) throw new NbtFormatException("bad modified UTF-8");
                    int y = b[i + 1] & 0xff;
                    int z = b[i + 2] & 0xff;
                    if ((y & 0xC0) != 0x80 || (z & 0xC0) != 0x80)
                        throw new NbtFormatException("bad modified UTF-8");
                    sb.Append((char)(((a & 0x0f) << 12) | ((y & 0x3f) << 6) | (z & 0x3f)));
                    i += 3;
                }
                else
                {
                    throw new NbtFormatException($"bad modified UTF-8 lead byte 0x{a:x2}");
                }
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// zlib (RFC 1950) wrap/unwrap around raw DEFLATE. netstandard2.1 has
    /// <see cref="DeflateStream"/> (raw DEFLATE) but no ZLibStream, so we add
    /// the 2-byte header and the Adler-32 trailer ourselves. Anvil chunks use
    /// zlib (compression type 2).
    /// </summary>
    internal static class ZLib
    {
        public static byte[] Compress(byte[] plain)
        {
            using var ms = new MemoryStream();
            ms.WriteByte(0x78); // CMF: 32K window, deflate
            ms.WriteByte(0x9c); // FLG: default level, check bits valid
            using (var def = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                def.Write(plain, 0, plain.Length);
            uint adler = Adler32(plain);
            ms.WriteByte((byte)(adler >> 24));
            ms.WriteByte((byte)(adler >> 16));
            ms.WriteByte((byte)(adler >> 8));
            ms.WriteByte((byte)adler);
            return ms.ToArray();
        }

        public static byte[] Decompress(byte[] data)
        {
            if (data.Length < 2) throw new NbtFormatException("zlib data too short");
            // Skip the 2-byte zlib header; ignore the 4-byte Adler-32 trailer.
            using var inMs = new MemoryStream(data, 2, data.Length - 2, writable: false);
            using var def = new DeflateStream(inMs, CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            def.CopyTo(outMs);
            return outMs.ToArray();
        }

        private static uint Adler32(byte[] data)
        {
            const uint mod = 65521;
            uint a = 1, b = 0;
            foreach (byte x in data)
            {
                a = (a + x) % mod;
                b = (b + a) % mod;
            }
            return (b << 16) | a;
        }
    }
}
