# hrt-game – technical notes

Built with .NET 11 and the [Chroma](https://github.com/Chroma-2D/Chroma) 2D framework (NuGet package `Chroma`). For gameplay documentation see [README.md](README.md).

## Features (implementation details)
- Random maze generation where every corridor, room and doorway is at least 2 tiles wide (up to 3; minimum is `MazeOptions.MinCorridorWidth`, default 2), always fully connected, optional seed for reproducibility.
- Player with WASD movement, mouse-aimed facing (circle avatar with a red directional pip), and wall collision.
- Hostages placed on random floor tiles (reproducible per map seed, never on the player's start tile). The count is a constant (`HostageSystem.DefaultHostageCount`, currently 1). Hostages are drawn as green circles, only while visible (fog of war).
- Compass HUD at bottom centre (screen space): a ring of four arcs (N/E/S/W). The arc toward the nearest hostage lights green, chosen by the dominant axis of the offset. The centre circle lights green when a hostage is within 10 tiles (`HostageSystem.DefaultProximityRadius`).
- Enemies (maroon dots) patrol closed circuits (default 1 patrol of 2; `F3` cycles Easy/Normal/Hard). Each has an awareness cone (12 long, 5 wide) plus a close circle (`EnemyOptions`). States: unalerted, suspicious (yellow `!`, stops and searches), engaging (sees you; shoots). Staying in view fills a warning bar above the compass (1.5s to be recognised); breaking line of sight clears it.
- Stealth movement (hold Shift): slower, 1/3 detectability (`PlayerStealthOptions`).
- Sonar ping: armed after standing still (`PingArmSeconds` 6s, 4s while a hostage is captured); radius `PingMaxRadius` 20 tiles, expands at `PingSpeed` 24 tiles/s, reveals for `PingRevealSeconds` 1.5s.
- Fog of war: the map starts hidden; tiles within the vision radius and in line of sight (walls block it) are fully lit, and previously explored tiles stay visible but dimmed.
- The camera follows the player and is clamped to the level bounds; levels smaller than the window are centred. The game starts in borderless fullscreen at the desktop resolution; the camera uses the actual window size each frame.
- Shot scatter grows with reticle distance (`SpreadPerTile`); faraway look pans the camera toward the reticle (`LookGain`), stopped by walls.
- Game modes (`GameCore.StartGame`): CSAR (default), Firefight (`FirefightStartGuards` = 10, +1 per round), Shooting range.

## Debug keys
| Key | Action |
|---|---|
| F1 | Toggle awareness regions |
| F3 | Cycle difficulty (Easy/Normal/Hard) and regenerate |
| F4 | Reveal enemy locations through fog |
| F5 | Reveal hostage locations |
| Space or R | Generate a new map |
| F11 | Toggle borderless fullscreen / 960x640 window |

The current seed is shown in the window title.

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

## Windows installer
Requires [Inno Setup 6](https://jrsoftware.org/isinfo.php) (winget install JRSoftware.InnoSetup). Publishes a self-contained win-x64 build and packages it:

```powershell
.\installer\build-installer.ps1 -Version 0.1.0
```
Output: `artifacts\installer\HrtGame-Setup-<version>.exe` (per-user install by default, Start menu entry, optional desktop shortcut, uninstaller).
