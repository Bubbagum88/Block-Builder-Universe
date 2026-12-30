using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace BlockBuilder.World
{
    /// <summary>A region's (X,Z) and the file it lives in.</summary>
    public readonly struct RegionCoord
    {
        public readonly int X;
        public readonly int Z;
        public readonly string Path;
        public RegionCoord(int x, int z, string path) { X = x; Z = z; Path = path; }
        public override string ToString() => $"r.{X}.{Z} ({Path})";
    }

    /// <summary>
    /// A Minecraft Java Edition world on disk: its <c>level.dat</c>, the region
    /// files under <c>region/</c>, and the chunks in them. Read-only; the save
    /// path is milestone M3.
    ///
    /// Opening a world a server has open is unsafe (design rule), so
    /// <see cref="IsOpenElsewhere"/> checks <c>session.lock</c> before any write
    /// would be attempted. Clean-room: the public world layout only.
    /// </summary>
    public sealed class WorldFolder
    {
        public const int RegionSpan = 32; // chunks per region axis

        public string Path { get; }

        private NbtCompound _levelDataCached;
        private bool _levelDataLoaded;

        public WorldFolder(string path)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            if (!Directory.Exists(path))
                throw new DirectoryNotFoundException($"no world folder at {path}");
        }

        public string RegionDir => System.IO.Path.Combine(Path, "region");

        /// <summary>
        /// The <c>Data</c> compound from <c>level.dat</c> (level name, version,
        /// spawn, game rules…). Loaded and cached on first use. Null when the
        /// file is absent or has no <c>Data</c>.
        /// </summary>
        public NbtCompound LevelData
        {
            get
            {
                if (!_levelDataLoaded)
                {
                    _levelDataCached = LoadLevelData();
                    _levelDataLoaded = true;
                }
                return _levelDataCached;
            }
        }

        private NbtCompound LoadLevelData()
        {
            var file = System.IO.Path.Combine(Path, "level.dat");
            if (!File.Exists(file)) return null;
            var root = Nbt.Read(File.ReadAllBytes(file)).Tag; // level.dat is gzip NBT
            if (root == null || root.Type != NbtTagType.Compound) return null;
            var data = root.AsCompound.Get("Data");
            return data != null && data.Type == NbtTagType.Compound ? data.AsCompound : root.AsCompound;
        }

        /// <summary>The world's name from level.dat, or null.</summary>
        public string LevelName => LevelData?.Get("LevelName")?.AsString;

        /// <summary>The world's DataVersion from level.dat, or 0 when unknown.</summary>
        public int DataVersion
        {
            get
            {
                var tag = LevelData?.Get("DataVersion");
                return tag == null ? 0 : (int)tag.AsIntegral;
            }
        }

        /// <summary>Every region file under <c>region/</c>, parsed from its name.</summary>
        public IEnumerable<RegionCoord> Regions()
        {
            if (!Directory.Exists(RegionDir)) yield break;
            foreach (var file in Directory.EnumerateFiles(RegionDir, "*.mca"))
                if (RegionFile.TryParseName(file, out int rx, out int rz))
                    yield return new RegionCoord(rx, rz, file);
        }

        private string RegionPath(int chunkX, int chunkZ)
        {
            int rx = chunkX >> 5; // arithmetic shift = floor-divide by 32
            int rz = chunkZ >> 5;
            return System.IO.Path.Combine(RegionDir,
                $"r.{rx.ToString(CultureInfo.InvariantCulture)}.{rz.ToString(CultureInfo.InvariantCulture)}.mca");
        }

        /// <summary>True when the world holds the chunk at those world coordinates.</summary>
        public bool HasChunk(int chunkX, int chunkZ)
        {
            var path = RegionPath(chunkX, chunkZ);
            if (!File.Exists(path)) return false;
            return RegionFile.Load(path).HasChunk(chunkX, chunkZ);
        }

        /// <summary>The chunk's root NBT, or null when absent.</summary>
        public NbtTag ReadChunkNbt(int chunkX, int chunkZ)
        {
            var path = RegionPath(chunkX, chunkZ);
            if (!File.Exists(path)) return null;
            return RegionFile.Load(path).ReadChunk(chunkX, chunkZ);
        }

        /// <summary>The decoded chunk, or null when absent.</summary>
        public Chunk ReadChunk(int chunkX, int chunkZ)
        {
            var nbt = ReadChunkNbt(chunkX, chunkZ);
            return nbt == null ? null : Chunk.Parse(nbt);
        }

        /// <summary>
        /// Whether something else (a running server) holds <c>session.lock</c>.
        /// Checked by trying to open it exclusively: if that is refused, it is
        /// held. Writing a locked world would corrupt it, so the M3 save path
        /// must refuse when this is true.
        /// </summary>
        public bool IsOpenElsewhere()
        {
            var lockPath = System.IO.Path.Combine(Path, "session.lock");
            if (!File.Exists(lockPath)) return false;
            try
            {
                using var fs = new FileStream(
                    lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return false; // we took it exclusively, so nobody else holds it
            }
            catch (IOException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }
    }
}
