using System.Text.Json.Serialization;
using HrtGame.Maps;

namespace HrtGame.Sim;

/// <summary>One-off happenings the client turns into sound or effects (the inline PlayShot calls in the old GameCore).</summary>
[JsonDerivedType(typeof(PlayerFired), nameof(PlayerFired))]
[JsonDerivedType(typeof(GuardFired), nameof(GuardFired))]
[JsonDerivedType(typeof(EnemyEngaged), nameof(EnemyEngaged))]
[JsonDerivedType(typeof(HostageRescued), nameof(HostageRescued))]
[JsonDerivedType(typeof(HostageCaptured), nameof(HostageCaptured))]
[JsonDerivedType(typeof(HostageKilled), nameof(HostageKilled))]
[JsonDerivedType(typeof(HostageAtExit), nameof(HostageAtExit))]
[JsonDerivedType(typeof(PowerupCollected), nameof(PowerupCollected))]
[JsonDerivedType(typeof(PowerupActivated), nameof(PowerupActivated))]
[JsonDerivedType(typeof(TrapTriggered), nameof(TrapTriggered))]
[JsonDerivedType(typeof(PlayerHit), nameof(PlayerHit))]
[JsonDerivedType(typeof(PingFired), nameof(PingFired))]
[JsonDerivedType(typeof(DroneDestroyed), nameof(DroneDestroyed))]
[JsonDerivedType(typeof(GuardsRespawned), nameof(GuardsRespawned))]
[JsonDerivedType(typeof(GuardKilled), nameof(GuardKilled))]
[JsonDerivedType(typeof(RoundEnded), nameof(RoundEnded))]
[JsonDerivedType(typeof(PlayerJoined), nameof(PlayerJoined))]
[JsonDerivedType(typeof(PlayerLeft), nameof(PlayerLeft))]
[JsonDerivedType(typeof(RocketFired), nameof(RocketFired))]
[JsonDerivedType(typeof(RocketExploded), nameof(RocketExploded))]
[JsonDerivedType(typeof(ArmorFired), nameof(ArmorFired))]
[JsonDerivedType(typeof(ArmorDestroyed), nameof(ArmorDestroyed))]
public abstract record GameEvent;

public sealed record RocketFired(int PlayerId) : GameEvent;

public sealed record RocketExploded(float X, float Y) : GameEvent;

public sealed record ArmorFired(int ArmorId, float X, float Y) : GameEvent;

public sealed record ArmorDestroyed(int ArmorId) : GameEvent;

public sealed record PlayerFired(int PlayerId, float FromX, float FromY, float ToX, float ToY) : GameEvent;

public sealed record GuardFired(int EnemyId, float X, float Y) : GameEvent;

public sealed record EnemyEngaged(int EnemyId) : GameEvent;

public sealed record HostageRescued(int HostageId) : GameEvent;

public sealed record HostageCaptured(int HostageId) : GameEvent;

public sealed record HostageKilled(int HostageId) : GameEvent;

public sealed record HostageAtExit(int HostageId) : GameEvent;

public sealed record PowerupCollected(int PlayerId) : GameEvent;

public sealed record PowerupActivated(int PlayerId) : GameEvent;

public sealed record TrapTriggered(int PlayerId) : GameEvent;

public sealed record PlayerHit(int PlayerId) : GameEvent;

public sealed record PingFired(int PlayerId) : GameEvent;

public sealed record DroneDestroyed(int PlayerId, float X, float Y) : GameEvent;

public sealed record GuardsRespawned : GameEvent;

public sealed record GuardKilled(int EnemyId) : GameEvent;

public sealed record RoundEnded(bool Won, bool FriendlyFire) : GameEvent;

public sealed record PlayerJoined(int PlayerId) : GameEvent;

public sealed record PlayerLeft(int PlayerId) : GameEvent;

/// <summary>Commands a client sends to the host besides per-frame input.</summary>
[JsonDerivedType(typeof(StartGameCommand), nameof(StartGameCommand))]
[JsonDerivedType(typeof(StartNextRoundCommand), nameof(StartNextRoundCommand))]
[JsonDerivedType(typeof(RegenerateCommand), nameof(RegenerateCommand))]
[JsonDerivedType(typeof(SetDifficultyCommand), nameof(SetDifficultyCommand))]
public abstract record GameCommand;

public sealed record StartGameCommand(GameConfig Config) : GameCommand;

public sealed record StartNextRoundCommand(bool AddHostage, bool AddGuard) : GameCommand;

public sealed record RegenerateCommand : GameCommand;

public sealed record SetDifficultyCommand(Difficulty Difficulty) : GameCommand;
