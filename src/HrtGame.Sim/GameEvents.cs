using HrtGame.Maps;

namespace HrtGame.Sim;

/// <summary>One-off happenings the client turns into sound or effects (the inline PlayShot calls in the old GameCore).</summary>
public abstract record GameEvent;

public sealed record PlayerFired(int PlayerId, float FromX, float FromY, float ToX, float ToY) : GameEvent;

public sealed record GuardFired(int EnemyId, float X, float Y) : GameEvent;

public sealed record EnemyEngaged(int EnemyId) : GameEvent;

public sealed record HostageRescued(int HostageId) : GameEvent;

public sealed record HostageCaptured(int HostageId) : GameEvent;

public sealed record HostageAtExit(int HostageId) : GameEvent;

public sealed record PowerupCollected(int PlayerId) : GameEvent;

public sealed record PingFired(int PlayerId) : GameEvent;

public sealed record DroneDestroyed(int PlayerId, float X, float Y) : GameEvent;

public sealed record GuardsRespawned : GameEvent;

public sealed record RoundEnded(bool Won, bool FriendlyFire) : GameEvent;

/// <summary>Commands a client sends to the host besides per-frame input.</summary>
public abstract record GameCommand;

public sealed record StartGameCommand(GameConfig Config) : GameCommand;

public sealed record StartNextRoundCommand(bool AddHostage, bool AddGuard) : GameCommand;

public sealed record RegenerateCommand : GameCommand;

public sealed record SetDifficultyCommand(Difficulty Difficulty) : GameCommand;
