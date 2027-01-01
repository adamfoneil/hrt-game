using HrtGame.Maps;

namespace HrtGame.Sim;

/// <summary>Plain data describing the world at one tick. Holds no references to server internals so it can be serialised later.</summary>
public sealed record WorldSnapshot(
    int Tick,
    float Time,
    LevelSnapshot Level,
    IReadOnlyList<PlayerSnapshot> Players,
    IReadOnlyList<EnemySnapshot> Enemies,
    IReadOnlyList<HostageSnapshot> Hostages,
    IReadOnlyList<Powerup> Powerups,
    IReadOnlyList<TargetSnapshot> Targets,
    ScoreSnapshot Score,
    RoundPhase Phase,
    IReadOnlyList<GameEvent> Events,
    IReadOnlyList<ArmorSnapshot>? Armors = null,
    IReadOnlyList<RocketSnapshot>? Rockets = null);

public sealed record ArmorSnapshot(int Id, float X, float Y, float Heading, float TurretAngle, bool IsDead, float AimLevel = 0f);

public sealed record RocketSnapshot(float X, float Y, float Angle);

/// <summary>
/// What a client needs to rebuild the level locally (map from seed and options) plus round-level numbers.
/// <see cref="Generation"/> changes whenever the host builds a new level.
/// </summary>
public sealed record LevelSnapshot(
    int Generation,
    int Seed,
    MazeOptions Maze,
    float VisionRadius,
    GameMode Mode,
    Difficulty Difficulty,
    int Round,
    int HostageTotal,
    int FirefightGuards,
    float ArmSeconds,
    bool GuardIncreaseDue,
    LevelExit Exit);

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
    float PrevX,
    float PrevY,
    float Radius,
    float Facing,
    bool IsMoving,
    bool Stealth,
    bool IsDead,
    uint InputSeq,
    float PingCharge,
    float PingRadius,
    IReadOnlyList<PowerupKind?> Slots,
    float SnapAimRemaining,
    SnapTargetSnapshot? SnapTarget,
    DroneSnapshot? Drone,
    bool ExitRevealed,
    IReadOnlyList<int> RevealedEnemies,
    IReadOnlyList<int> RevealedHostages,
    int Shots,
    int TargetHits,
    int TargetMisses,
    bool Paused = false,
    int RocketAmmo = 0,
    bool RocketArmed = false);

public sealed record SnapTargetSnapshot(float X, float Y);

public sealed record DroneSnapshot(float X, float Y);

public sealed record EnemySnapshot(int Id, float X, float Y, float Facing, EnemyState State, float Awareness, bool IsDead);

public sealed record HostageSnapshot(int Id, float X, float Y, bool IsFollowing, bool IsCaptured, int? CaptorId, float EscapeProgress);

public sealed record TargetSnapshot(int X, int Y);
