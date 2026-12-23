using HrtGame.Maps;

namespace HrtGame.Sim;

public enum GameMode
{
    Csar,
    Firefight,
    Range,
}

/// <summary>Everything needed to (re)build a level deterministically; sent from the host to every client at round start.</summary>
public sealed record GameConfig(
    int Seed,
    MazeOptions Maze,
    GameMode Mode,
    Difficulty Difficulty,
    int Round,
    int ExtraHostages,
    int ExtraGuards,
    float VisionRadius);
