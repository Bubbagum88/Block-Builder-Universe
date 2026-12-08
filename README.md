# Block Builder Universe

A VR builder for Minecraft-style block worlds on Meta Quest 2, 3, 3S and Pro:
the world as a table-sized diorama you hold, turn and resize with your
hands, then drop into to walk around.

## Status

Baseline only (0.1.0). A made-up test island (not a Minecraft world yet)
floats in front of you at about table height.

- **Grip, one hand:** hold the island; it follows your hand and turns with it.
- **Grip, both hands:** move, turn and resize it (hands apart = bigger, up to
  life size).

Reading Minecraft world files, block textures and the building tools come next.

## Build

GitHub Actions builds a debug APK on every push and pull request
(`.github/workflows/quest-apk.yml`, artifact `block-builder-quest-debug`).
It uses Godot 4.7.2 (Compatibility renderer) and the Godot OpenXR Vendors
plugin 5.1.0. The APK is signed with the debug key in `ci/debug.keystore`,
so each build installs over the last.

Without a headset, opening `game/` in the Godot editor and running it shows
the island from a fixed camera.
