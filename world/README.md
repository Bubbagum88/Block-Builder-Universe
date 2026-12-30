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
- `BlockBuilder.World.Tests/` — xUnit tests: NBT round-trips for every tag type
  (including byte-identical re-serialisation and modified UTF-8 edge cases), and
  region read-back across all three chunk compression types.

Clean-room: everything follows the public formats documented on minecraft.wiki.
No Mojang files are read, shipped, or used as fixtures — the tests synthesise
their own NBT and region bytes.

## Run the tests

```sh
cd world
dotnet test BlockBuilder.World.Tests/BlockBuilder.World.Tests.csproj
```

## Not done yet (next M1 steps)

- Parse a chunk's `sections[].block_states` (palette + bit-packed indices,
  `DataVersion`-dependent packing) into a block grid.
- Walk a world folder's `region/` directory; read `level.dat`; honour
  `session.lock`.
