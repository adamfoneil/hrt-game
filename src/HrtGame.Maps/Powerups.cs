namespace HrtGame.Maps;

public enum PowerupKind
{
    SnapAim,
    Drone,
    /// <summary>Banked like the others; when used, shows the exit tile through the fog for the rest of the level.</summary>
    ExitRevealer,
    /// <summary>A rocket launcher with <see cref="PowerupSystem.RocketShots"/> shots. Never a trap.</summary>
    RocketLauncher,
}

/// <summary>A pickup lying on a floor tile.</summary>
public sealed record Powerup(int X, int Y, PowerupKind Kind);

public static class PowerupSystem
{
    public const int DefaultSnapAimCount = 2;
    public const int DefaultDroneCount = 1;
    public const int DefaultExitRevealerCount = 1;
    public const int DefaultRocketLauncherCount = 3;
    public const int RocketShots = 3;

    /// <summary>Seconds snap aim stays active once used.</summary>
    public const float SnapAimSeconds = 30f;

    /// <summary>Number of powerups the player can bank at once (left and right Ctrl).</summary>
    public const int SlotCount = 2;

    /// <summary>
    /// Places powerups on distinct random floor tiles, avoiding the given tiles.
    /// Reproducible for a given map seed.
    /// </summary>
    public static IReadOnlyList<Powerup> Place(TileMap map, int seed, PowerupKind kind, int count,
        IEnumerable<(int X, int Y)> exclude)
    {
        var blocked = new HashSet<(int X, int Y)>(exclude);
        var candidates = new List<(int X, int Y)>();
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                if (map.IsFloor(x, y) && !blocked.Contains((x, y)))
                    candidates.Add((x, y));

        var rng = new Random(unchecked(seed * 53 + 0x5A4A9 + (int)kind));
        var result = new List<Powerup>();
        while (result.Count < count && candidates.Count > 0)
        {
            var i = rng.Next(candidates.Count);
            var (x, y) = candidates[i];
            candidates.RemoveAt(i);
            result.Add(new Powerup(x, y, kind));
        }
        return result;
    }

    /// <summary>Banks a powerup in the leftmost free slot. Returns false when every slot is full.</summary>
    public static bool TryBank(PowerupKind?[] slots, PowerupKind kind)
    {
        for (var i = 0; i < slots.Length; i++)
            if (slots[i] is null)
            {
                slots[i] = kind;
                return true;
            }
        return false;
    }
}
