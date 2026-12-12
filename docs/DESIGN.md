# Block Builder Universe: design

Status: draft for review (2026-12-08). Nothing here is built in Unity yet.

## Goal

A VR builder for real Minecraft Java worlds on Meta Quest. You hold a world
as a table-sized diorama, build in it with your hands, then drop in and walk
around at life size. First use: building on a home server's world.

## Platform and stack

- **Headsets:** Quest 2, 3, 3S and Pro. Quest 2 is the performance floor;
  the 3S is the test headset.
- **Engine:** Unity 6 LTS with the Meta XR Core SDK and the Meta Interaction
  SDK on OpenXR. This is the stack Pocket Lands ships (checked from its APK's
  library list: `libunity.so`, `libil2cpp.so`, `libInteractionSdk.so`,
  `libOVRPlugin.so`, `libOculusXRPlugin.so`, `libopenxr_loader.so`).
- **Fallback:** if Unity stops working for us, Godot 4. The merged Godot
  baseline is kept on the `godot-baseline` branch.

## Clean-room rule

The controls take after Pocket Lands, but nothing comes from its code, art,
sounds or text. Sources are only:

1. what the game visibly does when played (play-test notes, below),
2. public write-ups and videos,
3. Meta's public Interaction SDK, its samples and design guidelines.

Its APK is never decompiled. Only its file list was read, for the engine.

## Controls

The diorama is a **window onto a bigger world**. The world under the window
can scroll, and the window's edges set how much of it shows. That is how
Pocket Lands works, and it fits Minecraft worlds, which are far bigger than a
table.

| Action | Controllers | Hands | Where it comes from |
|---|---|---|---|
| Move, turn and resize the whole diorama | Grip the frame, one or both hands | Palm grab on the frame | Pocket Lands; Interaction SDK `Grabbable` + `GrabFreeTransformer` (any number of grab points), rotation limited to the vertical axis, scale limited from 0.004 m to 1 m per block |
| Scroll the world under the window | Grip on the terrain and drag | Fist on the terrain and drag | Pocket Lands ("a fist moves the map") |
| Resize the window (how many chunks show) | Grab an edge handle | Pinch an edge handle | Pocket Lands ("pinching moves the diorama's edges") |
| Place a box of blocks | Trigger at one corner, drag to the opposite corner, release | Pinch, drag, release | Pocket Lands (a box sized by two opposite corners). Ours: snaps to the block grid, wireframe preview with its size in blocks before release |
| Remove a box | The same, with the erase tool | The same | Ours |
| Pick a block | Palette panel, ray or poke | Palette panel, poke | Pocket Lands has a block menu. Ours: real Minecraft blocks, searchable, recent blocks first |
| Open the menu | Menu button | Palm up, then index pinch (non-dominant hand) | Meta's guideline for an options menu |
| Undo / redo | Left stick left / right | Menu buttons | Ours |
| Drop in at life size | Point at a spot, press A | Point, then a menu button | Pocket Lands (jump into first person). Ours: you land where you pointed |
| Walk, turn, fly when dropped in | Left stick moves, right stick snap-turns, B flies | Menu choice of locomotion | Pocket Lands offers several kinds of locomotion; snap turn is the default for comfort |
| Leave first person | Menu button, then "Back to table" | Menu | Ours |

Public notes on how Pocket Lands' hands work (its Devpost entry, by its
solo developer): pinch grabs and places blocks; the block catalog works by
ray or by grabbing a block straight off it; the ray turns itself off when the
pinch is near world blocks, so pointing and building don't fight. We do the
same with our own code: the hand ray hides within a few blocks of the
diorama's surface.

Improvements over Pocket Lands, all from public reports or our own needs:

- **Controllers are first-class.** Hand tracking was "hit or miss" in
  UploadVR's review (a fist release read as a move). Every action works on
  both, and hands get a short hold before a grab starts scrolling.
- **Minecraft tools:** fill, replace, copy and paste a selection, with exact
  block counts shown.
- **Undo history** for every edit, kept until the world is saved.

## UI rules (Meta's published numbers)

From [Hands UI best practices](https://developers.meta.com/horizon/design/hands-ui-best-practices/)
and [Input hierarchy](https://developers.meta.com/vr/design/interactions-input-hierarchy/):

- Touch (poke) panels 42 to 46 cm from the player. Ray panels 0.8 to 3 m.
  Nothing between 0.5 and 0.8 m.
- Targets at least 22 mm (48 dp), at least 12 mm apart.
- Hover, pressed and sound feedback on every press, pinch and grab (hands have
  no haptics). Buttons travel 7 mm.
- Panels stay level (no roll). Common controls in the lower half.
- No menus pinned to a moving wrist.
- Support controllers and hands; select with pinch or trigger.

## World data

- **Format:** Java Edition Anvil region files (`region/r.X.Z.mca`): zlib
  NBT chunks, sections of 16x16x16 with a block palette. The format is public
  (minecraft.wiki). Plan: our own C# reader and writer, so no native plugin
  in the Unity build. Horizon's `horizon-world` crate (MIT) is the reference
  for edge cases.
- **Versions:** read the world's `DataVersion`. Unknown versions open
  read-only.
- **Generation:** the server generates terrain. The editor only reads and
  edits chunks that exist.
- **Safety:** never write a world a server has open (check `session.lock`),
  and copy every region file before overwriting it.
- **Getting worlds on the headset:** to decide. The candidates are an adb
  push, a download from the server, or a share from the PC.

## Textures and models

- The player's own Minecraft install supplies textures and block models, read
  on their device. Mojang's files are never shipped. This is how HorizonCraft
  does it.
- Our own small pack is the fallback when there is no install. Its licence
  gets checked before use.

## Performance

- 72 Hz minimum on Quest 2, 90 Hz target on Quest 3 and 3S.
- Chunks meshed off the main thread with greedy meshing, one mesh per 16^3
  section, rebuilt only when edited.
- The diorama draws a lower level of detail when small, and full detail when
  you drop in.
- Budgets get measured on the 3S once there is something to measure, not
  guessed.

## Milestones

1. **M0:** Unity project matching the Godot baseline (test island, grab,
   move, turn, resize), APK on the 3S.
2. **M1:** open a real world's region files and show them in the diorama, with
   scrolling and window edges.
3. **M2:** place and remove boxes, block palette, undo.
4. **M3:** save back to region files safely.
5. **M4:** drop in at life size.
6. **M5:** live edits through a running server.

## Play-test notes to collect (isaac, on the 3S)

For each item, say what you do, what happens, and how it feels.

1. How a box of blocks is started, sized and finished. Can it be adjusted
   after release?
2. How a block type is chosen. Where the menu appears, and how it is opened
   and closed.
3. Scrolling the world vs moving the diorama: what decides which one happens?
4. Resizing the window's edges: limits, snapping.
5. Undo, if any.
6. Dropping into first person and coming back. Where you land.
7. Anything that felt bad (misfires, hard to reach, tiring).

A short recording, without passthrough, is just as good.

## Open decisions

- Where Unity builds run: your PC, GitHub Actions, or both.
- Edits as offline files, live through the server, or both (files first).
- A licence for the repo (it is public with none yet).
