# hrt-game
A top-down 2D hostage rescue game inspired by Rainbow Six/Ghost Recon, but with very simple graphics.

Demos:

[YouTube](https://www.youtube.com/watch?v=AywRzOoB0dc)

[OneDrive](https://1drv.ms/v/c/8cd526f2191d2ef8/IQCQlUoOMcLrR5iwBLiW8dCoAbUBQdP33dt8lCXoe71XL0w?e=nUKxiQ)

![screenshot1](assets/screenshot1.png)

## Getting started
Check in [Releases](https://github.com/adamfoneil/hrt-game/releases). Install Windows installer (`HrtGame-Setup-<version>.exe`) or Mac and launch **HRT** from the Start menu. The game opens in borderless fullscreen with a mode menu.

Developers: see [tech-readme.md](tech-readme.md) for building and running from source.

## Game modes
Pick a mode from the start menu (press `1`, `2` or `3`, or click). Press `M` during play to return to the menu.

### 1. CSAR – combat search and rescue
Infiltrate a randomly generated building, find the hostage(s), and bring them to the exit alive.

- Locate each hostage and get them to follow you, then escort everyone to the exit tile. Just bump into them, and they'll follow you.
- Guards patrol the level and can capture hostages, so move carefully. If they capture hostages and escape the level, you lose.
- **Win** a round by getting all hostages to the exit. **Lose** if you or a hostage is killed.
- After each win you may add one more hostage and (on some rounds) one more guard before the next round. Your Wins/Losses are tracked in the bottom-right corner.

### 2. Firefight
Pure combat, no hostages. Start with 10 guards; eliminate all of them to win the round. Each round adds one more guard. Dying ends the round (and your score records a loss).

### 3. Shooting range
No guards or hostages. Practise your aim on targets; the HUD counts targets hit, shots fired and misses.

## How to play
### Controls
| Input | Action |
|---|---|
| W / A / S / D | Move |
| Mouse | Aim / face |
| Left click | Fire |
| Hold Shift | Stealth: move slower but much harder to detect |
| Hold right mouse | Faraway look: the camera pans toward the reticle (walls stop it) and reveals tiles around it |
| `` ` `` (backtick) | Sonar ping (when the meter is charged). Reveals enemy and hostage locations briefly if in range. |
| M | Return to the mode menu |
| F3 | Cycle difficulty: Easy / Normal / Hard (restarts the map) |
| Space or R | Generate a new map |
| F11 | Toggle borderless fullscreen / window |
| Esc | Quit |

### Seeing the level
- **Fog of war:** the map starts hidden. You see what is in your line of sight within your vision radius; areas you have explored stay visible but dimmed.
- **Compass (bottom centre):** four arcs point toward the nearest hostage; the centre lights up when one is close. Red indicates enemy is close. Green indicates hostage. Blue indicates exit direction and proximity.
- **Sonar ping:** stand still to charge the ping meter, then fire it to briefly reveal guards and hostages within range. The charge time is shorter while a hostage is held by a guard.
- **HUD:** hostages found, guards remaining, and your wins/losses.

### Guards
- Guards patrol closed routes and notice you inside their vision cone or when you are very close.
- **Unalerted** → **suspicious** (a yellow `!`; they stop and search) → **engaging** (they have seen you and shoot).
- A warning bar above the compass fills while you stay in view (about 1.5 seconds to be recognised); break line of sight to clear it.
- Guards notice fallen comrades, and gunfire is heard by nearby guards.
- Use stealth movement to slip past, or take them out.

### Aiming
Your shots scatter within the targeting pips around the reticle. The farther the reticle is from you, the wider the pips spread, so get closer for accurate fire.

## Difficulty
`F3` cycles Easy, Normal and Hard, which change how many guards patrol and how alert they are.
