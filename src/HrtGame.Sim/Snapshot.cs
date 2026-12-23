using HrtGame.Maps;

namespace HrtGame.Sim;

/// <summary>Plain data describing the world at one tick. Holds no references to server internals so it can be serialised later.</summary>
public sealed record WorldSnapshot(
    int Tick,
    float Time,
    IReadOnlyList<PlayerSnapshot> Players,
    IReadOnlyList<EnemySnapshot> Enemies,
    IReadOnlyList<HostageSnapshot> Hostages,
    IReadOnlyList<Powerup> Powerups,
    IReadOnlyList<TargetSnapshot> Targets,
    ScoreSnapshot Score,
    RoundPhase Phase,
    IReadOnlyList<GameEvent> Events);

public enum RoundPhase
{
    Playing,
    Won,
    Lost,
    LostFriendlyFire,
}

public sealed record ScoreSnapshot(int Wins, int Losses);

public sealed record PlayerSnapshot(
    int Id,
    float X,
    float Y,
    float Facing,
    bool IsMoving,
    bool Stealth,
    bool IsDead,
    float PingCharge,
    float PingRadius,
    IReadOnlyList<PowerupKind?> Slots,
    float SnapAimRemaining,
    DroneSnapshot? Drone,
    bool ExitRevealed,
    int Shots,
    int TargetHits,
    int TargetMisses);

public sealed record DroneSnapshot(float X, float Y);

public sealed record EnemySnapshot(int Id, float X, float Y, float Facing, EnemyState State, float Awareness, bool IsDead);

public sealed record HostageSnapshot(int Id, float X, float Y, bool IsFollowing, bool IsCaptured, int? CaptorId, float EscapeProgress);

public sealed record TargetSnapshot(int X, int Y);
