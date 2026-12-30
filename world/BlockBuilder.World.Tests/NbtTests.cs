using System;
using System.Linq;
using BlockBuilder.World;
using Xunit;

namespace BlockBuilder.World.Tests
{
    public class NbtTests
    {
        // A compound touching every tag type, so a round-trip exercises them all.
        private static Nbt.Root MakeSample()
        {
            var inner = new NbtCompound();
            inner.Set("byte", NbtTag.Byte(-7));
            inner.Set("short", NbtTag.Short(-12345));
            inner.Set("int", NbtTag.Int(-2_000_111_222));
            inner.Set("long", NbtTag.Long(9_223_000_000_000_000_001L));
            inner.Set("float", NbtTag.Float(3.1415927f));
            inner.Set("double", NbtTag.Double(2.718281828459045));
            inner.Set("string", NbtTag.String("hello Ω 𝄞 world")); // ASCII, BMP, supplementary
            inner.Set("empty", NbtTag.String(""));
            inner.Set("bytes", NbtTag.ByteArray(new byte[] { 0, 1, 2, 254, 255 }));
            inner.Set("ints", NbtTag.IntArray(new[] { int.MinValue, -1, 0, 1, int.MaxValue }));
            inner.Set("longs", NbtTag.LongArray(new[] { long.MinValue, 0L, long.MaxValue }));

            var list = new NbtList(NbtTagType.Int);
            for (int i = 0; i < 5; i++) list.Add(NbtTag.Int(i * 1000));
            inner.Set("list", NbtTag.List(list));

            var listOfCompounds = new NbtList(NbtTagType.Compound);
            var c1 = new NbtCompound();
            c1.Set("x", NbtTag.Int(1));
            listOfCompounds.Add(NbtTag.Compound(c1));
            inner.Set("sections", NbtTag.List(listOfCompounds));

            inner.Set("emptyList", NbtTag.List(new NbtList(NbtTagType.End)));

            var root = new NbtCompound();
            root.Set("Level", NbtTag.Compound(inner));
            return new Nbt.Root("", NbtTag.Compound(root));
        }

        private static void AssertSameSample(NbtTag rootTag)
        {
            var level = rootTag.AsCompound.Get("Level").AsCompound;
            Assert.Equal((sbyte)-7, level.Get("byte").AsByte);
            Assert.Equal((short)-12345, level.Get("short").AsShort);
            Assert.Equal(-2_000_111_222, level.Get("int").AsInt);
            Assert.Equal(9_223_000_000_000_000_001L, level.Get("long").AsLong);
            Assert.Equal(3.1415927f, level.Get("float").AsFloat);
            Assert.Equal(2.718281828459045, level.Get("double").AsDouble);
            Assert.Equal("hello Ω 𝄞 world", level.Get("string").AsString);
            Assert.Equal("", level.Get("empty").AsString);
            Assert.Equal(new byte[] { 0, 1, 2, 254, 255 }, level.Get("bytes").AsByteArray);
            Assert.Equal(new[] { int.MinValue, -1, 0, 1, int.MaxValue }, level.Get("ints").AsIntArray);
            Assert.Equal(new[] { long.MinValue, 0L, long.MaxValue }, level.Get("longs").AsLongArray);
            Assert.Equal(5, level.Get("list").AsList.Count);
            Assert.Equal(4000, level.Get("list").AsList[4].AsInt);
            Assert.Equal(1, level.Get("sections").AsList[0].AsCompound.Get("x").AsInt);
            Assert.Equal(0, level.Get("emptyList").AsList.Count);
        }

        [Fact]
        public void RoundTrips_Uncompressed()
        {
            var root = MakeSample();
            byte[] bytes = Nbt.Write(root);
            var back = Nbt.Read(bytes, out var comp);
            Assert.Equal(NbtCompression.None, comp);
            AssertSameSample(back.Tag);
        }

        [Fact]
        public void RoundTrips_ByteIdentical()
        {
            // Read-then-write reproduces the exact bytes (key order preserved).
            var first = Nbt.Write(MakeSample());
            var parsed = Nbt.ReadUncompressed(first);
            var second = Nbt.Write(parsed);
            Assert.Equal(first, second);
        }

        [Theory]
        [InlineData(NbtCompression.GZip)]
        [InlineData(NbtCompression.ZLib)]
        public void RoundTrips_Compressed(NbtCompression compression)
        {
            byte[] bytes = Nbt.Write(MakeSample(), compression);
            var back = Nbt.Read(bytes, out var detected);
            Assert.Equal(compression, detected);
            AssertSameSample(back.Tag);
        }

        [Fact]
        public void BigEndian_IntLayout()
        {
            // 0x01020304 must serialize most-significant byte first.
            var c = new NbtCompound();
            c.Set("v", NbtTag.Int(0x01020304));
            byte[] bytes = Nbt.Write(new Nbt.Root("", NbtTag.Compound(c)));
            int i = IndexOf(bytes, new byte[] { 0x01, 0x02, 0x03, 0x04 });
            Assert.True(i >= 0, "int was not stored big-endian");
        }

        [Fact]
        public void Modified_Utf8_NullIsTwoBytes()
        {
            var c = new NbtCompound();
            c.Set("v", NbtTag.String("\0")); // U+0000 -> 0xC0 0x80
            byte[] bytes = Nbt.Write(new Nbt.Root("", NbtTag.Compound(c)));
            Assert.True(IndexOf(bytes, new byte[] { 0xC0, 0x80 }) >= 0);
            var back = Nbt.ReadUncompressed(bytes);
            Assert.Equal("\0", back.Tag.AsCompound.Get("v").AsString);
        }

        [Fact]
        public void WrongType_Throws()
        {
            var t = NbtTag.Int(5);
            Assert.Throws<InvalidOperationException>(() => t.AsString);
        }

        [Fact]
        public void Truncated_Throws()
        {
            byte[] bytes = Nbt.Write(MakeSample());
            var cut = bytes.Take(bytes.Length / 2).ToArray();
            Assert.ThrowsAny<Exception>(() => Nbt.ReadUncompressed(cut));
        }

        private static int IndexOf(byte[] hay, byte[] needle)
        {
            for (int i = 0; i + needle.Length <= hay.Length; i++)
            {
                bool ok = true;
                for (int j = 0; j < needle.Length; j++)
                    if (hay[i + j] != needle[j]) { ok = false; break; }
                if (ok) return i;
            }
            return -1;
        }
    }
}
