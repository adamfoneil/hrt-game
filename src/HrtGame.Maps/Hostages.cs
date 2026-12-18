namespace HrtGame.Maps;

public enum CompassDirection
{
    North,
    East,
    South,
    West,
}

/// <summary>A hostage standing at the centre of a floor tile (position in tile units).</summary>
public sealed record Hostage(float X, float Y);

/// <summary>State of the compass HUD: which quadrant to light and whether the proximity light is on.</summary>
public readonly record struct CompassState(CompassDirection? Direction, bool InRange);

public static class HostageSystem
{
    /// <summary>Default hostage count per play (hardcoded until it becomes user-configurable).</summary>
    public const int DefaultHostageCount = 1;

    /// <summary>Distance in tiles within which the centre light turns on.</summary>
    public const float DefaultProximityRadius = 10f;

    /// <summary>
    /// Places hostages on distinct random floor tiles, never on the player's start tile.
    /// Reproducible for a given map seed. Returns fewer hostages if the map lacks free tiles.
    /// </summary>
    public static IReadOnlyList<Hostage> Place(TileMap map, int seed, int count, int excludeX, int excludeY)
    {
        var candidates = new List<(int X, int Y)>();
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
            if (map.IsFloor(x, y) && !(x == excludeX && y == excludeY))
                candidates.Add((x, y));

        var rng = new Random(unchecked(seed * 31 + 0x4057A6E));
        var result = new List<Hostage>();
        while (result.Count < count && candidates.Count > 0)
        {
            var i = rng.Next(candidates.Count);
            var (x, y) = candidates[i];
            candidates.RemoveAt(i);
            result.Add(new Hostage(x + 0.5f, y + 0.5f));
        }
        return result;
    }

    /// <summary>Quadrant by the dominant axis of the offset (screen coordinates: +Y is south). Ties go to east/west.</summary>
    public static CompassDirection QuadrantFor(float dx, float dy)
    {
        if (MathF.Abs(dx) >= MathF.Abs(dy))
            return dx >= 0 ? CompassDirection.East : CompassDirection.West;
        return dy > 0 ? CompassDirection.South : CompassDirection.North;
    }

    /// <summary>Compass state toward the nearest hostage; no direction when there are none.</summary>
    public static CompassState Evaluate(float playerX, float playerY, IReadOnlyList<Hostage> hostages,
        float proximityRadius = DefaultProximityRadius)
    {
        Hostage? nearest = null;
        var best = float.MaxValue;
        foreach (var h in hostages)
        {
            var dx = h.X - playerX;
            var dy = h.Y - playerY;
            var d = dx * dx + dy * dy;
            if (d < best)
            {
                best = d;
                nearest = h;
            }
        }

        if (nearest is null)
            return new CompassState(null, false);

        return new CompassState(
            QuadrantFor(nearest.X - playerX, nearest.Y - playerY),
            best <= proximityRadius * proximityRadius);
    }
}
