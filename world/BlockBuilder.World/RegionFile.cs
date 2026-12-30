using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace BlockBuilder.World
{
    /// <summary>
    /// Reads a Minecraft Java Edition Anvil region file (<c>r.X.Z.mca</c>).
    ///
    /// Layout (minecraft.wiki, "Region file format"):
    ///  - 4 KiB location table: 1024 entries, one per chunk, each 4 bytes big-
    ///    endian = 3-byte sector offset + 1-byte sector count (0 = absent).
    ///  - 4 KiB timestamp table: 1024 big-endian ints.
    ///  - chunk data at offset*4096: a 4-byte big-endian length, a 1-byte
    ///    compression type (1=gzip, 2=zlib, 3=uncompressed), then length-1 bytes
    ///    of the chunk's NBT.
    ///
    /// Chunk coordinates are world coordinates; within a region, the entry index
    /// is (x &amp; 31) + (z &amp; 31) * 32. Clean-room: the public format only.
    /// </summary>
    public sealed class RegionFile
    {
        public const int SectorSize = 4096;
        public const int ChunksPerAxis = 32;
        public const int ChunkCount = ChunksPerAxis * ChunksPerAxis;

        private readonly byte[] _data;
        private readonly int[] _offset = new int[ChunkCount]; // in sectors
        private readonly int[] _sectors = new int[ChunkCount];
        private readonly int[] _timestamp = new int[ChunkCount];

        private RegionFile(byte[] data)
        {
            _data = data;
            if (data.Length < 2 * SectorSize)
                throw new RegionFormatException(
                    $"region file is {data.Length} bytes, shorter than the 8 KiB header");

            for (int i = 0; i < ChunkCount; i++)
            {
                int p = i * 4;
                _offset[i] = (data[p] << 16) | (data[p + 1] << 8) | data[p + 2];
                _sectors[i] = data[p + 3];
                int t = SectorSize + i * 4;
                _timestamp[i] = (data[t] << 24) | (data[t + 1] << 16) | (data[t + 2] << 8) | data[t + 3];
            }
        }

        public static RegionFile Load(byte[] data) =>
            new RegionFile(data ?? throw new ArgumentNullException(nameof(data)));

        public static RegionFile Load(string path) => new RegionFile(File.ReadAllBytes(path));

        private static int Index(int chunkX, int chunkZ)
        {
            int lx = ((chunkX % ChunksPerAxis) + ChunksPerAxis) % ChunksPerAxis;
            int lz = ((chunkZ % ChunksPerAxis) + ChunksPerAxis) % ChunksPerAxis;
            return lx + lz * ChunksPerAxis;
        }

        /// <summary>True when this region holds the chunk at those coordinates.</summary>
        public bool HasChunk(int chunkX, int chunkZ)
        {
            int i = Index(chunkX, chunkZ);
            return _offset[i] != 0 && _sectors[i] != 0;
        }

        /// <summary>
        /// The UNIX time the chunk was last written, or 0 when absent. (Not a
        /// guarantee the chunk exists — check <see cref="HasChunk"/>.)
        /// </summary>
        public int Timestamp(int chunkX, int chunkZ) => _timestamp[Index(chunkX, chunkZ)];

        /// <summary>
        /// The chunk's root NBT, or null when the region has no such chunk.
        /// </summary>
        public NbtTag ReadChunk(int chunkX, int chunkZ)
        {
            int i = Index(chunkX, chunkZ);
            if (_offset[i] == 0 || _sectors[i] == 0) return null;

            long start = (long)_offset[i] * SectorSize;
            if (start + 5 > _data.Length)
                throw new RegionFormatException(
                    $"chunk ({chunkX},{chunkZ}) points past the file");

            int length = (_data[start] << 24) | (_data[start + 1] << 16) |
                         (_data[start + 2] << 8) | _data[start + 3];
            if (length <= 0)
                throw new RegionFormatException(
                    $"chunk ({chunkX},{chunkZ}) has length {length}");

            byte compression = _data[start + 5 - 1];
            long dataStart = start + 5;
            int payloadLen = length - 1;
            if (dataStart + payloadLen > _data.Length)
                throw new RegionFormatException(
                    $"chunk ({chunkX},{chunkZ}) runs past the file ({payloadLen} bytes)");

            var payload = new byte[payloadLen];
            Array.Copy(_data, dataStart, payload, 0, payloadLen);

            byte[] plain = compression switch
            {
                1 => GZip(payload),
                2 => ZLib.Decompress(payload),
                3 => payload,
                _ => throw new RegionFormatException(
                    $"chunk ({chunkX},{chunkZ}) has unknown compression {compression}"),
            };
            return Nbt.ReadUncompressed(plain).Tag;
        }

        private static byte[] GZip(byte[] data)
        {
            using var inMs = new MemoryStream(data, writable: false);
            using var gz = new System.IO.Compression.GZipStream(
                inMs, System.IO.Compression.CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            gz.CopyTo(outMs);
            return outMs.ToArray();
        }

        private static readonly Regex NameRe =
            new Regex(@"^r\.(-?\d+)\.(-?\d+)\.mc[ar]$", RegexOptions.Compiled);

        /// <summary>
        /// Parses <c>r.X.Z.mca</c> (or <c>.mcr</c>) into the region's X,Z. The
        /// chunks it holds run from (X*32, Z*32) to (X*32+31, Z*32+31).
        /// </summary>
        public static bool TryParseName(string fileName, out int regionX, out int regionZ)
        {
            regionX = regionZ = 0;
            if (fileName == null) return false;
            var m = NameRe.Match(Path.GetFileName(fileName));
            if (!m.Success) return false;
            regionX = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            regionZ = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            return true;
        }
    }

    /// <summary>Thrown when a region file doesn't match the Anvil format.</summary>
    public sealed class RegionFormatException : Exception
    {
        public RegionFormatException(string message) : base(message) { }
    }
}
