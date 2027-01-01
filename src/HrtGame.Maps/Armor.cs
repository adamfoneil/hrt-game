namespace HrtGame.Maps;

/// <summary>Tunable armor values (tile units, seconds, radians).</summary>
public static class ArmorOptions
{
    public const float Length = 2f;
    public const float Width = 1f;
    public const float Speed = 1.5f;

    /// <summary>The turret turns 10 degrees per second.</summary>
    public const float TurretSpeed = 10f * MathF.PI / 180f;

    public const float Range = 10f;
    public const float FireInterval = 3f;

    /// <summary>Turret must be within this angle (radians) of its target to fire.</summary>
    public const float AimTolerance = 2f * MathF.PI / 180f;

    /// <summary>First guard count at which armor appears; one more armor unit is added per two further guards.</summary>
    public const int MinGuards = 3;

    public static int CountFor(int guards) => guards < MinGuards ? 0 : 1 + (guards - MinGuards) / 2;
}

/// <summary>
/// A 2x1 armored vehicle patrolling a random route like a guard. Its turret auto-targets the closest player in view.
/// Immune to ordinary bullets; only a rocket destroys it.
/// </summary>
public sealed class ArmorUnit
{
    private readonly IReadOnlyList<(float X, float Y)> _route;
    private int _routeIndex;
    private float _cooldown;
    private readonly Random _rng;
    private float _wanderAngle;
    private float _wanderTime;

    public ArmorUnit(IReadOnlyList<(float X, float Y)> route, int startIndex)
    {
        _route = route;
        _rng = new Random(startIndex * 7919 + route.Count);
        _routeIndex = route.Count == 0 ? 0 : startIndex % route.Count;
        if (route.Count > 0)
        {
            X = route[_routeIndex].X;
            Y = route[_routeIndex].Y;
            _routeIndex = (_routeIndex + 1) % route.Count;
            Heading = AxisHeading(route[_routeIndex].X - X, route[_routeIndex].Y - Y, 0f);
        }
        TurretAngle = Heading;
    }

    public float X { get; private set; }
    public float Y { get; private set; }

    /// <summary>Hull direction, always along a tile axis.</summary>
    public float Heading { get; private set; }
    public float TurretAngle { get; private set; }
    public bool IsDead { get; private set; }

    /// <summary>0..1 - how closely the turret is pointed at a visible target; 1 means it fires.</summary>
    public float AimLevel { get; private set; }

    public ArmorUnit SpawnReplacement(Random rng) => new(_route, _route.Count == 0 ? 0 : rng.Next(_route.Count));

    public bool FiredThisFrame { get; private set; }
    public bool HitPlayer { get; private set; }

    /// <summary>Index into the target list passed to <see cref="Update"/> of the target fired on.</summary>
    public int TargetIndex { get; private set; }

    public void Kill() => IsDead = true;

    /// <summary>True if the point lies on the hull (grown by <paramref name="margin"/> tiles).</summary>
    public bool Contains(float px, float py, float margin = 0f)
    {
        float dx = px - X, dy = py - Y;
        var c = MathF.Cos(Heading);
        var s = MathF.Sin(Heading);
        var along = dx * c + dy * s;
        var across = -dx * s + dy * c;
        return MathF.Abs(along) <= ArmorOptions.Length / 2f + margin && MathF.Abs(across) <= ArmorOptions.Width / 2f + margin;
    }

    public void Update(TileMap map, IReadOnlyList<(float X, float Y)> targets, float dt)
    {
        FiredThisFrame = HitPlayer = false;
        if (IsDead)
            return;
        _cooldown = MathF.Max(0f, _cooldown - dt);

        if (_route.Count > 0)
        {
            var (tx, ty) = _route[_routeIndex];
            var dx = tx - X;
            var dy = ty - Y;
            var dist = MathF.Sqrt(dx * dx + dy * dy);
            var step = ArmorOptions.Speed * dt;
            if (dist <= step)
            {
                X = tx;
                Y = ty;
                _routeIndex = (_routeIndex + 1) % _route.Count;
            }
            else
            {
                X += dx / dist * step;
                Y += dy / dist * step;
                Heading = AxisHeading(dx, dy, Heading);
            }
        }

        (float X, float Y)? target = null;
        var targetIndex = -1;
        var best = float.MaxValue;
        for (var i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            var d = (t.X - X) * (t.X - X) + (t.Y - Y) * (t.Y - Y);
            if (d < best && d <= ArmorOptions.Range * ArmorOptions.Range
                && FogOfWar.HasLineOfSight(map, X, Y, (int)MathF.Floor(t.X), (int)MathF.Floor(t.Y)))
            {
                best = d;
                target = t;
                targetIndex = i;
            }
        }

        float desired;
        if (target is { } tgt)
            desired = MathF.Atan2(tgt.Y - Y, tgt.X - X);
        else
        {
            // Idle: sweep the turret toward random bearings.
            _wanderTime -= dt;
            if (_wanderTime <= 0f)
            {
                _wanderAngle = (_rng.NextSingle() * 2f - 1f) * MathF.PI;
                _wanderTime = 2f + _rng.NextSingle() * 4f;
            }
            desired = _wanderAngle;
        }
        var diff = AngleDiff(desired, TurretAngle);
        var max = ArmorOptions.TurretSpeed * dt;
        TurretAngle += Math.Clamp(diff, -max, max);

        var remaining = MathF.Abs(AngleDiff(desired, TurretAngle));
        AimLevel = target is null ? 0f : remaining <= ArmorOptions.AimTolerance ? 1f : Math.Clamp(1f - remaining / MathF.PI, 0f, 0.99f);

        if (target is not null && remaining <= ArmorOptions.AimTolerance && _cooldown <= 0f)
        {
            _cooldown = ArmorOptions.FireInterval;
            FiredThisFrame = HitPlayer = true;
            TargetIndex = targetIndex;
        }
    }

    private static float AxisHeading(float dx, float dy, float fallback)
    {
        if (MathF.Abs(dx) < 0.0001f && MathF.Abs(dy) < 0.0001f)
            return fallback;
        return MathF.Abs(dx) >= MathF.Abs(dy) ? (dx >= 0 ? 0f : MathF.PI) : (dy >= 0 ? MathF.PI / 2f : -MathF.PI / 2f);
    }

    private static float AngleDiff(float a, float b)
    {
        var d = a - b;
        while (d > MathF.PI) d -= 2 * MathF.PI;
        while (d < -MathF.PI) d += 2 * MathF.PI;
        return d;
    }
}

public static class ArmorSystem
{
    /// <summary>Places armor units on random patrol routes away from the player's start (reproducible per seed).</summary>
    public static IReadOnlyList<ArmorUnit> Spawn(TileMap map, int seed, int count, float playerX, float playerY)
    {
        var result = new List<ArmorUnit>();
        if (count <= 0)
            return result;
        var rng = new Random(unchecked(seed * 31 + 0x7A2B1));
        var floors = new List<(int X, int Y)>();
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                if (map.IsFloor(x, y))
                    floors.Add((x, y));
        var far = floors.Where(f => (f.X + 0.5f - playerX) * (f.X + 0.5f - playerX) + (f.Y + 0.5f - playerY) * (f.Y + 0.5f - playerY) >= 144f).ToList();
        var pool = far.Count >= 4 ? far : floors;
        for (var i = 0; i < count && pool.Count > 0; i++)
        {
            var route = EnemySystem.BuildRoute(map, rng, pool, waypointCount: 4);
            if (route.Count > 0)
                result.Add(new ArmorUnit(route, rng.Next(route.Count)));
        }
        return result;
    }
}
