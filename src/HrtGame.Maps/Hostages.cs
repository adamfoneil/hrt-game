namespace HrtGame.Maps;

public enum CompassDirection
{
    North,
    East,
    South,
    West,
}

/// <summary>
/// A hostage (position in tile units). Once rescued it follows the player's trail with an organic
/// "accordion" rhythm: random reaction delays before moving and short random stops along the way.
/// </summary>
public sealed class Hostage
{
    public const float TouchDistance = 0.8f;
    public const float FollowDistance = 1.3f;
    public const float Speed = 5f;
    public const float MinimumPlayerDistance = 15f / 24f;
    public const float LineOfFireDistance = 20f / 24f;
    private const float ShotRadius = 0.35f;

    /// <summary>Wandering speed of an unrescued hostage, as a fraction of the player's stealth speed.</summary>
    public const float WanderSpeedScale = 0.6f;

    private const float TrailSpacing = 0.3f;

    private readonly Random _rng;
    private readonly List<(float X, float Y)> _trail = new();
    private float _timer;
    private bool _paused = true;
    private bool _wasFar;

    public float X { get; private set; }
    public float Y { get; private set; }
    public bool IsFollowing { get; private set; }

    /// <summary>Spotted by an enemy and being led to the exit.</summary>
    public bool IsCaptured { get; private set; }

    /// <summary>The guard that captured this hostage, while captured.</summary>
    public Enemy? Captor { get; private set; }

    /// <summary>True once a captured hostage has been delivered to the exit.</summary>
    public bool ReachedExit { get; private set; }

    private readonly List<(float X, float Y)> _path = new();
    private float _waitTimer;

    /// <summary>Minimum seconds between capture and reaching the exit.</summary>
    public const float MinEscapeSeconds = 30f;

    private float _escapeHold;
    private float _sinceCapture;

    /// <summary>Seconds the hostage was made to stand still at capture (0 when the route alone took long enough).</summary>
    public float EscapeHoldSeconds { get; private set; }

    /// <summary>Fraction (0..1) of the minimum escape time elapsed since capture.</summary>
    public float EscapeProgress => Math.Clamp(_sinceCapture / MinEscapeSeconds, 0f, 1f);

    public Hostage(float x, float y, int seed = 0)
    {
        X = x;
        Y = y;
        _rng = new Random(seed);
    }

    /// <summary>
    /// Autonomous behaviour while nobody has rescued it: sneaks between random spots at a reduced stealth speed,
    /// pausing when a move would enter an enemy's (slightly widened) awareness area. If an enemy
    /// touches it, it is captured and walked to the exit.
    /// </summary>
    public void UpdateAutonomous(TileMap map, IReadOnlyList<Enemy> enemies, EnemyOptions options,
        PlayerStealthOptions stealth, LevelExit exit, float delta, IReadOnlyList<(float X, float Y)>? players = null)
    {
        if (IsFollowing || ReachedExit)
            return;

        var scale = stealth.DetectScale(true);

        if (IsCaptured)
        {
            _sinceCapture += delta;
            if (_escapeHold > 0)
            {
                _escapeHold = MathF.Max(0, _escapeHold - delta);
                return;
            }
            if (_path.Count > 0)
                MoveAlong(options.PatrolSpeed * delta, players);
            if (exit.Contains(X, Y))
                ReachedExit = true;
            return;
        }

        foreach (var e in enemies)
        {
            var dx = e.X - X;
            var dy = e.Y - Y;
            if (dx * dx + dy * dy > TouchDistance * TouchDistance)
                continue;
            IsCaptured = true;
            Captor = e;
            _path.Clear();
            _path.AddRange(Pathfinder.FindPath(map, (int)X, (int)Y, exit.X, exit.Y));

            var length = 0f;
            var (px, py) = (X, Y);
            foreach (var (nx, ny) in _path)
            {
                length += Dist(px, py, nx, ny);
                (px, py) = (nx, ny);
            }
            _escapeHold = MathF.Max(0, MinEscapeSeconds - length / options.PatrolSpeed);
            _sinceCapture = 0;
            EscapeHoldSeconds = _escapeHold;
            return;
        }

        if (_waitTimer > 0)
        {
            _waitTimer -= delta;
            return;
        }

        if (_path.Count == 0)
        {
            PickDestination(map);
            _waitTimer = Range(0.5f, 2f);
            return;
        }

        // Look a little ahead so the hostage stops before walking into view.
        var (ax, ay) = _path[0];
        var margin = scale * 1.6f;
        foreach (var e in enemies)
        {
            if (e.Detects(map, ax, ay, options, margin))
            {
                _path.Clear();
                _waitTimer = Range(0.3f, 0.9f);
                return;
            }
        }

        MoveAlong(stealth.StealthSpeed * WanderSpeedScale * delta, players);
    }

    private void PickDestination(TileMap map)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var tx = (int)X + _rng.Next(-12, 13);
            var ty = (int)Y + _rng.Next(-12, 13);
            if (!map.InBounds(tx, ty) || !map.IsFloor(tx, ty))
                continue;
            var path = Pathfinder.FindPath(map, (int)X, (int)Y, tx, ty);
            if (path.Count == 0)
                continue;
            _path.AddRange(path);
            return;
        }
    }

    private void MoveAlong(float remaining, IReadOnlyList<(float X, float Y)>? players)
    {
        while (remaining > 0 && _path.Count > 0)
        {
            var (tx, ty) = _path[0];
            var d = Dist(X, Y, tx, ty);
            var step = MathF.Min(d, remaining);
            if (d > 0 && !MoveTowards(tx, ty, step, players))
                return;
            if (d <= remaining)
            {
                remaining -= d;
                _path.RemoveAt(0);
            }
            else
            {
                remaining = 0;
            }
        }
    }

    /// <summary>Starts following if the player is touching; returns true on the frame it happens.</summary>
    public bool TryRescue(float playerX, float playerY)
    {
        if (IsFollowing)
            return false;
        var dx = playerX - X;
        var dy = playerY - Y;
        if (dx * dx + dy * dy > TouchDistance * TouchDistance)
            return false;
        IsFollowing = true;
        IsCaptured = false;
        Captor = null;
        _path.Clear();
        _trail.Clear();
        return true;
    }

    /// <summary>Moves ahead of a player approaching along the same path.</summary>
    public void YieldFromPlayer(TileMap map, float previousX, float previousY, float playerX, float playerY)
    {
        var dx = playerX - previousX;
        var dy = playerY - previousY;
        var length = MathF.Sqrt(dx * dx + dy * dy);
        if (length == 0)
            return;

        var ux = dx / length;
        var uy = dy / length;
        var hx = X - previousX;
        var hy = Y - previousY;
        var along = hx * ux + hy * uy;
        var side = hx * uy - hy * ux;
        if (along < 0 || along > length + MinimumPlayerDistance || MathF.Abs(side) >= MinimumPlayerDistance)
            return;

        var targetAlong = MathF.Max(along, length + MinimumPlayerDistance);
        for (var attempt = 0; attempt < 24; attempt++)
        {
            var x = previousX + ux * targetAlong + uy * side;
            var y = previousY + uy * targetAlong - ux * side;
            if (map.IsFloor((int)MathF.Floor(x), (int)MathF.Floor(y)))
            {
                X = x;
                Y = y;
                return;
            }
            targetAlong += 0.25f;
        }
    }

    /// <summary>Steps sideways out of the player's shot path when close enough to react.</summary>
    public bool DodgeLineOfFire(TileMap map, float playerX, float playerY, float directionX, float directionY,
        IReadOnlyList<(float X, float Y)> players)
    {
        var dx = X - playerX;
        var dy = Y - playerY;
        var distance = MathF.Sqrt(dx * dx + dy * dy);
        if (distance > LineOfFireDistance)
            return false;

        var directionLength = MathF.Sqrt(directionX * directionX + directionY * directionY);
        if (directionLength == 0)
            return false;
        var ux = directionX / directionLength;
        var uy = directionY / directionLength;
        var along = dx * ux + dy * uy;
        if (along < 0)
            return false;
        var side = dx * uy - dy * ux;
        if (MathF.Abs(side) >= ShotRadius)
            return false;

        var sideDistance = ShotRadius + 0.05f;
        var sideX = uy;
        var sideY = -ux;
        var candidates = new[]
        {
            (X: playerX + ux * along + sideX * sideDistance, Y: playerY + uy * along + sideY * sideDistance),
            (X: playerX + ux * along - sideX * sideDistance, Y: playerY + uy * along - sideY * sideDistance),
        };
        var candidate = candidates
            .Where(p => map.IsFloor((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y)))
            .Where(p => players.All(q => Dist(p.X, p.Y, q.X, q.Y) >= MinimumPlayerDistance))
            .OrderBy(p => Dist(X, Y, p.X, p.Y))
            .Select(p => ((float X, float Y)?)p)
            .FirstOrDefault();
        if (candidate is null)
            return false;

        (X, Y) = candidate.Value;
        return true;
    }

    public void Follow(float playerX, float playerY, float delta, IReadOnlyList<(float X, float Y)>? players = null)
    {
        if (!IsFollowing)
            return;

        var last = _trail.Count > 0 ? _trail[^1] : (X, Y);
        if (Dist(last.Item1, last.Item2, playerX, playerY) >= TrailSpacing)
            _trail.Add((playerX, playerY));

        var far = Dist(X, Y, playerX, playerY) > FollowDistance;
        if (far && !_wasFar)
        {
            // Player pulled away: react after a short random delay.
            _paused = true;
            _timer = Range(0.1f, 0.5f);
        }
        _wasFar = far;

        if (!far)
        {
            _trail.Clear();
            return;
        }

        _timer -= delta;
        if (_timer <= 0)
        {
            _paused = !_paused;
            _timer = _paused ? Range(0.1f, 0.45f) : Range(0.4f, 1.4f);
        }
        if (_paused)
            return;

        Advance(Speed * delta, players);
    }

    /// <summary>
    /// Player is on the exit: ignore reaction delays and stops, retrace the player's trail,
    /// then head for the exit tile centre.
    /// </summary>
    public void Rush(float playerX, float playerY, float exitX, float exitY, float delta, IReadOnlyList<(float X, float Y)>? players = null)
    {
        if (!IsFollowing)
            return;

        var last = _trail.Count > 0 ? _trail[^1] : (X, Y);
        if (Dist(last.Item1, last.Item2, playerX, playerY) >= TrailSpacing)
            _trail.Add((playerX, playerY));

        var left = Advance(Speed * delta, players);
        if (left > 0)
        {
            var d = Dist(X, Y, exitX, exitY);
            if (d > 0)
                MoveTowards(exitX, exitY, MathF.Min(d, left), players);
        }
    }

    private float Advance(float remaining, IReadOnlyList<(float X, float Y)>? players)
    {
        while (remaining > 0 && _trail.Count > 0)
        {
            var (tx, ty) = _trail[0];
            var d = Dist(X, Y, tx, ty);
            var step = MathF.Min(d, remaining);
            if (d > 0 && !MoveTowards(tx, ty, step, players))
                return 0;
            if (d <= remaining)
            {
                remaining -= d;
                _trail.RemoveAt(0);
            }
            else
            {
                remaining = 0;
            }
        }
        return remaining;
    }

    private bool MoveTowards(float x, float y, float distance, IReadOnlyList<(float X, float Y)>? players)
    {
        var d = Dist(X, Y, x, y);
        var dx = (x - X) / d * distance;
        var dy = (y - Y) / d * distance;
        var fraction = players is null ? 1f : MovementFraction(X, Y, dx, dy, players);
        X += dx * fraction;
        Y += dy * fraction;
        return fraction == 1f;
    }

    /// <summary>Limits a movement segment before it enters the exclusion circle around any obstacle.</summary>
    public static float MovementFraction(float x, float y, float dx, float dy, IReadOnlyList<(float X, float Y)> obstacles)
    {
        double a = (double)dx * dx + (double)dy * dy;
        if (a == 0)
            return 1f;
        var fraction = 1d;
        foreach (var (ox, oy) in obstacles)
        {
            double rx = (double)x - ox, ry = (double)y - oy;
            double b = rx * dx + ry * dy;
            double c = rx * rx + ry * ry - (double)MinimumPlayerDistance * MinimumPlayerDistance;
            if (b >= 0)
                continue;
            if (c <= 0)
                return 0f;
            var discriminant = b * b - a * c;
            if (discriminant <= 0)
                continue;
            fraction = Math.Min(fraction, Math.Max(0, (-b - Math.Sqrt(discriminant)) / a));
        }
        return (float)fraction;
    }

    private float Range(float min, float max) => min + (float)_rng.NextDouble() * (max - min);

    private static float Dist(float ax, float ay, float bx, float by) =>
        MathF.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
}

/// <summary>The tile the player must reach, with the hostage in tow, to complete the level.</summary>
public readonly record struct LevelExit(int X, int Y)
{
    private const float HostageRadius = 0.3f;
    public float CentreX => X + 0.5f;
    public float CentreY => Y + 0.5f;

    /// <summary>
    /// Picks a random floor tile in the farthest half of floor tiles (by distance from the start),
    /// so the exit is never close to where the player begins. Reproducible for a given seed.
    /// </summary>
    public static LevelExit Place(TileMap map, int seed, int startX, int startY)
    {
        var tiles = new List<(int X, int Y, float D)>();
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                if (map.IsFloor(x, y))
                    tiles.Add((x, y, MathF.Sqrt((x - startX) * (x - startX) + (y - startY) * (y - startY))));
        if (tiles.Count == 0)
            return new LevelExit(startX, startY);

        tiles.Sort((a, b) => b.D.CompareTo(a.D));
        var rng = new Random(unchecked(seed * 17 + 0x3E817));
        var pick = tiles[rng.Next(Math.Max(1, tiles.Count / 2))];
        return new LevelExit(pick.X, pick.Y);
    }

    public bool Contains(float px, float py) => (int)MathF.Floor(px) == X && (int)MathF.Floor(py) == Y;

    public bool TouchesHostage(float px, float py)
    {
        var dx = px - Math.Clamp(px, X, X + 1);
        var dy = py - Math.Clamp(py, Y, Y + 1);
        return dx * dx + dy * dy <= HostageRadius * HostageRadius;
    }
}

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
            result.Add(new Hostage(x + 0.5f, y + 0.5f, rng.Next()));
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
            if (h.IsCaptured || h.IsFollowing)
                continue;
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
