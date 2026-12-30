using System;
using System.Collections.Generic;
using BlockBuilder.World;
using Xunit;

namespace BlockBuilder.World.Tests
{
    public class ChunkTests
    {
        private static NbtTag PaletteEntry(string name, params (string, string)[] props)
        {
            var c = new NbtCompound();
            c.Set("Name", NbtTag.String(name));
            if (props.Length > 0)
            {
                var p = new NbtCompound();
                foreach (var (k, v) in props) p.Set(k, NbtTag.String(v));
                c.Set("Properties", NbtTag.Compound(p));
            }
            return NbtTag.Compound(c);
        }

        // Build a section whose block (x,y,z) -> palette index via `indexOf`.
        private static NbtTag Section(int y, NbtTag[] palette, Func<int, int, int, int> indexOf)
        {
            var paletteList = new NbtList(NbtTagType.Compound);
            foreach (var e in palette) paletteList.Add(e);

            var bs = new NbtCompound();
            bs.Set("palette", NbtTag.List(paletteList));

            if (palette.Length > 1)
            {
                var indices = new int[ChunkSection.BlockCount];
                for (int by = 0; by < 16; by++)
                for (int bz = 0; bz < 16; bz++)
                for (int bx = 0; bx < 16; bx++)
                    indices[(by * 16 + bz) * 16 + bx] = indexOf(bx, by, bz);
                int bits = ChunkSection.BitsPerIndex(palette.Length);
                bs.Set("data", NbtTag.LongArray(BitPacking.Pack(indices, bits)));
            }

            var sec = new NbtCompound();
            sec.Set("Y", NbtTag.Byte((sbyte)y));
            sec.Set("block_states", NbtTag.Compound(bs));
            return NbtTag.Compound(sec);
        }

        private static NbtTag ChunkRoot(int x, int z, int dataVersion, params NbtTag[] sections)
        {
            var list = new NbtList(NbtTagType.Compound);
            foreach (var s in sections) list.Add(s);
            var c = new NbtCompound();
            c.Set("DataVersion", NbtTag.Int(dataVersion));
            c.Set("xPos", NbtTag.Int(x));
            c.Set("zPos", NbtTag.Int(z));
            c.Set("sections", NbtTag.List(list));
            return NbtTag.Compound(c);
        }

        [Theory]
        [InlineData(2)]   // bits=4 (floor)
        [InlineData(16)]  // bits=4
        [InlineData(17)]  // bits=5
        [InlineData(100)] // bits=7
        public void Decodes_Packed_Section(int paletteSize)
        {
            var palette = new NbtTag[paletteSize];
            for (int i = 0; i < paletteSize; i++) palette[i] = PaletteEntry($"minecraft:block_{i}");

            // Deterministic pattern using every palette entry.
            int Pattern(int x, int y, int z) => ((x * 31 + y * 7 + z) & 0x7fffffff) % paletteSize;

            var root = ChunkRoot(0, 0, 3953, Section(0, palette, Pattern));
            var chunk = Chunk.Parse(root);

            for (int y = 0; y < 16; y++)
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
                Assert.Equal($"minecraft:block_{Pattern(x, y, z)}",
                    chunk.GetBlock(x, y, z).Name);
        }

        [Fact]
        public void Single_Palette_No_Data_Is_All_That_Block()
        {
            var root = ChunkRoot(0, 0, 3953,
                Section(5, new[] { PaletteEntry("minecraft:stone") }, (x, y, z) => 0));
            var chunk = Chunk.Parse(root);
            // worldY 5*16 + 3 lands in section 5.
            Assert.Equal("minecraft:stone", chunk.GetBlock(0, 83, 0).Name);
            Assert.Equal("minecraft:stone", chunk.GetBlock(15, 80, 15).Name);
        }

        [Fact]
        public void Properties_Are_Parsed()
        {
            var palette = new[]
            {
                PaletteEntry("minecraft:air"),
                PaletteEntry("minecraft:oak_log", ("axis", "z")),
            };
            var root = ChunkRoot(0, 0, 3953,
                Section(0, palette, (x, y, z) => (x == 1 && y == 2 && z == 3) ? 1 : 0));
            var chunk = Chunk.Parse(root);

            var log = chunk.GetBlock(1, 2, 3);
            Assert.Equal("minecraft:oak_log", log.Name);
            Assert.Equal("z", log.Properties["axis"]);
            Assert.False(log.IsAir);
            Assert.True(chunk.GetBlock(0, 0, 0).IsAir);
            Assert.Equal("minecraft:oak_log[axis=z]", log.ToString());
        }

        [Fact]
        public void Missing_Section_Reads_As_Air()
        {
            var root = ChunkRoot(2, -3, 3953,
                Section(0, new[] { PaletteEntry("minecraft:stone") }, (x, y, z) => 0));
            var chunk = Chunk.Parse(root);
            Assert.Equal(2, chunk.X);
            Assert.Equal(-3, chunk.Z);
            Assert.True(chunk.GetBlock(0, 200, 0).IsAir); // no section there
            Assert.Null(chunk.Section(7));
        }

        [Fact]
        public void Reads_Chunk_Through_A_Region()
        {
            var root = ChunkRoot(5, 9, 3953,
                Section(0, new[] { PaletteEntry("minecraft:air"), PaletteEntry("minecraft:dirt") },
                    (x, y, z) => (y == 0) ? 1 : 0));
            byte[] bytes = new RegionBuilder().SetChunk(5, 9, root).ToBytes(2);
            var region = RegionFile.Load(bytes);

            var chunk = Chunk.Parse(region.ReadChunk(5, 9));
            Assert.Equal("minecraft:dirt", chunk.GetBlock(3, 0, 4).Name); // y=0 layer
            Assert.True(chunk.GetBlock(3, 1, 4).IsAir);
        }

        [Fact]
        public void Pre_1_18_Chunk_Throws_Clearly()
        {
            var level = new NbtCompound();
            level.Set("xPos", NbtTag.Int(0));
            var c = new NbtCompound();
            c.Set("DataVersion", NbtTag.Int(2730)); // 1.17
            c.Set("Level", NbtTag.Compound(level));
            var ex = Assert.Throws<ChunkFormatException>(() => Chunk.Parse(NbtTag.Compound(c)));
            Assert.Contains("pre-1.18", ex.Message);
        }

        [Theory]
        [InlineData(1, 0)]
        [InlineData(2, 4)]
        [InlineData(16, 4)]
        [InlineData(17, 5)]
        [InlineData(4096, 12)]
        public void BitsPerIndex_Matches_Vanilla(int paletteSize, int expectedBits)
        {
            Assert.Equal(expectedBits, ChunkSection.BitsPerIndex(paletteSize));
        }

        [Fact]
        public void BitPacking_RoundTrips()
        {
            var rng = new Random(12345);
            foreach (int bits in new[] { 4, 5, 7, 12 })
            {
                int max = 1 << bits;
                var indices = new int[ChunkSection.BlockCount];
                for (int i = 0; i < indices.Length; i++) indices[i] = rng.Next(max);
                var packed = BitPacking.Pack(indices, bits);
                var back = BitPacking.Unpack(packed, bits, indices.Length);
                Assert.Equal(indices, back);
            }
        }

        [Fact]
        public void Unpack_Rejects_Wrong_Length()
        {
            Assert.Throws<ChunkFormatException>(
                () => BitPacking.Unpack(new long[1], 4, ChunkSection.BlockCount));
        }
    }
}
