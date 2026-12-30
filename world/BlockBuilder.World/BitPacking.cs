using System;

namespace BlockBuilder.World
{
    /// <summary>
    /// Unpacks the long-array bit packing Minecraft uses for a section's block
    /// indices (and biomes). Since 1.16 an index never spans two longs: each
    /// long holds floor(64 / bits) indices in its low bits, high bits unused.
    /// (minecraft.wiki, "Chunk format".)
    /// </summary>
    public static class BitPacking
    {
        /// <summary>
        /// Unpack <paramref name="count"/> indices of <paramref name="bits"/>
        /// bits each from <paramref name="packed"/>.
        /// </summary>
        public static int[] Unpack(long[] packed, int bits, int count)
        {
            if (packed == null) throw new ArgumentNullException(nameof(packed));
            if (bits < 1 || bits > 32)
                throw new ArgumentOutOfRangeException(nameof(bits), $"bits={bits}");
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));

            int perLong = 64 / bits;
            int expectedLongs = (count + perLong - 1) / perLong;
            if (packed.Length != expectedLongs)
                throw new ChunkFormatException(
                    $"packed data is {packed.Length} longs, expected {expectedLongs} " +
                    $"({count} entries, {bits} bits, {perLong} per long)");

            long mask = (1L << bits) - 1;
            var result = new int[count];
            for (int i = 0; i < count; i++)
            {
                int longIndex = i / perLong;
                int offset = (i % perLong) * bits;
                result[i] = (int)(((ulong)packed[longIndex] >> offset) & (ulong)mask);
            }
            return result;
        }

        /// <summary>Pack indices the same way (for tests and the future save path).</summary>
        public static long[] Pack(int[] indices, int bits)
        {
            if (indices == null) throw new ArgumentNullException(nameof(indices));
            if (bits < 1 || bits > 32)
                throw new ArgumentOutOfRangeException(nameof(bits), $"bits={bits}");

            int perLong = 64 / bits;
            int longs = (indices.Length + perLong - 1) / perLong;
            long mask = (1L << bits) - 1;
            var packed = new long[longs];
            for (int i = 0; i < indices.Length; i++)
            {
                int longIndex = i / perLong;
                int offset = (i % perLong) * bits;
                packed[longIndex] |= (indices[i] & mask) << offset;
            }
            return packed;
        }
    }
}
