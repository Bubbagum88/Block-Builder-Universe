using System;
using System.Collections.Generic;
using System.IO;

namespace BlockBuilder.World
{
    /// <summary>
    /// Assembles an in-memory Anvil region file from chunks. It exists so tests
    /// can make a real <c>r.X.Z.mca</c> byte stream without shipping any
    /// Mojang data, and it is the start of the save path (milestone M3). It
    /// writes the same header layout <see cref="RegionFile"/> reads.
    /// </summary>
    public sealed class RegionBuilder
    {
        private readonly NbtTag[] _chunks = new NbtTag[RegionFile.ChunkCount];
        private readonly int[] _timestamps = new int[RegionFile.ChunkCount];

        private static int Index(int chunkX, int chunkZ)
        {
            int lx = ((chunkX % RegionFile.ChunksPerAxis) + RegionFile.ChunksPerAxis) % RegionFile.ChunksPerAxis;
            int lz = ((chunkZ % RegionFile.ChunksPerAxis) + RegionFile.ChunksPerAxis) % RegionFile.ChunksPerAxis;
            return lx + lz * RegionFile.ChunksPerAxis;
        }

        /// <summary>Place a chunk's root NBT at those chunk coordinates.</summary>
        public RegionBuilder SetChunk(int chunkX, int chunkZ, NbtTag root, int timestamp = 0)
        {
            int i = Index(chunkX, chunkZ);
            _chunks[i] = root ?? throw new ArgumentNullException(nameof(root));
            _timestamps[i] = timestamp;
            return this;
        }

        /// <summary>
        /// Serialize to Anvil bytes. <paramref name="compression"/> is the chunk
        /// compression type: 1 gzip, 2 zlib (vanilla's default), 3 none.
        /// </summary>
        public byte[] ToBytes(int compression = 2)
        {
            if (compression < 1 || compression > 3)
                throw new ArgumentOutOfRangeException(nameof(compression));

            var locations = new byte[RegionFile.SectorSize];
            var timestamps = new byte[RegionFile.SectorSize];
            var body = new List<byte[]>();
            int nextSector = 2; // after the two header sectors

            for (int i = 0; i < RegionFile.ChunkCount; i++)
            {
                if (_chunks[i] == null) continue;

                byte[] plain = Nbt.Write(new Nbt.Root(string.Empty, _chunks[i]));
                byte[] payload = compression switch
                {
                    1 => GZip(plain),
                    2 => ZLib.Compress(plain),
                    3 => plain,
                    _ => throw new InvalidOperationException(),
                };

                // 4-byte length (compression byte + payload) + 1 compression byte.
                int length = payload.Length + 1;
                using var ms = new MemoryStream();
                ms.WriteByte((byte)(length >> 24));
                ms.WriteByte((byte)(length >> 16));
                ms.WriteByte((byte)(length >> 8));
                ms.WriteByte((byte)length);
                ms.WriteByte((byte)compression);
                ms.Write(payload, 0, payload.Length);
                int sectors = (int)((ms.Length + RegionFile.SectorSize - 1) / RegionFile.SectorSize);
                var padded = new byte[sectors * RegionFile.SectorSize];
                Array.Copy(ms.ToArray(), padded, (int)ms.Length);
                body.Add(padded);

                locations[i * 4] = (byte)(nextSector >> 16);
                locations[i * 4 + 1] = (byte)(nextSector >> 8);
                locations[i * 4 + 2] = (byte)nextSector;
                locations[i * 4 + 3] = (byte)sectors;

                int ts = _timestamps[i];
                timestamps[i * 4] = (byte)(ts >> 24);
                timestamps[i * 4 + 1] = (byte)(ts >> 16);
                timestamps[i * 4 + 2] = (byte)(ts >> 8);
                timestamps[i * 4 + 3] = (byte)ts;

                nextSector += sectors;
            }

            using var outMs = new MemoryStream();
            outMs.Write(locations, 0, locations.Length);
            outMs.Write(timestamps, 0, timestamps.Length);
            foreach (var b in body) outMs.Write(b, 0, b.Length);
            return outMs.ToArray();
        }

        private static byte[] GZip(byte[] plain)
        {
            using var ms = new MemoryStream();
            using (var gz = new System.IO.Compression.GZipStream(
                       ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                gz.Write(plain, 0, plain.Length);
            return ms.ToArray();
        }
    }
}
