using System.Drawing;
using System.Numerics;
using Chroma;
using Chroma.ContentManagement;
using Chroma.Graphics;
using Chroma.Input;
using HrtGame.Maps;
using Color = Chroma.Graphics.Color;

namespace HrtGame;

internal class GameCore : Game
{
    private const int TileSize = 24;
    private const float PlayerSpeed = 6f; // tiles per second

    private static readonly Color FloorColor = new(214, 208, 190);
    private static readonly Color WallColor = new(70, 76, 90);
    private static readonly Color DimFloorColor = new(84, 82, 76);
    private static readonly Color DimWallColor = new(28, 30, 36);
    private static readonly Color PlayerColor = new(52, 120, 220);
    private static readonly Color FacingColor = new(220, 40, 40);

    private const int HostageCount = HostageSystem.DefaultHostageCount;
    private const float ProximityRadius = HostageSystem.DefaultProximityRadius;
    private const float CompassRadius = 40f;

    private static readonly Color HostageColor = new(30, 200, 70);
    private static readonly Color ExitColor = new(40, 110, 255);
    private static readonly Color CapturedColor = new(235, 40, 40);
    private bool _showHostages;
    private int _round = 1;
    private int _wins;
    private int _losses;
    private LevelExit _exit;
    private static readonly Color HudBackColor = new(0, 0, 0, 160);
    private static readonly Color HudOffColor = new(70, 70, 70);
    private static readonly Color HudLitColor = new(40, 220, 80);

    private static readonly Color EnemyColor = new(128, 0, 32);
    private static readonly Color ConeFill = new(220, 40, 40, 50);
    private static readonly Color ConeEdge = new(255, 90, 90, 160);
    private static readonly Color CircleEdge = new(255, 160, 40, 160);
    private static readonly Color NoiseEdge = new(80, 160, 255, 160);
    private static readonly Color AlertColor = new(255, 220, 0);

    private readonly PlayerStealthOptions _stealthOptions = new();
    private EnemyOptions _enemyOptions = EnemyOptions.For(Difficulty.Normal);
    private Difficulty _difficulty = Difficulty.Normal;
    private IReadOnlyList<Enemy> _enemies = Array.Empty<Enemy>();
    private bool _showAwareness = true;
    private bool _showDashboard = true;
    private bool _revealEnemies;
    private bool _stealth;

    private IReadOnlyList<Hostage> _hostages = Array.Empty<Hostage>();
    private readonly Random _seedSource = new();
    private readonly MazeOptions _options;
    private readonly float _visionRadius;
    private TileMap _map = null!;
    private Player _player = null!;
    private FogOfWar _fog = null!;
    private int _seed;
    private int? _nextSeed;

    public GameCore(int? seed, MazeOptions options, float visionRadius)
    {
        _nextSeed = seed;
        _options = options;
        _visionRadius = visionRadius;
    }

    protected override void Initialize(IContentProvider content)
    {
        Window.Mode.SetWindowed(1280, 800, true);
        Regenerate();
    }

    protected override void KeyPressed(KeyEventArgs e)
    {
        if (e.KeyCode == KeyCode.F11)
        {
            if (Window.IsBorderlessFullScreen)
                Window.Mode.SetWindowed(960, 640, true);
            else
                Window.Mode.SetBorderlessFullScreen();
        }
        else if (e.KeyCode == KeyCode.Space || e.KeyCode == KeyCode.R)
            Regenerate();
        else if (e.KeyCode == KeyCode.F1)
            _showAwareness = !_showAwareness;
        else if (e.KeyCode == KeyCode.F2)
            _showDashboard = !_showDashboard;
        else if (e.KeyCode == KeyCode.F4)
            _revealEnemies = !_revealEnemies;
        else if (e.KeyCode == KeyCode.F5)
            _showHostages = !_showHostages;
        else if (e.KeyCode == KeyCode.F3)
        {
            _difficulty = (Difficulty)(((int)_difficulty + 1) % 3);
            _enemyOptions = EnemyOptions.For(_difficulty);
            Regenerate();
        }
        else if (e.KeyCode == KeyCode.Escape)
            Quit();
    }

    protected override void Update(float delta)
    {
        _stealth = Keyboard.IsKeyDown(KeyCode.LeftShift) || Keyboard.IsKeyDown(KeyCode.RightShift);
        var speed = _stealth ? _stealthOptions.StealthSpeed : _stealthOptions.DynamicSpeed;
        float dx = 0, dy = 0;
        if (Keyboard.IsKeyDown(KeyCode.W)) dy -= 1;
        if (Keyboard.IsKeyDown(KeyCode.S)) dy += 1;
        if (Keyboard.IsKeyDown(KeyCode.A)) dx -= 1;
        if (Keyboard.IsKeyDown(KeyCode.D)) dx += 1;

        if (dx != 0 || dy != 0)
        {
            var len = MathF.Sqrt(dx * dx + dy * dy);
            var step = speed * delta / len;
            // Split large steps so a slow frame cannot tunnel through a wall.
            var steps = Math.Max(1, (int)MathF.Ceiling(step / 0.25f));
            for (var i = 0; i < steps; i++)
                _player.Move(_map, dx * step / steps, dy * step / steps);
        }

        var mouse = Mouse.GetPosition();
        var cam = CameraOffset();
        _player.AimAt((mouse.X + cam.X) / TileSize, (mouse.Y + cam.Y) / TileSize);
        _fog.Update(_player.X, _player.Y);

        foreach (var h in _hostages)
        {
            h.TryRescue(_player.X, _player.Y);
            if (h.IsFollowing)
            {
                if (AllRescued && _exit.Contains(_player.X, _player.Y))
                    h.Rush(_player.X, _player.Y, _exit.CentreX, _exit.CentreY, delta);
                else
                    h.Follow(_player.X, _player.Y, delta);
            }
            else
                h.UpdateAutonomous(_map, _enemies, _enemyOptions, _stealthOptions, _exit, delta);
        }
        if (_hostages.Any(h => h.ReachedExit))
        {
            _losses++;
            Regenerate();
            return;
        }
        if (AllRescued && _hostages.All(h => _exit.Contains(h.X, h.Y)))
        {
            _wins++;
            _round++;
            Regenerate();
            return;
        }

        var scale = _stealthOptions.DetectScale(_stealth);
        foreach (var enemy in _enemies)
            enemy.Update(_map, _player.X, _player.Y, scale, _enemyOptions, delta);
    }

    protected override void Draw(RenderContext context)
    {
        context.Clear(0, 0, 0, 255);

        var cam = CameraOffset();
        var vw = Window.Size.Width;
        var vh = Window.Size.Height;

        // Only draw tiles intersecting the viewport.
        var x0 = Math.Max(0, (int)MathF.Floor(cam.X / TileSize));
        var y0 = Math.Max(0, (int)MathF.Floor(cam.Y / TileSize));
        var x1 = Math.Min(_map.Width - 1, (int)MathF.Floor((cam.X + vw) / TileSize));
        var y1 = Math.Min(_map.Height - 1, (int)MathF.Floor((cam.Y + vh) / TileSize));

        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            if (!_fog.IsExplored(x, y))
                continue;
            var lit = _fog.IsVisible(x, y);
            var color = _map.IsFloor(x, y)
                ? (lit ? FloorColor : DimFloorColor)
                : (lit ? WallColor : DimWallColor);
            context.Rectangle(ShapeMode.Fill, x * TileSize - cam.X, y * TileSize - cam.Y, TileSize, TileSize, color);
        }

        // Like hostages, the exit is only drawn while it is in the player's line of sight.
        if (_fog.IsVisible(_exit.X, _exit.Y))
            context.Rectangle(ShapeMode.Fill, _exit.X * TileSize - cam.X, _exit.Y * TileSize - cam.Y, TileSize, TileSize, ExitColor);

        var px = _player.X * TileSize - cam.X;
        var py = _player.Y * TileSize - cam.Y;
        var radius = _player.Radius * TileSize;
        var dir = new Vector2(MathF.Cos(_player.Facing), MathF.Sin(_player.Facing));
        context.Circle(ShapeMode.Fill, px, py, radius, PlayerColor);
        context.Circle(ShapeMode.Fill, px + dir.X * radius * 0.65f, py + dir.Y * radius * 0.65f, radius * 0.3f, FacingColor);

        foreach (var h in _hostages)
        {
            if (!h.IsFollowing && !_showHostages && !_fog.IsVisible((int)h.X, (int)h.Y))
                continue;
            context.Circle(ShapeMode.Fill, h.X * TileSize - cam.X, h.Y * TileSize - cam.Y, TileSize * 0.3f, h.IsCaptured ? CapturedColor : HostageColor);
        }

        DrawEnemies(context, cam);
        DrawCompass(context, vw, vh);
        DrawAwarenessBar(context, vw, vh);
        DrawCounters(context, vh);
        if (_showDashboard)
            DrawDashboard(context, vw);

        Window.Title = $"HRT - seed {_seed}, {_map.Width}x{_map.Height} tiles (WASD move, Shift stealth, F1 awareness, F2 dashboard, F3 difficulty, F4 reveal enemies, F5 show hostage, mouse aim, Space/R new map, Esc quit)";
    }

    /// <summary>Screen-space compass at bottom centre: four arc quadrants plus a centre proximity light.</summary>
    private void DrawCompass(RenderContext context, int vw, int vh)
    {
        var state = _hostages.Any(h => !h.IsFollowing && !h.IsCaptured)
            ? HostageSystem.Evaluate(_player.X, _player.Y, _hostages, ProximityRadius)
            : ExitCompass();
        var litColor = _hostages.Any(h => !h.IsFollowing && !h.IsCaptured) ? HudLitColor : HasCapturedHostage ? CapturedColor : ExitColor;
        float cx = vw / 2f, cy = vh - CompassRadius - 20;

        context.Circle(ShapeMode.Fill, cx, cy, CompassRadius + 6, HudBackColor);

        // Screen angles (clockwise from +X): east 0, south 90, west 180, north 270.
        var quadrants = new[]
        {
            (CompassDirection.East, 0f), (CompassDirection.South, MathF.PI / 2),
            (CompassDirection.West, MathF.PI), (CompassDirection.North, 3 * MathF.PI / 2),
        };
        const int dots = 9;
        foreach (var (dir, centre) in quadrants)
        {
            var color = state.Direction == dir ? litColor : HudOffColor;
            for (var i = 0; i < dots; i++)
            {
                // Spans 70 degrees of each 90 degree quadrant, leaving a gap between arcs.
                var a = centre + (i / (dots - 1f) - 0.5f) * (70f * MathF.PI / 180f);
                context.Circle(ShapeMode.Fill, cx + MathF.Cos(a) * CompassRadius, cy + MathF.Sin(a) * CompassRadius, 5, color);
            }
        }

        DrawHostileIndicator(context, cx, cy);

        context.Circle(ShapeMode.Fill, cx, cy, CompassRadius * 0.4f, state.InRange ? litColor : HudOffColor);
    }

    /// <summary>Middle ring of the compass: lights the quadrant of the nearest enemy, yellow (far) to red (close).</summary>
    private void DrawHostileIndicator(RenderContext context, float cx, float cy)
    {
        const float maxRange = 12f; // tiles; enemies farther than this aren't detected, at this distance the indicator is yellow
        Enemy? nearest = null;
        var best = float.MaxValue;
        foreach (var e in _enemies)
        {
            var d = (e.X - _player.X) * (e.X - _player.X) + (e.Y - _player.Y) * (e.Y - _player.Y);
            if (d < best) { best = d; nearest = e; }
        }

        var detected = nearest is not null && best <= maxRange * maxRange;
        var direction = !detected || nearest is null ? (CompassDirection?)null : HostageSystem.QuadrantFor(nearest.X - _player.X, nearest.Y - _player.Y);
        var t = Math.Clamp(MathF.Sqrt(best) / maxRange, 0f, 1f);
        var hostileColor = new Color(255, (int)(220 * t), 0);

        var quadrants = new[]
        {
            (CompassDirection.East, 0f), (CompassDirection.South, MathF.PI / 2),
            (CompassDirection.West, MathF.PI), (CompassDirection.North, 3 * MathF.PI / 2),
        };
        const int dots = 7;
        foreach (var (dir, centre) in quadrants)
        {
            var color = direction == dir ? hostileColor : HudOffColor;
            for (var i = 0; i < dots; i++)
            {
                var a = centre + (i / (dots - 1f) - 0.5f) * (70f * MathF.PI / 180f);
                context.Circle(ShapeMode.Fill, cx + MathF.Cos(a) * CompassRadius * 0.7f, cy + MathF.Sin(a) * CompassRadius * 0.7f, 3, color);
            }
        }
    }

    private CompassState ExitCompass()
    {
        var dx = _exit.CentreX - _player.X;
        var dy = _exit.CentreY - _player.Y;
        return new CompassState(HostageSystem.QuadrantFor(dx, dy), dx * dx + dy * dy <= ProximityRadius * ProximityRadius);
    }

    private void DrawEnemies(RenderContext context, Vector2 cam)
    {
        var scale = _stealthOptions.DetectScale(_stealth);
        foreach (var e in _enemies)
        {
            var ex = e.X * TileSize - cam.X;
            var ey = e.Y * TileSize - cam.Y;

            var enemyVisible = _revealEnemies || _fog.IsVisible((int)e.X, (int)e.Y);

            if (_showAwareness && enemyVisible)
            {
                var len = _enemyOptions.ConeLength * scale * TileSize;
                var half = MathF.Atan2(_enemyOptions.ConeWidth / 2f, _enemyOptions.ConeLength);
                const int segs = 6;
                for (var i = 0; i < segs; i++)
                {
                    var a0 = e.Facing - half + 2 * half * i / segs;
                    var a1 = e.Facing - half + 2 * half * (i + 1) / segs;
                    context.Triangle(ShapeMode.Fill, ex, ey,
                        ex + MathF.Cos(a0) * len, ey + MathF.Sin(a0) * len,
                        ex + MathF.Cos(a1) * len, ey + MathF.Sin(a1) * len, ConeFill);
                }
                var l = e.Facing - half;
                var r = e.Facing + half;
                context.Line(ex, ey, ex + MathF.Cos(l) * len, ey + MathF.Sin(l) * len, ConeEdge);
                context.Line(ex, ey, ex + MathF.Cos(r) * len, ey + MathF.Sin(r) * len, ConeEdge);
                context.Line(ex + MathF.Cos(l) * len, ey + MathF.Sin(l) * len, ex + MathF.Cos(r) * len, ey + MathF.Sin(r) * len, ConeEdge);
                DrawRing(context, ex, ey, _enemyOptions.CircleRadius * scale * TileSize, CircleEdge);
            }

            if (!enemyVisible)
                continue;

            var radius = _player.Radius * TileSize;
            var dir = new Vector2(MathF.Cos(e.Facing), MathF.Sin(e.Facing));
            context.Circle(ShapeMode.Fill, ex, ey, radius, EnemyColor);
            context.Circle(ShapeMode.Fill, ex + dir.X * radius * 0.65f, ey + dir.Y * radius * 0.65f, radius * 0.3f, FacingColor);

            if (e.State == EnemyState.Suspicious)
                DrawExclamation(context, ex, ey - radius - 16);
            else if (e.State == EnemyState.Engaging)
            {
                DrawExclamation(context, ex, ey - radius - 16);
                context.Line(ex, ey, _player.X * TileSize - cam.X, _player.Y * TileSize - cam.Y, FacingColor);
            }
        }

        if (_showAwareness)
            DrawRing(context, _player.X * TileSize - cam.X, _player.Y * TileSize - cam.Y,
                _stealthOptions.DetectRadius(_stealth) * TileSize, NoiseEdge);
    }

    private static void DrawRing(RenderContext context, float cx, float cy, float r, Color color)
    {
        const int segs = 48;
        for (var i = 0; i < segs; i++)
        {
            var a0 = i * 2 * MathF.PI / segs;
            var a1 = (i + 1) * 2 * MathF.PI / segs;
            context.Line(cx + MathF.Cos(a0) * r, cy + MathF.Sin(a0) * r, cx + MathF.Cos(a1) * r, cy + MathF.Sin(a1) * r, color);
        }
    }

    private static void DrawExclamation(RenderContext context, float x, float y)
    {
        context.Rectangle(ShapeMode.Fill, x - 2, y - 8, 4, 10, AlertColor);
        context.Rectangle(ShapeMode.Fill, x - 2, y + 4, 4, 4, AlertColor);
    }

    /// <summary>Debug warning bar above the compass: fills as the most-aware enemy closes in on recognising the player.</summary>
    private void DrawAwarenessBar(RenderContext context, int vw, int vh)
    {
        var level = _enemies.Count == 0 ? 0f : _enemies.Max(e => e.Awareness);
        const float w = 240, h = 10;
        var x = (vw - w) / 2f;
        var y = vh - CompassRadius * 2 - 50;
        context.Rectangle(ShapeMode.Fill, x - 2, y - 2, w + 4, h + 4, HudBackColor);
        if (level > 0)
            context.Rectangle(ShapeMode.Fill, x, y, w * level, h, level >= 1f ? FacingColor : AlertColor);
    }

    private void DrawDashboard(RenderContext context, int vw)
    {
        var o = _enemyOptions;
        var p = _stealthOptions;
        var lines = new[]
        {
            "DEBUG (F1 awareness, F2 hide, F3 difficulty, F4 reveal, F5 hostage)",
            $"Difficulty: {_difficulty}  reveal enemies: {(_revealEnemies ? "ON" : "off")}  show hostage: {(_showHostages ? "ON" : "off")}",
            $"Patrols: {o.PatrolCount}  per patrol: {o.EnemiesPerPatrol}",
            $"Cone: {o.ConeLength} long, {o.ConeWidth} wide",
            $"Close circle: {o.CircleRadius}",
            $"Recognition: {o.RecognitionTime}s",
            $"Search: {o.SearchTime}s  lose sight: {o.LoseSightTime}s",
            $"Patrol/search speed: {o.PatrolSpeed}/{o.SearchSpeed}",
            $"Player mode: {(_stealth ? "SYSTEMATIC (stealth)" : "DYNAMIC (loud)")}",
            $"Move speed: {(_stealth ? p.StealthSpeed : p.DynamicSpeed)}",
            $"Detect radius: {p.DetectRadius(_stealth):0.##} (x{p.DetectScale(_stealth):0.##})",
            $"Enemies: {_enemies.Count}  unalerted {_enemies.Count(e => e.State == EnemyState.Unalerted)}, "
                + $"suspicious {_enemies.Count(e => e.State == EnemyState.Suspicious)}, "
                + $"engaging {_enemies.Count(e => e.State == EnemyState.Engaging)}",
        };
        var width = 330;
        var x = vw - width - 10;
        context.Rectangle(ShapeMode.Fill, x - 6, 4, width + 12, lines.Length * 18 + 10, new Color(40, 40, 60));
        for (var i = 0; i < lines.Length; i++)
            context.DrawString(lines[i], x, 8 + i * 18, Color.White);
    }

    /// <summary>Top-left of the viewport in world pixels: follows the player, clamped to the map; centred if the map is smaller than the window.</summary>
    private Vector2 CameraOffset()
    {
        return new Vector2(
            Axis(_player.X * TileSize, _map.Width * TileSize, Window.Size.Width),
            Axis(_player.Y * TileSize, _map.Height * TileSize, Window.Size.Height));

        static float Axis(float target, float worldSize, float viewSize)
        {
            if (worldSize <= viewSize)
                return -(viewSize - worldSize) / 2f;
            return Math.Clamp(target - viewSize / 2f, 0, worldSize - viewSize);
        }
    }

    private bool AllRescued => _hostages.Count > 0 && _hostages.All(h => h.IsFollowing);
    private bool HasCapturedHostage => _hostages.Any(h => h.IsCaptured);

    private int HostageTotal => HostageCount + _round - 1;
    private int ExtraEnemies => (_round - 1) / 2;

    private void DrawCounters(RenderContext context, int vh)
    {
        var found = _hostages.Count(h => h.IsFollowing);
        var lines = new[]
        {
            $"Hostages: {found}/{_hostages.Count}",
            $"Guards: {_enemies.Count}",
        };
        context.Rectangle(ShapeMode.Fill, 6, vh - 54, 150, 48, HudBackColor);
        for (var i = 0; i < lines.Length; i++)
            context.DrawString(lines[i], 12, vh - 48 + i * 20, Color.White);

        var score = new[] { $"Wins: {_wins}", $"Losses: {_losses}" };
        var sx = Window.Size.Width - 156;
        context.Rectangle(ShapeMode.Fill, sx, vh - 54, 150, 48, HudBackColor);
        for (var i = 0; i < score.Length; i++)
            context.DrawString(score[i], sx + 6, vh - 48 + i * 20, Color.White);
    }

    private void Regenerate()
    {
        _seed = _nextSeed ?? _seedSource.Next();
        _nextSeed = null;
        _map = MazeGenerator.Generate(_seed, _options);
        _player = Player.SpawnRandom(_map, _seed);
        _exit = LevelExit.Place(_map, _seed, (int)_player.X, (int)_player.Y);
        _hostages = HostageSystem.Place(_map, _seed, HostageTotal, (int)_player.X, (int)_player.Y);
        _enemies = EnemySystem.Spawn(_map, _seed, _enemyOptions, _player.X, _player.Y, ExtraEnemies);
        _fog = new FogOfWar(_map, _visionRadius);
        _fog.Update(_player.X, _player.Y);
    }
}
