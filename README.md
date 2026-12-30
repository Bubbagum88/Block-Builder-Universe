# Block Builder Universe

A VR builder for Minecraft Java worlds on Meta Quest 2, 3, 3S and Pro: the
world as a table-sized diorama you hold, turn and resize with your hands, then
drop into to walk around. Design: [docs/DESIGN.md](docs/DESIGN.md).

## Status

M0 (0.2.0): a made-up test island (not a Minecraft world yet) floats in front
of you at about table height. Grab it with one or both hands or controllers to
move, turn and resize it (Meta Interaction SDK).

## Stack

Unity 6.3 LTS (6000.3.30f1), Unity OpenXR 1.16.1, Meta XR Core SDK and
Interaction SDK 210.0.0, Vulkan, IL2CPP, arm64. The project is in `unity/`.

The scene and XR settings are made by `unity/Assets/Editor/BuildQuest.cs`
(menu **Block Builder > Build Quest APK**, or `BuildQuest.CI` in CI), so a
clean checkout builds with no setup clicks.

The Minecraft world read/write code lives in `world/` as plain C# with no Unity
dependency, so it is tested without a Unity licence
([world/README.md](world/README.md)). This is the groundwork for M1.

## Build

GitHub Actions (`.github/workflows/quest-apk.yml`, GameCI) builds the APK on
every push and pull request; download the `block-builder-quest` artifact.
It needs three repo secrets: `UNITY_LICENSE` (the text of your
`Unity_lic.ulf`), `UNITY_EMAIL` and `UNITY_PASSWORD`
([how](https://game.ci/docs/github/activation)). The APK is signed with the
debug key in `ci/debug.keystore`, so each build installs over the last.

The Godot 4 fallback is kept on the `godot-baseline` branch.
