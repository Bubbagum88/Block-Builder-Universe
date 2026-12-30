using System;
using BlockBuilder.World;
using Xunit;

namespace BlockBuilder.World.Tests
{
    public class RegionTests
    {
        private static NbtTag Chunk(int cx, int cz)
        {
            var c = new NbtCompound();
            c.Set("xPos", NbtTag.Int(cx));
            c.Set("zPos", NbtTag.Int(cz));
            c.Set("Status", NbtTag.String("minecraft:full"));
            c.Set("DataVersion", NbtTag.Int(3953));
            return NbtTag.Compound(c);
        }

        [Theory]
        [InlineData(1)] // gzip
        [InlineData(2)] // zlib (vanilla default)
        [InlineData(3)] // uncompressed
        public void Reads_Back_Written_Chunks(int compression)
        {
            var builder = new RegionBuilder();
            builder.SetChunk(0, 0, Chunk(0, 0), timestamp: 1700000000);
            builder.SetChunk(5, 9, Chunk(5, 9));
            builder.SetChunk(31, 31, Chunk(31, 31));

            byte[] bytes = builder.ToBytes(compression);
            var region = RegionFile.Load(bytes);

            Assert.True(region.HasChunk(0, 0));
            Assert.True(region.HasChunk(5, 9));
            Assert.True(region.HasChunk(31, 31));
            Assert.False(region.HasChunk(1, 1));
            Assert.Null(region.ReadChunk(1, 1));

            var back = region.ReadChunk(5, 9).AsCompound;
            Assert.Equal(5, back.Get("xPos").AsInt);
            Assert.Equal(9, back.Get("zPos").AsInt);
            Assert.Equal("minecraft:full", back.Get("Status").AsString);
            Assert.Equal(1700000000, region.Timestamp(0, 0));
        }

        [Fact]
        public void World_Coords_Map_Into_The_Region()
        {
            // Chunk (33, 2) lives in region (1,0) at local (1,2).
            var builder = new RegionBuilder();
            builder.SetChunk(33, 2, Chunk(33, 2));
            var region = RegionFile.Load(builder.ToBytes());

            Assert.True(region.HasChunk(33, 2));
            Assert.True(region.HasChunk(1, 2));   // same local slot
            var back = region.ReadChunk(1, 2).AsCompound;
            Assert.Equal(33, back.Get("xPos").AsInt);
        }

        [Fact]
        public void Negative_Coords_Wrap()
        {
            var builder = new RegionBuilder();
            builder.SetChunk(-1, -1, Chunk(-1, -1)); // local (31,31)
            var region = RegionFile.Load(builder.ToBytes());
            Assert.True(region.HasChunk(-1, -1));
            Assert.True(region.HasChunk(31, 31));
        }

        [Fact]
        public void Short_File_Throws()
        {
            Assert.Throws<RegionFormatException>(() => RegionFile.Load(new byte[100]));
        }

        [Fact]
        public void Empty_Region_Has_No_Chunks()
        {
            var region = RegionFile.Load(new byte[2 * RegionFile.SectorSize]);
            Assert.False(region.HasChunk(0, 0));
            Assert.Null(region.ReadChunk(0, 0));
        }

        [Theory]
        [InlineData("r.0.0.mca", true, 0, 0)]
        [InlineData("r.-1.2.mca", true, -1, 2)]
        [InlineData("r.3.-4.mcr", true, 3, -4)]
        [InlineData("/worlds/region/r.10.-20.mca", true, 10, -20)]
        [InlineData("level.dat", false, 0, 0)]
        [InlineData("r.1.mca", false, 0, 0)]
        public void Parses_Region_File_Names(string name, bool ok, int x, int z)
        {
            bool parsed = RegionFile.TryParseName(name, out int rx, out int rz);
            Assert.Equal(ok, parsed);
            if (ok)
            {
                Assert.Equal(x, rx);
                Assert.Equal(z, rz);
            }
        }
    }
}
