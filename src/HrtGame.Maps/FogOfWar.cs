namespace HrtGame.Maps;

/// <summary>Tracks which tiles are currently visible and which have ever been explored (fog of war).</summary>
public sealed class FogOfWar
{
    private readonly TileMap _map;
    private readonly bool[] _visible;
    private readonly bool[] _explored;
    private readonly bool[] _lookVisible;

    public FogOfWar(TileMap map, float radius = 5f)
    {
        _map = map;
        Radius = radius;
        _visible = new bool[map.Width * map.Height];
        _explored = new bool[map.Width * map.Height];
        _lookVisible = new bool[map.Width * map.Height];
    }

    /// <summary>Vision radius in tiles.</summary>
    public float Radius { get; set; }

    /// <summary>True if the tile is seen from the player or from the temporary far-look point.</summary>
    public bool IsVisible(int x, int y) => _map.InBounds(x, y) && (_visible[y * _map.Width + x] || _lookVisible[y * _map.Width + x]);

    /// <summary>True if the tile is visible only because of the far-look; such tiles are forgotten when looking stops.</summary>
    public bool IsLookVisible(int x, int y) => _map.InBounds(x, y) && _lookVisible[y * _map.Width + x];

    public bool IsExplored(int x, int y) => _map.InBounds(x, y) && _explored[y * _map.Width + x];

    /// <summary>Exact visible area from the player, or null before the first update.</summary>
    public VisibilityPolygon? VisiblePolygon { get; private set; }

    /// <summary>Exact visible area from the far-look point, or null when not looking.</summary>
    public VisibilityPolygon? LookPolygon { get; private set; }

    /// <summary>Recomputes visibility from a position in tile units; visible tiles become explored.</summary>
    public void Update(float originX, float originY)
    {
        Array.Clear(_visible);
        VisiblePolygon = VisibilityPolygon.Compute(_map, originX, originY, Radius);
        Mark(VisiblePolygon, _visible, _explored);
    }

    /// <summary>Reveals tiles around a far-look point without marking them explored.</summary>
    public void UpdateLook(float originX, float originY)
    {
        Array.Clear(_lookVisible);
        LookPolygon = VisibilityPolygon.Compute(_map, originX, originY, Radius);
        Mark(LookPolygon, _lookVisible, null);
    }

    public void ClearLook()
    {
        Array.Clear(_lookVisible);
        LookPolygon = null;
    }

    private void Mark(VisibilityPolygon poly, bool[] visible, bool[]? explored)
    {
        var r = (int)MathF.Ceiling(Radius);
        int ox = (int)MathF.Floor(poly.Origin.X), oy = (int)MathF.Floor(poly.Origin.Y);

        for (var y = oy - r; y <= oy + r; y++)
            for (var x = ox - r; x <= ox + r; x++)
            {
                if (!_map.IsFloor(x, y) || !TileTouches(poly, x, y))
                    continue;
                var i = y * _map.Width + x;
                visible[i] = true;
                if (explored is not null)
                    explored[i] = true;
            }

        foreach (var (x, y) in poly.Walls)
        {
            var i = y * _map.Width + x;
            visible[i] = true;
            if (explored is not null)
                explored[i] = true;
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
