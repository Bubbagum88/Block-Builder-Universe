# World data core

The read/write path for Minecraft Java Edition worlds, as plain C# with **no
Unity dependency**, so it builds and is tested on a normal runner with no Unity
licence (`.github/workflows/world-tests.yml`). Unity consumes the same code via
the `netstandard2.1` target; the `net8.0` target is for the tests and local
tools.

This is the start of milestone **M1** (open a real world's region files and show
them in the diorama) from [../docs/DESIGN.md](../docs/DESIGN.md).

## What's here

- `BlockBuilder.World/`
  - `Nbt.cs` — the NBT tag model (`NbtTag`, `NbtList`, `NbtCompound`) and the
    reader/writer. Big-endian, Java modified UTF-8, gzip/zlib/uncompressed
    detection. Key order is preserved so read-then-write round-trips to the
    same bytes.
  - `BinaryIo.cs` — big-endian primitives, modified UTF-8, and a zlib wrapper
    over `DeflateStream` (netstandard2.1 has no `ZLibStream`).
  - `RegionFile.cs` — reads an Anvil region file (`r.X.Z.mca`): the 8 KiB
    header, chunk location/sector/timestamp tables, and a chunk's NBT by
    coordinates.
  - `RegionBuilder.cs` — assembles a region file from chunks (used by the tests
    today; the start of the M3 save path).
  - `BlockState.cs` — a palette entry: namespaced block name + string
    properties (e.g. `minecraft:oak_log[axis=y]`).
  - `BitPacking.cs` — unpacks (and packs) the long-array bit packing a section
    uses for its block indices (1.16+, no index spans two longs).
  - `Chunk.cs` — decodes a 1.18+ chunk into sections and a block grid:
    `chunk.GetBlock(localX, worldY, localZ)` returns the `BlockState`. Older
    layouts throw a clear error (not decoded yet).
  - `WorldFolder.cs` — a world on disk: reads `level.dat` (name, DataVersion),
    lists `region/*.mca`, reads a chunk by world coordinates (locating its
    region file), and checks `session.lock` (`IsOpenElsewhere`) so the future
    save path won't touch a world a server has open.
- `BlockBuilder.World.Tests/` — 37 xUnit tests: NBT round-trips for every tag
  type (including byte-identical re-serialisation and modified UTF-8 edge
  cases), region read-back across all three chunk compression types, and the
  chunk decode (packed palettes at several bit widths, single-palette sections,
  block properties, missing sections as air, bit-packing round-trips).

Clean-room: everything follows the public formats documented on minecraft.wiki.
No Mojang files are read, shipped, or used as fixtures — the tests synthesise
their own NBT and region bytes.

## Run the tests

```sh
cd world
dotnet test BlockBuilder.World.Tests/BlockBuilder.World.Tests.csproj
```

## Not done yet (next M1 steps)

- Decode pre-1.18 chunks (the `Level` wrapper with capitalised
  `Sections`/`Palette`/`BlockStates` and cross-long bit packing). Unknown/older
  versions currently throw a clear error rather than mis-reading.
- Hand the block grid to Unity meshing (greedy, one mesh per 16³ section).
