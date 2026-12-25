namespace HrtGame.Maps;

/// <summary>Player with a circular body, positioned in tile units, that collides with wall tiles.</summary>
public sealed class Player
{
    public float X { get; private set; }
    public float Y { get; private set; }
    public float Radius { get; }

    /// <summary>Facing angle in radians (0 = +X, increasing clockwise on screen).</summary>
    public float Facing { get; set; }

    public Player(float x, float y, float radius = 0.35f)
    {
        X = x;
        Y = y;
        Radius = radius;
    }

    /// <summary>Places the player at the centre of the first floor tile found scanning from the top-left.</summary>
    public static Player SpawnOn(TileMap map)
    {
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                if (map.IsFloor(x, y))
                    return new Player(x + 0.5f, y + 0.5f);
        throw new InvalidOperationException("Map has no floor tiles.");
    }

    /// <summary>Places the player at the centre of a random floor tile; reproducible for a given seed.</summary>
    public static Player SpawnRandom(TileMap map, int seed)
    {
        var floors = new List<(int X, int Y)>();
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                if (map.IsFloor(x, y))
                    floors.Add((x, y));
        if (floors.Count == 0)
            throw new InvalidOperationException("Map has no floor tiles.");
        var pick = floors[new Random(unchecked(seed * 13 + 0x5A17)).Next(floors.Count)];
        return new Player(pick.X + 0.5f, pick.Y + 0.5f);
    }

    public void AimAt(float targetX, float targetY) =>
        Facing = MathF.Atan2(targetY - Y, targetX - X);

    /// <summary>Moves by (dx, dy) tiles, resolving each axis separately so the player slides along walls.</summary>
    public void Move(TileMap map, float dx, float dy, IReadOnlyList<(float X, float Y)>? hostages = null)
    {
        if (hostages is not null)
            dx *= Hostage.MovementFraction(X, Y, dx, 0, hostages);
        if (!Collides(map, X + dx, Y))
            X += dx;
        if (hostages is not null)
            dy *= Hostage.MovementFraction(X, Y, 0, dy, hostages);
        if (!Collides(map, X, Y + dy))
            Y += dy;
    }

    private bool Collides(TileMap map, float cx, float cy)
    {
        var minX = (int)MathF.Floor(cx - Radius);
        var maxX = (int)MathF.Floor(cx + Radius);
        var minY = (int)MathF.Floor(cy - Radius);
        var maxY = (int)MathF.Floor(cy + Radius);

        for (var ty = minY; ty <= maxY; ty++)
            for (var tx = minX; tx <= maxX; tx++)
            {
                if (map.IsFloor(tx, ty))
                    continue;
                var nx = Math.Clamp(cx, tx, tx + 1);
                var ny = Math.Clamp(cy, ty, ty + 1);
                var ddx = cx - nx;
                var ddy = cy - ny;
                if (ddx * ddx + ddy * ddy < Radius * Radius)
                    return true;
            }
        return false;
    }
}
