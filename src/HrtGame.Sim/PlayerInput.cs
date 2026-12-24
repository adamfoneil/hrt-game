namespace HrtGame.Sim;

/// <summary>One-shot actions a player can trigger in a frame; combined as flags.</summary>
[Flags]
public enum InputCommands
{
    None = 0,
    Fire = 1,
    Ping = 2,
    UsePowerupLeft = 4,
    UsePowerupRight = 8,
}

/// <summary>
/// Everything the simulation needs to know about one player's controls for a frame.
/// Aim is a world position in tile units; the server never sees screen space or the camera.
/// </summary>
public readonly record struct PlayerInput(
    float MoveX,
    float MoveY,
    float AimX,
    float AimY,
    bool Stealth,
    InputCommands Commands,
    bool Paused = false)
{
    public bool IsMoving => MoveX != 0 || MoveY != 0;

    public bool Has(InputCommands command) => (Commands & command) != 0;
}
