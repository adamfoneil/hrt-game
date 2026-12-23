# Client/server refactor – state inventory (step 1)

Goal: split `GameCore` (src/HrtGame/GameCore.cs, ~1,480 lines) into an authoritative **server** simulation and a Chroma **client**, so single-player runs an in-process server and multiplayer later swaps the transport. No code moves in this step; this document defines the boundaries for review.

Legend: **S** = server-only (authoritative, never sent), **R** = replicated (server owns, client reads from snapshot), **C** = client-only (presentation/input), **P** = per-player (one instance per player on the server).

## 1. Map, level and round

| Field | Class | Notes |
|---|---|---|
| `_seed`, `_nextSeed`, `_seedSource` | S (seed R) | Host picks seed; clients receive it to rebuild the map locally. |
| `_options` (MazeOptions) | S (R at start) | Sent in the "start game" message. |
| `_map` (TileMap) | S + C copy | Deterministic from seed+options, so clients regenerate it rather than receiving tiles. |
| `_exit` (LevelExit) | R | Placed from seed; client may derive it, but treat as replicated. Visibility (`_exitRevealed`) is per player. |
| `_round`, `_extraHostages`, `_extraGuards` | S (round R) | Progression rules live on the server. |
| `_rangeMode`, `_firefightMode` | S (R) | Become a `GameMode` enum in the start message. |
| `_difficulty`, `_enemyOptions`, `_stealthOptions` | S (R) | Options are static data per difficulty; send difficulty only. |
| `_wins`, `_losses` | S (R) | Session score. |
| `_dialogOpen`, `_lastWon`, `_friendlyFire`, `_guardIncreaseDue`, `_addHostage`, `_addGuard` | S state, C UI | Server exposes `RoundResult { Won, Reason, GuardIncreaseDue }` and accepts a `StartNextRound(addHostage, addGuard)` command. The toggles are client UI until submitted. |
| `_menuOpen`, `_paused` | C | In single-player pause also stops the server tick (local connection only). |
| `_clock` | S (R) | Server time; clients use snapshot time for effects. |

## 2. Player (one per connected player → **P**)

| Field | Class | Notes |
|---|---|---|
| `_player` (X, Y, Radius, Facing) | P, R | Movement/collision is server-authoritative (`Player.Move`). |
| `_stealth` | P, R | Input flag; affects detection and footstep audio. |
| `_stillTime`, `_pingRadius`, `_enemyRevealUntil[]`, `_hostageRevealUntil[]` | P, R (own player only) | Ping meter/ring are replicated to the owner. Reveals are *information* and must be sent only to the pinging player (or team, if co-op shares it). |
| `_slots[]` (banked powerups) | P, R (owner) | |
| `_snapAimUntil` | P, R (owner) | |
| `_droneActive`, `_droneX/_droneY`, `_dronePathAt`, `_dronePath`, `_droneSeen`, `_droneRevealUntil` | P | Drone is simulated on the server; position is R, `_droneRevealUntil` is information for the owner. |
| `_exitRevealed` | P, R (owner) | |
| `_nextFireAt` | P, S | Fire-rate limiting must be server-side. |
| `_shots`, `_targetHits`, `_targetMisses` | P, R (owner) | Range-mode stats. |
| `_tracerEnd`, `_tracerUntil` | event | Becomes a `PlayerFired` event (origin, end); the client renders the tracer. |
| `_fog` (FogOfWar) | C | Per-client visibility/explored memory. Server does not need it, except see range targets below. |

## 3. World entities

| Field | Class | Notes |
|---|---|---|
| `_enemies` (X, Y, Facing, State, Awareness, IsDead, route) | S state, R subset | Replicate position, facing, state, dead flag. `Awareness`, `CanSeePlayer`, `LastKnown`, `Route` are server detail; `Awareness` is needed by the awareness bar, so replicate it to the player it targets. |
| `_pendingSpawns`, `_guardAlertUntil`, `_combatRng` | S | `_guardAlertUntil` drives the HUD flash → `GuardsRespawned` event. |
| `_hostages` (X, Y, IsFollowing, IsCaptured, Captor, ReachedExit, EscapeProgress) | S state, R subset | Replicate position, following/captured flags, escape progress. Captor becomes an enemy id. |
| `_exitedHostages` | S | Server emits `HostageAtExit` event (success sound). |
| `_powerups` | S, R | Pickups removed on collect. |
| `_targets` (RangeTarget) + `_rangeRng`, `_nextTargetAt` | S, R | Range mode spawns targets on tiles *visible to the player*. That needs the player's visibility, so the server computes it with `FogOfWar.HasLineOfSight`/a server-side visibility check rather than the client `_fog`. |

## 4. Presentation / client-only

HUD and menu fields, colors, audio clips, and drawing code stay in the client: `_showHostages`, `_showAwareness`, `_revealEnemies` (debug), all `*Box` rectangles, color constants, `TileSize`, `HudHeight`, `CompassRadius`, `DroneSize`, `_playerShot` and the other `AudioClip`s, footstep state (`_runSteps`, `_walkSteps`, `_stepRng`, `_stepVariant`, `_stepRepeatsLeft`, `_lastStepStealth`, `_nextStepAt`), `CameraOffset()`, and all `Draw*` methods.

Debug reveals (`_revealEnemies`, `_showHostages`) read replicated data, but they must be disabled or ignored for non-local servers once information hiding is enforced.

## 5. Behaviours embedded in GameCore that must move to the server

| Where today | Behaviour | Target |
|---|---|---|
| `Update` | Movement with sub-stepping, pickup collection, hostage rescue/follow/rush, win/lose checks, enemy updates, `NoticeBodies`, `HitPlayer` | `Simulation.Step` |
| `UpdatePing`, `TryPing` | Ping arming/expansion/reveal | Simulation (per player) |
| `UsePowerup`, `UpdateDrone`, `CollectPowerups`, `SnapTarget`, `HasLineOfSight` | Powerups and aim assist | Simulation |
| `Fire` | Spread, ray cast, hit resolution, kills, friendly fire, respawn queue, range targets | Simulation (`Fire` command with the client's reticle position) |
| `UpdateGuardShots`, `StartGame`, `StartNextRound`, `Regenerate`, `OpenRoundDialog` | Round lifecycle | Simulation |

## 6. Audio and effects → events

Sounds are currently triggered inline. They become snapshot events that the client maps to clips (guard-shot hearing radius is applied on the client from the event position, or on the server per player):

| Today | Event |
|---|---|
| `PlayShot(_playerShot)` in `Fire` | `PlayerFired(playerId, from, to)` (also tracer) |
| `UpdateGuardShots` | `GuardFired(enemyId, pos)` |
| `PlayShot(_alertAlarm)` | `EnemyEngaged(enemyId)` |
| `PlayShot(_acquireSound)` | `HostageRescued` |
| `PlayShot(_escapeAlarm)` | `HostageCaptured` |
| `PlayShot(_successSound)` | `HostageAtExit` |
| `PlayShot(_powerupSound)` | `PowerupCollected(playerId)` |
| `PlayShot(_pingSound)` | `PingFired(playerId)` |
| drone shot down | `DroneDestroyed` |
| `OpenRoundDialog` | `RoundEnded(won, reason)` |
| `EventLog.Write` calls | Server-side log (kept as is) |

Footsteps stay client-side but are driven by the replicated `moving`/`stealth` state of each player.

## 7. Proposed protocol types (plain data, no server references)

- `PlayerInput`: `Move (dx, dy)`, `Aim (world x, y)`, `Stealth`, plus edge commands `Fire`, `Ping`, `UsePowerup(slot)`.
- `GameConfig` (sent on start): `Seed`, `MazeOptions`, `Mode`, `Difficulty`, `Round`, `ExtraHostages`, `ExtraGuards`, `VisionRadius`.
- `WorldSnapshot`: `Tick`, `Time`, `Players[]`, `Enemies[]`, `Hostages[]`, `Powerups[]`, `Targets[]`, `Drones[]`, `Score`, `RoundState`, `Events[]`.
- Commands: `StartGame(config)`, `StartNextRound(addHostage, addGuard)`, `Regenerate`, `SetDifficulty`.

## 8. Findings and risks

1. **Aim depends on camera.** `Player.AimAt` and `Fire` use the mouse converted through `CameraOffset()`. The client must convert to world coordinates and send them; the server must never see screen space. The reticle spread (`AimSpread`) uses the reticle position, so it must be computed server-side from that world position.
2. **Snap aim and range targets** read `_fog` / line-of-sight. The server needs its own line-of-sight (`FogOfWar.HasLineOfSight` is static and reusable).
3. **Enemies track a single player.** `Enemy.Update`, `Detects`, `NoticeBodies`, `ReactToShot`, `Hostage.UpdateAutonomous` and `HitPlayer` all take one `px, py`. They need a player list (or target selection) – this is step 5 of the plan, but the data model should anticipate it now (`HitPlayer` → hit player id).
4. **Per-frame flags.** `FiredThisFrame` and `HitPlayer` are polled by `GameCore`. They map naturally to events but must be consumed once per tick.
5. **Unseeded RNG.** `_combatRng`, `_rangeRng`, `_stepRng`, `_seedSource` use `new Random()`. Combat and range RNG move to the server (seeded from the round seed for testability); `_stepRng` stays client-side.
6. **`Alive` allocates a list each call** and is used in drawing and HUD; fix when snapshots replace direct access.
7. **Frame-rate dependent simulation.** Movement is `speed * delta` with sub-stepping. The server needs a fixed timestep (e.g. 60 Hz) with interpolation on the client; this is the main risk to single-player feel and needs a play-test.
8. **Information hiding.** Enemy positions are always known to the client today and hidden only by fog at draw time. For single-player this is fine; for multiplayer the server should omit entities that no player can see or has revealed. Not required for the in-process phase.
9. **Pause/menu.** `Update` returns early while menu/dialog/pause are open, so the server tick must be stoppable by the local client.
10. **`Window.Title` string** reads `_seed`, map size and `ArmSeconds`; the client reads those from the snapshot/config.

## 9. Suggested next steps

2. Add `PlayerInput`, `GameConfig`, `WorldSnapshot`, event types in a new `HrtGame.Sim` project; route `GameCore` through them without moving logic.
3. Move simulation (section 5) into `HrtGame.Sim` with a fixed-timestep `Step`.
4. Switch rendering/audio to snapshots and events.
5. Convert enemies/hostages to multi-player targeting.
6. Tests, including a headless two-player simulation.
