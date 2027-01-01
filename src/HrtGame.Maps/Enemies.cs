namespace HrtGame.Maps;

public enum EnemyState
{
    /// <summary>Walking casually along the patrol route.</summary>
    Unalerted,

    /// <summary>Stopped patrolling; has noticed something and is trying to find the player.</summary>
    Suspicious,

    /// <summary>Has recognised the player and is shooting.</summary>
    Engaging,
}

public enum Difficulty
{
    Easy,
    Normal,
    Hard,
}

/// <summary>All tunable enemy values (tile units, seconds).</summary>
public sealed class EnemyOptions
{
    public float ConeLength { get; set; } = 12f;

    /// <summary>Width of the awareness cone at its far end.</summary>
    public float ConeWidth { get; set; } = 5f;

    /// <summary>Radius of the close-range awareness circle.</summary>
    public float CircleRadius { get; set; } = 2f;

    /// <summary>Seconds of continuous exposure before an enemy recognises the player.</summary>
    public float RecognitionTime { get; set; } = 1.5f;

    /// <summary>How fast awareness drains (per second) once the player is out of sight.</summary>
    public float AwarenessDecay { get; set; } = 3f;

    public float PatrolSpeed { get; set; } = 2f;
    public float SearchSpeed { get; set; } = 3.5f;

    /// <summary>Seconds spent looking around at the last known position before resuming patrol.</summary>
    public float SearchTime { get; set; } = 6f;

    /// <summary>Seconds an engaging enemy keeps shooting after losing sight of the player.</summary>
    public float LoseSightTime { get; set; } = 2f;

    public float TurnSpeed { get; set; } = 4f;

    /// <summary>Seconds between a guard recognising the player and each shot he takes.</summary>
    public float ReactionTime { get; set; } = 1.5f;

    /// <summary>Probability (0..1) that a guard's shot hits the player.</summary>
    public float Accuracy { get; set; } = 0.75f;

    /// <summary>A player shot that hits a wall within this many tiles of a guard makes him return fire.</summary>
    public float ShotReactionRadius { get; set; } = 8f;

    public float RetaliationMinDelay { get; set; } = 0.5f;
    public float RetaliationMaxDelay { get; set; } = 1.5f;

    /// <summary>Probability (0..1) that a guard's return fire hits the player.</summary>
    public float RetaliationAccuracy { get; set; } = 0.25f;

    public int PatrolCount { get; set; } = 1;
    public int EnemiesPerPatrol { get; set; } = 2;

    /// <summary>Minimum distance from the player's start at which patrols are placed.</summary>
    public float MinSpawnDistance { get; set; } = 12f;

    public static EnemyOptions For(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => new EnemyOptions { PatrolCount = 1, EnemiesPerPatrol = 1 },
        Difficulty.Hard => new EnemyOptions { PatrolCount = 2, EnemiesPerPatrol = 3 },
        _ => new EnemyOptions { PatrolCount = 1, EnemiesPerPatrol = 2 },
    };
}

/// <summary>Player movement modes: dynamic (fast, loud) and systematic (slow, stealthy).</summary>
public sealed class PlayerStealthOptions
{
    public float DynamicSpeed { get; set; } = 6f;
    public float StealthSpeed { get; set; } = 3f;
    public float DynamicDetectRadius { get; set; } = 3f;

    /// <summary>Stealth detectability is a fraction of the dynamic radius.</summary>
    public float StealthDetectFactor { get; set; } = 1f / 3f;

    public float DetectRadius(bool stealth) => stealth ? DynamicDetectRadius * StealthDetectFactor : DynamicDetectRadius;

    /// <summary>Multiplier applied to enemy awareness ranges (1 when dynamic).</summary>
    public float DetectScale(bool stealth) => stealth ? StealthDetectFactor : 1f;
}

public static class Pathfinder
{
    /// <summary>4-neighbour BFS over floor tiles. Returns tile-centre waypoints excluding the start tile; empty if unreachable or already there.</summary>
    public static List<(float X, float Y)> FindPath(TileMap map, int sx, int sy, int gx, int gy)
    {
        var result = new List<(float, float)>();
        if (!map.InBounds(sx, sy) || !map.InBounds(gx, gy) || !map.IsFloor(gx, gy) || (sx == gx && sy == gy))
            return result;

        var prev = new int[map.Width * map.Height];
        Array.Fill(prev, -1);
        var start = sy * map.Width + sx;
        prev[start] = start;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        var goal = gy * map.Width + gx;
        var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };

        while (queue.Count > 0 && prev[goal] == -1)
        {
            var cur = queue.Dequeue();
            int cx = cur % map.Width, cy = cur / map.Width;
            foreach (var (dx, dy) in dirs)
            {
                int nx = cx + dx, ny = cy + dy;
                if (!map.InBounds(nx, ny) || !map.IsFloor(nx, ny))
                    continue;
                var n = ny * map.Width + nx;
                if (prev[n] != -1)
                    continue;
                prev[n] = cur;
                queue.Enqueue(n);
            }
        }

        if (prev[goal] == -1)
            return result;
        for (var n = goal; n != start; n = prev[n])
            result.Add((n % map.Width + 0.5f, n / map.Width + 0.5f));
        result.Reverse();
        return result;
    }
}

public sealed class Enemy
{
    private readonly IReadOnlyList<(float X, float Y)> _route;
    private readonly List<(float X, float Y)> _path = new();
    private int _routeIndex;
    private bool _wasSeen;
    private float _lostTimer;
    private float _searchTimer;
    private float _scanPhase;
    private float _reactTimer;
    private float _retaliateIn;
    private readonly Random _rng = new();
    private readonly HashSet<Enemy> _knownBodies = new();

    public IReadOnlyList<(float X, float Y)> Route => _route;
    public bool IsDead { get; private set; }

    /// <summary>True for the update in which this guard fired.</summary>
    public bool FiredThisFrame { get; private set; }

    /// <summary>True for the update in which this guard's shot hit the player.</summary>
    public bool HitPlayer { get; private set; }

    public float X { get; private set; }
    public float Y { get; private set; }
    public float Facing { get; private set; }
    public EnemyState State { get; private set; } = EnemyState.Unalerted;

    /// <summary>0..1 progress towards recognising the player.</summary>
    public float Awareness { get; private set; }

    public bool CanSeePlayer { get; private set; }
    public (float X, float Y) LastKnown { get; private set; }

    public Enemy(IReadOnlyList<(float X, float Y)> route, int startIndex)
    {
        _route = route;
        _routeIndex = route.Count == 0 ? 0 : startIndex % route.Count;
        if (route.Count > 0)
        {
            X = route[_routeIndex].X;
            Y = route[_routeIndex].Y;
            _routeIndex = (_routeIndex + 1) % route.Count;
            Facing = MathF.Atan2(route[_routeIndex].Y - Y, route[_routeIndex].X - X);
        }
    }

    /// <summary>True if (px, py) lies in the awareness cone or close circle (ranges scaled by <paramref name="scale"/>) with a clear line of sight.</summary>
    public bool Detects(TileMap map, float px, float py, EnemyOptions o, float scale)
    {
        var dx = px - X;
        var dy = py - Y;
        var dist = MathF.Sqrt(dx * dx + dy * dy);

        var inCircle = dist <= o.CircleRadius * scale;
        var inCone = false;
        var length = o.ConeLength * scale;
        if (!inCircle && dist <= length && dist > 0.0001f)
        {
            var halfAngle = MathF.Atan2(o.ConeWidth / 2f, o.ConeLength);
            inCone = MathF.Abs(AngleDiff(MathF.Atan2(dy, dx), Facing)) <= halfAngle;
        }

        return (inCircle || inCone) && FogOfWar.HasLineOfSight(map, X, Y, (int)MathF.Floor(px), (int)MathF.Floor(py));
    }

    public void Kill()
    {
        IsDead = true;
        CanSeePlayer = false;
        Awareness = 0f;
    }

    /// <summary>Spawns an unalerted replacement at a random point along this guard's patrol route.</summary>
    public Enemy SpawnReplacement(Random rng) => new(_route, _route.Count == 0 ? 0 : rng.Next(_route.Count));

    /// <summary>An unalerted guard who sees a dead guard becomes alert and heads for the player's position.</summary>
    public void NoticeBodies(TileMap map, IEnumerable<Enemy> enemies, float px, float py, EnemyOptions o)
    {
        if (IsDead || State != EnemyState.Unalerted)
            return;
        foreach (var body in enemies)
        {
            if (!body.IsDead || _knownBodies.Contains(body) || !Detects(map, body.X, body.Y, o, 1f))
                continue;
            _knownBodies.Add(body);
            State = EnemyState.Suspicious;
            LastKnown = (px, py);
            _searchTimer = 0;
            _path.Clear();
            _path.AddRange(Pathfinder.FindPath(map, (int)X, (int)Y, (int)px, (int)py));
            return;
        }
    }

    /// <summary>
    /// Sends the guard towards (px, py), stopping once it is within <paramref name="minDistance"/> tiles,
    /// after which it searches and returns to patrol as usual. Engaged guards already know where the player is.
    /// </summary>
    public void AdvanceToward(TileMap map, float px, float py, float minDistance)
    {
        if (IsDead || State == EnemyState.Engaging)
            return;
        var path = Pathfinder.FindPath(map, (int)X, (int)Y, (int)px, (int)py);
        var keep = path.TakeWhile(p => (p.X - px) * (p.X - px) + (p.Y - py) * (p.Y - py) >= minDistance * minDistance).ToList();
        if (keep.Count == 0)
            return;
        State = EnemyState.Suspicious;
        LastKnown = (px, py);
        _searchTimer = 0;
        _path.Clear();
        _path.AddRange(keep);
    }

    /// <summary>A player shot struck a wall at (ix, iy). A guard close enough turns alert and returns fire after a random delay.</summary>
    public void ReactToShot(float ix, float iy, float px, float py, EnemyOptions o)
    {
        if (IsDead || State == EnemyState.Engaging || _retaliateIn > 0f)
            return;
        var dx = ix - X;
        var dy = iy - Y;
        if (dx * dx + dy * dy > o.ShotReactionRadius * o.ShotReactionRadius)
            return;
        _retaliateIn = o.RetaliationMinDelay + (float)_rng.NextDouble() * (o.RetaliationMaxDelay - o.RetaliationMinDelay);
        if (State == EnemyState.Unalerted)
            State = EnemyState.Suspicious;
        LastKnown = (px, py);
        Facing = MathF.Atan2(py - Y, px - X);
    }

    public void Update(TileMap map, float px, float py, float scale, EnemyOptions o, float dt)
    {
        FiredThisFrame = HitPlayer = false;
        if (IsDead)
            return;

        if (_retaliateIn > 0f)
        {
            _retaliateIn -= dt;
            if (_retaliateIn <= 0f)
            {
                _retaliateIn = 0f;
                FiredThisFrame = true;
                HitPlayer = Detects(map, px, py, o, 1f) && _rng.NextDouble() < o.RetaliationAccuracy;
            }
        }

        var seen = Detects(map, px, py, o, scale);
        CanSeePlayer = seen;

        if (seen)
        {
            LastKnown = (px, py);
            _lostTimer = 0;
            _searchTimer = 0;
            Awareness = MathF.Min(1f, Awareness + dt / o.RecognitionTime);
            if (State == EnemyState.Unalerted)
                State = EnemyState.Suspicious;
            if (Awareness >= 1f && State != EnemyState.Engaging)
            {
                State = EnemyState.Engaging;
                _reactTimer = 0;
            }
        }
        else
        {
            _lostTimer += dt;
            if (State != EnemyState.Engaging)
                Awareness = MathF.Max(0f, Awareness - o.AwarenessDecay * dt);
        }

        switch (State)
        {
            case EnemyState.Unalerted:
                Patrol(o, dt);
                break;
            case EnemyState.Suspicious:
                if (seen)
                    TurnTowards(px, py, o, dt);
                else
                {
                    if (_wasSeen)
                        _path.AddRange(Pathfinder.FindPath(map, (int)X, (int)Y, (int)LastKnown.X, (int)LastKnown.Y));
                    Search(map, o, dt);
                }
                break;
            case EnemyState.Engaging:
                if (seen)
                {
                    TurnTowards(px, py, o, dt);
                    _reactTimer += dt;
                    if (_reactTimer >= o.ReactionTime)
                    {
                        _reactTimer = 0;
                        FiredThisFrame = true;
                        HitPlayer = _rng.NextDouble() < o.Accuracy;
                    }
                }
                else if (_lostTimer >= o.LoseSightTime)
                {
                    _reactTimer = 0;
                    State = EnemyState.Suspicious;
                    Awareness = 0f;
                    _path.Clear();
                    _path.AddRange(Pathfinder.FindPath(map, (int)X, (int)Y, (int)LastKnown.X, (int)LastKnown.Y));
                }
                break;
        }

        _wasSeen = seen;
    }

    private void Patrol(EnemyOptions o, float dt)
    {
        if (_path.Count > 0)
        {
            Follow(_path, o.PatrolSpeed, o, dt);
            return;
        }
        if (_route.Count == 0)
            return;
        var target = _route[_routeIndex];
        if (MoveToward(target, o.PatrolSpeed, o, dt))
            _routeIndex = (_routeIndex + 1) % _route.Count;
    }

    private void Search(TileMap map, EnemyOptions o, float dt)
    {
        if (_path.Count > 0)
        {
            Follow(_path, o.SearchSpeed, o, dt);
            return;
        }

        // Look around at the last known position, then head back to the patrol.
        _searchTimer += dt;
        _scanPhase += dt * 2f;
        Facing += MathF.Cos(_scanPhase) * 1.5f * dt;
        if (_searchTimer >= o.SearchTime)
        {
            State = EnemyState.Unalerted;
            Awareness = 0f;
            _searchTimer = 0;
            if (_route.Count > 0)
            {
                _routeIndex = NearestRouteIndex();
                var t = _route[_routeIndex];
                _path.AddRange(Pathfinder.FindPath(map, (int)X, (int)Y, (int)t.X, (int)t.Y));
            }
        }
    }

    private int NearestRouteIndex()
    {
        var best = 0;
        var bestD = float.MaxValue;
        for (var i = 0; i < _route.Count; i++)
        {
            var dx = _route[i].X - X;
            var dy = _route[i].Y - Y;
            var d = dx * dx + dy * dy;
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }
        return best;
    }

    private void Follow(List<(float X, float Y)> path, float speed, EnemyOptions o, float dt)
    {
        if (MoveToward(path[0], speed, o, dt))
            path.RemoveAt(0);
    }

    /// <summary>Moves towards the target; returns true on arrival.</summary>
    private bool MoveToward((float X, float Y) target, float speed, EnemyOptions o, float dt)
    {
        var dx = target.X - X;
        var dy = target.Y - Y;
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        var step = speed * dt;
        if (dist <= step)
        {
            X = target.X;
            Y = target.Y;
            return true;
        }
        X += dx / dist * step;
        Y += dy / dist * step;
        TurnTowards(target.X, target.Y, o, dt);
        return false;
    }

    private void TurnTowards(float tx, float ty, EnemyOptions o, float dt)
    {
        var diff = AngleDiff(MathF.Atan2(ty - Y, tx - X), Facing);
        var max = o.TurnSpeed * dt;
        Facing += Math.Clamp(diff, -max, max);
    }

    private static float AngleDiff(float a, float b)
    {
        var d = a - b;
        while (d > MathF.PI) d -= 2 * MathF.PI;
        while (d < -MathF.PI) d += 2 * MathF.PI;
        return d;
    }
}

public static class EnemySystem
{
    /// <summary>
    /// Builds patrols at random places (reproducible per seed), away from the player's start.
    /// Each patrol is a closed circuit through several random waypoints, walked by all its enemies at spaced offsets.
    /// </summary>
    public static IReadOnlyList<Enemy> Spawn(TileMap map, int seed, EnemyOptions o, float playerX, float playerY, int extraEnemies = 0)
    {
        var rng = new Random(unchecked(seed * 17 + 0x3E4E3));
        var floors = new List<(int X, int Y)>();
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                if (map.IsFloor(x, y))
                    floors.Add((x, y));

        // Randomise the safe distance (12..20 tiles by default) so patrols aren't always equally far away.
        var minDistance = o.MinSpawnDistance * (1f + (float)rng.NextDouble() * 0.65f);
        var far = floors.Where(f => Dist(f.X + 0.5f, f.Y + 0.5f, playerX, playerY) >= minDistance).ToList();
        var pool = far.Count >= 4 ? far : floors;

        var routes = new List<List<(float X, float Y)>>();
        for (var p = 0; p < o.PatrolCount && pool.Count > 0; p++)
        {
            var route = BuildRoute(map, rng, pool, waypointCount: 5);
            if (route.Count > 0)
                routes.Add(route);
        }

        // Extra enemies are shared out round-robin across the patrols.
        var counts = routes.Select(_ => o.EnemiesPerPatrol).ToArray();
        for (var i = 0; i < extraEnemies && routes.Count > 0; i++)
            counts[i % routes.Count]++;

        var enemies = new List<Enemy>();
        for (var p = 0; p < routes.Count; p++)
            for (var i = 0; i < counts[p]; i++)
                enemies.Add(new Enemy(routes[p], i * routes[p].Count / counts[p]));
        return enemies;
    }

    internal static List<(float X, float Y)> BuildRoute(TileMap map, Random rng, List<(int X, int Y)> pool, int waypointCount)
    {
        var waypoints = new List<(int X, int Y)> { pool[rng.Next(pool.Count)] };
        for (var i = 1; i < waypointCount; i++)
        {
            // Greedily pick, among a few random candidates, the one farthest from the previous waypoint so the loop spreads out.
            var prev = waypoints[^1];
            var best = pool[rng.Next(pool.Count)];
            for (var k = 0; k < 6; k++)
            {
                var c = pool[rng.Next(pool.Count)];
                if (Dist(c.X, c.Y, prev.X, prev.Y) > Dist(best.X, best.Y, prev.X, prev.Y)
                    && Dist(c.X, c.Y, prev.X, prev.Y) < 25)
                    best = c;
            }
            waypoints.Add(best);
        }

        var route = new List<(float X, float Y)>();
        for (var i = 0; i < waypoints.Count; i++)
        {
            var a = waypoints[i];
            var b = waypoints[(i + 1) % waypoints.Count];
            route.AddRange(Pathfinder.FindPath(map, a.X, a.Y, b.X, b.Y));
        }
        if (route.Count == 0)
            route.Add((waypoints[0].X + 0.5f, waypoints[0].Y + 0.5f));
        return route;
    }

    private static float Dist(float ax, float ay, float bx, float by)
    {
        var dx = ax - bx;
        var dy = ay - by;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
