using System.Numerics;

namespace HrtGame.Maps;

/// <summary>The exact (sub-tile) area visible from a point, as a star-shaped polygon around the origin.</summary>
public sealed class VisibilityPolygon
{
    public Vector2 Origin { get; init; }

    /// <summary>Boundary points ordered by angle around <see cref="Origin"/>.</summary>
    public IReadOnlyList<Vector2> Points { get; init; } = [];

    /// <summary>Ray angle of each boundary point (ascending), used for point-in-polygon lookups.</summary>
    private float[] Angles { get; init; } = [];

    /// <summary>Wall tiles that have at least one face within the visible area.</summary>
    public IReadOnlyCollection<(int X, int Y)> Walls { get; init; } = [];

    private const float AngleEpsilon = 1e-4f;
    private const int ArcSamples = 96;

    /// <summary>
    /// Computes the visible area. With a <paramref name="facing"/> angle, the view is the circle of <paramref name="radius"/>
    /// plus a forward strip of the same width (2 × radius) that extends until a wall blocks it.
    /// </summary>
    public static VisibilityPolygon Compute(TileMap map, float originX, float originY, float radius, float? facing = null)
    {
        var angles = new List<float>();
        for (var i = 0; i < ArcSamples; i++)
            angles.Add(i * MathF.Tau / ArcSamples - MathF.PI);

        var reach = facing is null ? radius : MathF.Max(map.Width, map.Height);
        if (facing is { } f0)
            foreach (var side in new[] { -MathF.PI / 2, MathF.PI / 2 })
            {
                var a = MathF.Atan2(MathF.Sin(f0 + side), MathF.Cos(f0 + side));
                angles.Add(a - AngleEpsilon);
                angles.Add(a);
                angles.Add(a + AngleEpsilon);
            }

        // Rays through every corner of a wall tile that borders floor, nudged either side, produce crisp shadows.
        var r = (int)MathF.Ceiling(reach) + 1;
        int ox = (int)MathF.Floor(originX), oy = (int)MathF.Floor(originY);
        for (var y = oy - r; y <= oy + r; y++)
            for (var x = ox - r; x <= ox + r; x++)
            {
                if (!map.InBounds(x, y) || map.IsFloor(x, y) || !BordersFloor(map, x, y))
                    continue;
                for (var c = 0; c < 4; c++)
                {
                    var dx = x + (c & 1) - originX;
                    var dy = y + (c >> 1) - originY;
                    if (dx * dx + dy * dy > (reach + 1.5f) * (reach + 1.5f))
                        continue;
                    var a = MathF.Atan2(dy, dx);
                    angles.Add(a - AngleEpsilon);
                    angles.Add(a);
                    angles.Add(a + AngleEpsilon);
                }
            }

        angles.Sort();

        var points = new List<Vector2>(angles.Count);
        var walls = new HashSet<(int, int)>();
        foreach (var a in angles)
        {
            var max = radius;
            if (facing is { } f)
            {
                var rel = a - f;
                if (MathF.Cos(rel) > 0)
                    max = MathF.Min(reach, MathF.Max(radius, radius / MathF.Max(MathF.Abs(MathF.Sin(rel)), 1e-4f)));
            }
            var (dist, wall) = Cast(map, originX, originY, MathF.Cos(a), MathF.Sin(a), max);
            points.Add(new Vector2(originX + MathF.Cos(a) * dist, originY + MathF.Sin(a) * dist));
            if (wall is { } w)
                walls.Add(w);
        }

        return new VisibilityPolygon { Origin = new Vector2(originX, originY), Points = points, Angles = angles.ToArray(), Walls = walls };
    }

    /// <summary>True if the point lies inside the polygon.</summary>
    public bool Contains(float x, float y)
    {
        var dx = x - Origin.X;
        var dy = y - Origin.Y;
        var angle = MathF.Atan2(dy, dx);
        var n = Points.Count;
        if (n < 3)
            return false;

        // Binary search for the wedge containing this angle.
        int lo = 0, hi = n;
        if (angle < AngleOf(0))
            lo = n - 1;
        else
            while (hi - lo > 1)
            {
                var mid = (lo + hi) / 2;
                if (AngleOf(mid) <= angle)
                    lo = mid;
                else
                    hi = mid;
            }

        var p0 = Points[lo];
        var p1 = Points[(lo + 1) % n];
        var cross = (p1.X - p0.X) * (y - p0.Y) - (p1.Y - p0.Y) * (x - p0.X);
        var originCross = (p1.X - p0.X) * (Origin.Y - p0.Y) - (p1.Y - p0.Y) * (Origin.X - p0.X);
        return cross * originCross >= 0;

        float AngleOf(int i) => Angles[i];
    }

    private static bool BordersFloor(TileMap map, int x, int y) =>
        map.IsFloor(x + 1, y) || map.IsFloor(x - 1, y) || map.IsFloor(x, y + 1) || map.IsFloor(x, y - 1);

    /// <summary>Grid traversal; returns the distance to the first wall (or max distance) and the wall tile hit.</summary>
    private static (float Distance, (int, int)? Wall) Cast(TileMap map, float ox, float oy, float dirX, float dirY, float max)
    {
        int x = (int)MathF.Floor(ox), y = (int)MathF.Floor(oy);
        var stepX = dirX > 0 ? 1 : -1;
        var stepY = dirY > 0 ? 1 : -1;
        var deltaX = dirX == 0 ? float.PositiveInfinity : MathF.Abs(1f / dirX);
        var deltaY = dirY == 0 ? float.PositiveInfinity : MathF.Abs(1f / dirY);
        var nextX = dirX == 0 ? float.PositiveInfinity : (dirX > 0 ? x + 1 - ox : ox - x) * deltaX;
        var nextY = dirY == 0 ? float.PositiveInfinity : (dirY > 0 ? y + 1 - oy : oy - y) * deltaY;

        while (true)
        {
            float t;
            if (nextX < nextY)
            {
                t = nextX;
                nextX += deltaX;
                x += stepX;
            }
            else
            {
                t = nextY;
                nextY += deltaY;
                y += stepY;
            }

            if (t >= max)
                return (max, null);
            if (!map.IsFloor(x, y))
                return (t, map.InBounds(x, y) ? (x, y) : null);
        }
    }
}
