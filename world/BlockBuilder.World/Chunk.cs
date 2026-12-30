using System;
using System.Collections.Generic;

namespace BlockBuilder.World
{
    /// <summary>
    /// A 16×16×16 section of a chunk, decoded into a block grid. Built from the
    /// modern (1.18+) section NBT: a <c>block_states</c> compound with a
    /// <c>palette</c> (list of block states) and an optional <c>data</c> long
    /// array of packed palette indices. When <c>data</c> is absent the whole
    /// section is palette entry 0.
    /// </summary>
    public sealed class ChunkSection
    {
        public const int Size = 16;
        public const int BlockCount = Size * Size * Size; // 4096

        /// <summary>The section's vertical index (its lowest block is at Y*16).</summary>
        public int Y { get; }

        private readonly BlockState[] _palette;
        private readonly int[] _indices; // length 4096, or null when all entry 0

        private ChunkSection(int y, BlockState[] palette, int[] indices)
        {
            Y = y;
            _palette = palette;
            _indices = indices;
        }

        /// <summary>The block at section-local (x,y,z), each 0..15.</summary>
        public BlockState GetBlock(int x, int y, int z)
        {
            if ((uint)x >= Size || (uint)y >= Size || (uint)z >= Size)
                throw new ArgumentOutOfRangeException($"({x},{y},{z}) outside the 16^3 section");
            if (_indices == null) return _palette[0];
            // Block order within a section is YZX: i = y*256 + z*16 + x.
            int i = (y * Size + z) * Size + x;
            return _palette[_indices[i]];
        }

        internal static ChunkSection FromNbt(NbtTag sectionTag)
        {
            var c = sectionTag.AsCompound;
            int y = (int)(c.Get("Y")?.AsIntegral ?? 0);

            var blockStates = c.Get("block_states");
            if (blockStates == null)
                return null; // a section with no block_states (e.g. only light) has no blocks

            var bs = blockStates.AsCompound;
            var paletteTag = bs.Get("palette");
            if (paletteTag == null)
                throw new ChunkFormatException($"section Y={y} has block_states with no palette");

            var paletteList = paletteTag.AsList;
            var palette = new BlockState[paletteList.Count];
            for (int i = 0; i < paletteList.Count; i++)
                palette[i] = BlockState.FromNbt(paletteList[i]);
            if (palette.Length == 0)
                throw new ChunkFormatException($"section Y={y} has an empty palette");

            var dataTag = bs.Get("data");
            if (dataTag == null)
            {
                if (palette.Length != 1)
                    throw new ChunkFormatException(
                        $"section Y={y} has {palette.Length} palette entries but no data");
                return new ChunkSection(y, palette, null);
            }

            int bits = BitsPerIndex(palette.Length);
            int[] indices = BitPacking.Unpack(dataTag.AsLongArray, bits, BlockCount);
            foreach (int idx in indices)
                if ((uint)idx >= (uint)palette.Length)
                    throw new ChunkFormatException(
                        $"section Y={y} index {idx} out of palette range {palette.Length}");
            return new ChunkSection(y, palette, indices);
        }

        /// <summary>
        /// Bits per packed index: ceil(log2(paletteSize)), with a floor of 4,
        /// as vanilla uses for block states since 1.16.
        /// </summary>
        public static int BitsPerIndex(int paletteSize)
        {
            if (paletteSize <= 1) return 0;
            int bits = 0;
            int n = paletteSize - 1;
            while (n > 0) { bits++; n >>= 1; }
            return Math.Max(4, bits);
        }
    }

    /// <summary>
    /// A decoded chunk: its position, data version, and its sections keyed by
    /// section Y. Parses the modern (1.18+) chunk layout where sections live at
    /// the root under <c>sections</c>. Older layouts (a <c>Level</c> wrapper,
    /// capitalised <c>Sections</c>/<c>Palette</c>/<c>BlockStates</c>) are not
    /// decoded yet; <see cref="Parse"/> throws a clear error for them.
    /// </summary>
    public sealed class Chunk
    {
        /// <summary>1.18 (the first version with the modern section layout).</summary>
        public const int MinSupportedDataVersion = 2825;

        public int DataVersion { get; }
        public int X { get; }
        public int Z { get; }

        private readonly Dictionary<int, ChunkSection> _sections;

        private Chunk(int dataVersion, int x, int z, Dictionary<int, ChunkSection> sections)
        {
            DataVersion = dataVersion;
            X = x;
            Z = z;
            _sections = sections;
        }

        public IEnumerable<ChunkSection> Sections => _sections.Values;

        /// <summary>The section at vertical index <paramref name="sectionY"/>, or null.</summary>
        public ChunkSection Section(int sectionY) =>
            _sections.TryGetValue(sectionY, out var s) ? s : null;

        /// <summary>
        /// The block at chunk-local x,z (0..15) and world y. Returns air where no
        /// section covers that y or the section has no blocks.
        /// </summary>
        public BlockState GetBlock(int localX, int worldY, int localZ)
        {
            if ((uint)localX >= ChunkSection.Size || (uint)localZ >= ChunkSection.Size)
                throw new ArgumentOutOfRangeException($"local x/z ({localX},{localZ}) outside 0..15");
            int sectionY = worldY >> 4;
            var s = Section(sectionY);
            if (s == null) return BlockState.Air;
            return s.GetBlock(localX, worldY & 15, localZ);
        }

        public static Chunk Parse(NbtTag root)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            var c = root.AsCompound;

            if (c.Contains("Level") && !c.Contains("sections"))
                throw new ChunkFormatException(
                    "pre-1.18 chunk (has a Level wrapper); only the 1.18+ layout is decoded");

            int dataVersion = (int)(c.Get("DataVersion")?.AsIntegral ?? 0);
            if (dataVersion != 0 && dataVersion < MinSupportedDataVersion)
                throw new ChunkFormatException(
                    $"chunk DataVersion {dataVersion} is older than 1.18 ({MinSupportedDataVersion}); not decoded yet");

            int x = (int)(c.Get("xPos")?.AsIntegral ?? 0);
            int z = (int)(c.Get("zPos")?.AsIntegral ?? 0);

            var sectionsTag = c.Get("sections");
            if (sectionsTag == null)
                throw new ChunkFormatException("chunk has no sections");

            var sections = new Dictionary<int, ChunkSection>();
            foreach (var sTag in sectionsTag.AsList)
            {
                var section = ChunkSection.FromNbt(sTag);
                if (section != null) sections[section.Y] = section;
            }
            return new Chunk(dataVersion, x, z, sections);
        }
    }

    /// <summary>Thrown when a chunk's NBT doesn't match the expected layout.</summary>
    public sealed class ChunkFormatException : Exception
    {
        public ChunkFormatException(string message) : base(message) { }
    }
}
