using System;
using System.IO;
using System.Linq;
using BlockBuilder.World;
using Xunit;

namespace BlockBuilder.World.Tests
{
    public class WorldFolderTests : IDisposable
    {
        private readonly string _dir;

        public WorldFolderTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "bbu-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
        }

        private void WriteLevelDat(string name, int dataVersion)
        {
            var data = new NbtCompound();
            data.Set("LevelName", NbtTag.String(name));
            data.Set("DataVersion", NbtTag.Int(dataVersion));
            var root = new NbtCompound();
            root.Set("Data", NbtTag.Compound(data));
            // level.dat is gzip-compressed NBT with a root compound named "".
            File.WriteAllBytes(Path.Combine(_dir, "level.dat"),
                Nbt.Write(new Nbt.Root("", NbtTag.Compound(root)), NbtCompression.GZip));
        }

        private void WriteRegion(int rx, int rz, Action<RegionBuilder> fill)
        {
            Directory.CreateDirectory(Path.Combine(_dir, "region"));
            var b = new RegionBuilder();
            fill(b);
            File.WriteAllBytes(Path.Combine(_dir, "region", $"r.{rx}.{rz}.mca"), b.ToBytes(2));
        }

        private static NbtTag SimpleChunk(int cx, int cz)
        {
            // A minimal 1.18+ chunk: DataVersion + one all-stone section.
            var palette = new NbtList(NbtTagType.Compound);
            var stone = new NbtCompound();
            stone.Set("Name", NbtTag.String("minecraft:stone"));
            palette.Add(NbtTag.Compound(stone));
            var blockStates = new NbtCompound();
            blockStates.Set("palette", NbtTag.List(palette));
            var section = new NbtCompound();
            section.Set("Y", NbtTag.Byte(0));
            section.Set("block_states", NbtTag.Compound(blockStates));
            var sections = new NbtList(NbtTagType.Compound);
            sections.Add(NbtTag.Compound(section));

            var c = new NbtCompound();
            c.Set("DataVersion", NbtTag.Int(3953));
            c.Set("xPos", NbtTag.Int(cx));
            c.Set("zPos", NbtTag.Int(cz));
            c.Set("sections", NbtTag.List(sections));
            return NbtTag.Compound(c);
        }

        [Fact]
        public void Reads_LevelDat()
        {
            WriteLevelDat("My Home Server", 3953);
            var world = new WorldFolder(_dir);
            Assert.Equal("My Home Server", world.LevelName);
            Assert.Equal(3953, world.DataVersion);
        }

        [Fact]
        public void Missing_LevelDat_Is_Null()
        {
            var world = new WorldFolder(_dir);
            Assert.Null(world.LevelName);
            Assert.Equal(0, world.DataVersion);
        }

        [Fact]
        public void Lists_Regions()
        {
            WriteRegion(0, 0, b => b.SetChunk(0, 0, SimpleChunk(0, 0)));
            WriteRegion(-1, 2, b => b.SetChunk(-32, 64, SimpleChunk(-32, 64)));
            var world = new WorldFolder(_dir);
            var regions = world.Regions().OrderBy(r => r.X).ToList();
            Assert.Equal(2, regions.Count);
            Assert.Equal((-1, 2), (regions[0].X, regions[0].Z));
            Assert.Equal((0, 0), (regions[1].X, regions[1].Z));
        }

        [Fact]
        public void Reads_A_Chunk_By_World_Coords()
        {
            // Chunk (40, 3) is in region (1, 0): 40>>5 = 1, 3>>5 = 0.
            WriteRegion(1, 0, b => b.SetChunk(40, 3, SimpleChunk(40, 3)));
            var world = new WorldFolder(_dir);

            Assert.True(world.HasChunk(40, 3));
            Assert.False(world.HasChunk(0, 0)); // region r.0.0 doesn't exist

            var chunk = world.ReadChunk(40, 3);
            Assert.NotNull(chunk);
            Assert.Equal(40, chunk.X);
            Assert.Equal("minecraft:stone", chunk.GetBlock(0, 0, 0).Name);
        }

        [Fact]
        public void Negative_Chunk_Maps_To_Negative_Region()
        {
            // Chunk (-1, -1) -> region (-1, -1), local (31, 31).
            WriteRegion(-1, -1, b => b.SetChunk(-1, -1, SimpleChunk(-1, -1)));
            var world = new WorldFolder(_dir);
            Assert.True(world.HasChunk(-1, -1));
            Assert.Equal(-1, world.ReadChunk(-1, -1).X);
        }

        [Fact]
        public void SessionLock_Reports_Held()
        {
            var world = new WorldFolder(_dir);
            var lockPath = Path.Combine(_dir, "session.lock");

            Assert.False(world.IsOpenElsewhere()); // no file yet

            File.WriteAllBytes(lockPath, new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 });
            Assert.False(world.IsOpenElsewhere()); // file exists but nobody holds it

            using (var held = new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.True(world.IsOpenElsewhere()); // we hold it exclusively
            }
            Assert.False(world.IsOpenElsewhere()); // released
        }

        [Fact]
        public void Missing_Folder_Throws()
        {
            Assert.Throws<DirectoryNotFoundException>(
                () => new WorldFolder(Path.Combine(_dir, "nope")));
        }
    }
}
