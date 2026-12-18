# hrt-game
A top-down 2D hostage rescue game inspired by Rainbow Six/Ghost Recon, but with very simple graphics.

Built with .NET 11 and the [Chroma](https://github.com/Chroma-2D/Chroma) 2D framework (NuGet package `Chroma`).

## Features
- Random maze generation with varying corridor widths (1–3 tiles; by default ~75% of corridors are 2+ tiles wide, tunable via `MazeOptions.WideCorridorChance`), always fully connected, optional seed for reproducibility.
- Player with WASD movement, mouse-aimed facing (circle avatar with a red directional pip), and wall collision.
- Hostages placed on random floor tiles (reproducible per map seed, never on the player's start tile). The count is a constant (`HostageSystem.DefaultHostageCount`, currently 1). Hostages are drawn as green circles, only while visible (fog of war).
- Compass HUD at bottom centre (screen space): a ring of four arcs (N/E/S/W). The arc toward the nearest hostage lights green, chosen by the dominant axis of the offset. The centre circle lights green when a hostage is within 10 tiles (`HostageSystem.DefaultProximityRadius`).

## Layout
- `src/HrtGame` – Chroma game (window + rendering)
- `src/HrtGame.Maps` – maze generator, tile map, player (framework-independent)
- `tests/HrtGame.Tests` – xUnit tests (connectivity, determinism, collision)

## Build, test, run
Requires the [.NET 11 SDK](https://dotnet.microsoft.com/download) (solution is `HrtGame.slnx`).

```
dotnet build
dotnet test
dotnet run --project src/HrtGame            # random map
dotnet run --project src/HrtGame -- 12345   # reproducible map for seed 12345
dotnet run --project src/HrtGame -- 12345 40 30   # seed, then maze size in cells (large levels scroll)
dotnet run --project src/HrtGame -- 12345 40 30 7 # ...and fog-of-war vision radius in tiles (default 5)
```

Fog of war: the map starts hidden; tiles within the vision radius and in line of sight (walls block it) are fully lit, and previously explored tiles stay visible but dimmed.

The camera follows the player and is clamped to the level bounds; levels smaller than the window are centred.

## Controls
| Key | Action |
|---|---|
| W / A / S / D | Move |
| Mouse | Aim / face |
| Space or R | Generate a new map |
| Esc | Quit |
| F11 | Toggle borderless fullscreen / 960x640 window |

The game starts in borderless fullscreen at the desktop resolution; the camera uses the actual window size each frame.

The current seed is shown in the window title.
