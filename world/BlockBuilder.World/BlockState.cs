using System;
using System.Collections.Generic;
using System.Linq;

namespace BlockBuilder.World
{
    /// <summary>
    /// One block state from a chunk section's palette: a namespaced block name
    /// and its string-valued properties (e.g. <c>minecraft:oak_log</c> with
    /// <c>axis=y</c>). The names and property keys are Minecraft's public block
    /// identifiers, not Mojang code.
    /// </summary>
    public sealed class BlockState : IEquatable<BlockState>
    {
        public string Name { get; }
        public IReadOnlyDictionary<string, string> Properties { get; }

        public static readonly BlockState Air = new BlockState("minecraft:air", null);

        public BlockState(string name, IReadOnlyDictionary<string, string> properties)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Properties = properties ?? Empty;
        }

        private static readonly IReadOnlyDictionary<string, string> Empty =
            new Dictionary<string, string>();

        public bool IsAir =>
            Name == "minecraft:air" || Name == "minecraft:cave_air" || Name == "minecraft:void_air";

        /// <summary>Parse a palette entry compound (Name + optional Properties).</summary>
        public static BlockState FromNbt(NbtTag tag)
        {
            var c = tag.AsCompound;
            var nameTag = c.Get("Name");
            if (nameTag == null)
                throw new ChunkFormatException("palette entry has no Name");
            Dictionary<string, string> props = null;
            var propsTag = c.Get("Properties");
            if (propsTag != null)
            {
                props = new Dictionary<string, string>();
                foreach (var kv in propsTag.AsCompound)
                    props[kv.Key] = kv.Value.AsString;
            }
            return new BlockState(nameTag.AsString, props);
        }

        public bool Equals(BlockState other)
        {
            if (other is null) return false;
            if (Name != other.Name) return false;
            if (Properties.Count != other.Properties.Count) return false;
            foreach (var kv in Properties)
                if (!other.Properties.TryGetValue(kv.Key, out var v) || v != kv.Value)
                    return false;
            return true;
        }

        public override bool Equals(object obj) => Equals(obj as BlockState);

        public override int GetHashCode()
        {
            int h = Name.GetHashCode();
            foreach (var kv in Properties.OrderBy(k => k.Key, StringComparer.Ordinal))
                h = (h * 397) ^ (kv.Key.GetHashCode() * 17 ^ kv.Value.GetHashCode());
            return h;
        }

        public override string ToString() =>
            Properties.Count == 0
                ? Name
                : $"{Name}[{string.Join(",", Properties.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key}={k.Value}"))}]";
    }
}
