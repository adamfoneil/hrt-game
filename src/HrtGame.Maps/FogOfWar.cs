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

    /// <summary>True if the tile is seen from the player.</summary>
    public bool IsVisible(int x, int y) => _map.InBounds(x, y) && _visible[y * _map.Width + x];

    public bool IsExplored(int x, int y) => _map.InBounds(x, y) && _explored[y * _map.Width + x];

    /// <summary>Exact visible area from the player, or null before the first update.</summary>
    public VisibilityPolygon? VisiblePolygon { get; private set; }

    /// <summary>Recomputes visibility from a position in tile units; visible tiles become explored.</summary>
    public void Update(float originX, float originY, float? facing = null, IEnumerable<(float X, float Y, float? Facing)>? teammates = null)
    {
        Array.Clear(_visible);
        var polygons = new List<VisibilityPolygon> { VisibilityPolygon.Compute(_map, originX, originY, Radius, facing) };
        if (teammates is not null)
            foreach (var (x, y, f) in teammates)
                polygons.Add(VisibilityPolygon.Compute(_map, x, y, Radius, f));
        VisiblePolygons = polygons;
        VisiblePolygon = polygons[0];
        foreach (var poly in polygons)
            Mark(poly);
    }

    /// <summary>Visible areas of the player followed by any teammates whose view is shared.</summary>
    public IReadOnlyList<VisibilityPolygon> VisiblePolygons { get; private set; } = [];

    private void Mark(VisibilityPolygon poly)
    {
        float minX = poly.Origin.X, maxX = minX, minY = poly.Origin.Y, maxY = minY;
        foreach (var p in poly.Points)
        {
            minX = MathF.Min(minX, p.X);
            maxX = MathF.Max(maxX, p.X);
            minY = MathF.Min(minY, p.Y);
            maxY = MathF.Max(maxY, p.Y);
        }

        for (var y = (int)MathF.Floor(minY); y <= (int)MathF.Floor(maxY); y++)
            for (var x = (int)MathF.Floor(minX); x <= (int)MathF.Floor(maxX); x++)
            {
                if (!_map.IsFloor(x, y) || !TileTouches(poly, x, y))
                    continue;
                var i = y * _map.Width + x;
                _visible[i] = true;
                _explored[i] = true;
            }

        foreach (var (x, y) in poly.Walls)
        {
            var i = y * _map.Width + x;
            _visible[i] = true;
            _explored[i] = true;
        }
    }
    /// <summary>True if the tile centre or any corner lies inside the polygon.</summary>
    private static bool TileTouches(VisibilityPolygon poly, int x, int y) =>
        poly.Contains(x + 0.5f, y + 0.5f)
        || poly.Contains(x, y) || poly.Contains(x + 1, y) || poly.Contains(x, y + 1) || poly.Contains(x + 1, y + 1);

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
