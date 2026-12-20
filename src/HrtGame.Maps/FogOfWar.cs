namespace HrtGame.Maps;

/// <summary>Tracks which tiles are currently visible and which have ever been explored (fog of war).</summary>
public sealed class FogOfWar
{
    private readonly TileMap _map;
    private readonly bool[] _visible;
    private readonly bool[] _explored;

    public FogOfWar(TileMap map, float radius = 5f)
    {
        _map = map;
        Radius = radius;
        _visible = new bool[map.Width * map.Height];
        _explored = new bool[map.Width * map.Height];
    }

    /// <summary>Vision radius in tiles.</summary>
    public float Radius { get; set; }

    public bool IsVisible(int x, int y) => _map.InBounds(x, y) && _visible[y * _map.Width + x];

    public bool IsExplored(int x, int y) => _map.InBounds(x, y) && _explored[y * _map.Width + x];

    /// <summary>Recomputes visibility from a position in tile units; visible tiles become explored.</summary>
    public void Update(float originX, float originY)
    {
        Array.Clear(_visible);

        var r = (int)MathF.Ceiling(Radius);
        int ox = (int)MathF.Floor(originX), oy = (int)MathF.Floor(originY);

        for (var y = oy - r; y <= oy + r; y++)
            for (var x = ox - r; x <= ox + r; x++)
            {
                if (!_map.InBounds(x, y))
                    continue;
                var dx = x + 0.5f - originX;
                var dy = y + 0.5f - originY;
                if (dx * dx + dy * dy > Radius * Radius)
                    continue;
                if (!HasLineOfSight(_map, originX, originY, x, y))
                    continue;
                var i = y * _map.Width + x;
                _visible[i] = true;
                _explored[i] = true;
            }
    }

    /// <summary>
    /// True if a ray from (originX, originY) to the centre of tile (tx, ty) is not blocked by a wall
    /// before reaching that tile. A wall tile that is the first obstacle is itself visible.
    /// </summary>
    public static bool HasLineOfSight(TileMap map, float originX, float originY, int tx, int ty)
    {
        float targetX = tx + 0.5f, targetY = ty + 0.5f;
        var dx = targetX - originX;
        var dy = targetY - originY;
        var steps = Math.Max(1, (int)MathF.Ceiling(MathF.Max(MathF.Abs(dx), MathF.Abs(dy)) * 4));

        for (var s = 0; s < steps; s++)
        {
            var t = s / (float)steps;
            int cx = (int)MathF.Floor(originX + dx * t), cy = (int)MathF.Floor(originY + dy * t);
            if (cx == tx && cy == ty)
                return true;
            if (!map.IsFloor(cx, cy))
                return false;
        }
        return true;
    }
}
