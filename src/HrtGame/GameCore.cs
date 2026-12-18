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

    private static readonly Color HostageColor = new(240, 190, 40);
    private static readonly Color HudBackColor = new(0, 0, 0, 160);
    private static readonly Color HudOffColor = new(70, 70, 70);
    private static readonly Color HudLitColor = new(40, 220, 80);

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
        Window.Mode.SetBorderlessFullScreen();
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
        else if (e.KeyCode == KeyCode.Escape)
            Quit();
    }

    protected override void Update(float delta)
    {
        float dx = 0, dy = 0;
        if (Keyboard.IsKeyDown(KeyCode.W)) dy -= 1;
        if (Keyboard.IsKeyDown(KeyCode.S)) dy += 1;
        if (Keyboard.IsKeyDown(KeyCode.A)) dx -= 1;
        if (Keyboard.IsKeyDown(KeyCode.D)) dx += 1;

        if (dx != 0 || dy != 0)
        {
            var len = MathF.Sqrt(dx * dx + dy * dy);
            var step = PlayerSpeed * delta / len;
            // Split large steps so a slow frame cannot tunnel through a wall.
            var steps = Math.Max(1, (int)MathF.Ceiling(step / 0.25f));
            for (var i = 0; i < steps; i++)
                _player.Move(_map, dx * step / steps, dy * step / steps);
        }

        var mouse = Mouse.GetPosition();
        var cam = CameraOffset();
        _player.AimAt((mouse.X + cam.X) / TileSize, (mouse.Y + cam.Y) / TileSize);
        _fog.Update(_player.X, _player.Y);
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

        var px = _player.X * TileSize - cam.X;
        var py = _player.Y * TileSize - cam.Y;
        var radius = _player.Radius * TileSize;
        var dir = new Vector2(MathF.Cos(_player.Facing), MathF.Sin(_player.Facing));
        context.Circle(ShapeMode.Fill, px, py, radius, PlayerColor);
        context.Circle(ShapeMode.Fill, px + dir.X * radius * 0.65f, py + dir.Y * radius * 0.65f, radius * 0.3f, FacingColor);

        foreach (var h in _hostages)
        {
            if (!_fog.IsVisible((int)h.X, (int)h.Y))
                continue;
            context.Circle(ShapeMode.Fill, h.X * TileSize - cam.X, h.Y * TileSize - cam.Y, TileSize * 0.3f, HostageColor);
        }

        DrawCompass(context, vw, vh);

        Window.Title = $"HRT - seed {_seed}, {_map.Width}x{_map.Height} tiles (WASD move, mouse aim, Space/R new map, Esc quit)";
    }

    /// <summary>Screen-space compass at bottom centre: four arc quadrants plus a centre proximity light.</summary>
    private void DrawCompass(RenderContext context, int vw, int vh)
    {
        var state = HostageSystem.Evaluate(_player.X, _player.Y, _hostages, ProximityRadius);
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
            var color = state.Direction == dir ? HudLitColor : HudOffColor;
            for (var i = 0; i < dots; i++)
            {
                // Spans 70 degrees of each 90 degree quadrant, leaving a gap between arcs.
                var a = centre + (i / (dots - 1f) - 0.5f) * (70f * MathF.PI / 180f);
                context.Circle(ShapeMode.Fill, cx + MathF.Cos(a) * CompassRadius, cy + MathF.Sin(a) * CompassRadius, 5, color);
            }
        }

        context.Circle(ShapeMode.Fill, cx, cy, CompassRadius * 0.4f, state.InRange ? HudLitColor : HudOffColor);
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

    private void Regenerate()
    {
        _seed = _nextSeed ?? _seedSource.Next();
        _nextSeed = null;
        _map = MazeGenerator.Generate(_seed, _options);
        _player = Player.SpawnOn(_map);
        _hostages = HostageSystem.Place(_map, _seed, HostageCount, (int)_player.X, (int)_player.Y);
        _fog = new FogOfWar(_map, _visionRadius);
        _fog.Update(_player.X, _player.Y);
    }
}
