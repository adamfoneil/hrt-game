using HrtGame.Maps;

namespace HrtGame.Sim;

/// <summary>The one movement rule, shared by the authoritative simulation and the client's prediction so they cannot drift apart.</summary>
public static class PlayerMovement
{
    public static void Apply(Player body, TileMap map, PlayerStealthOptions options, float moveX, float moveY, bool stealth, float delta,
        IReadOnlyList<(float X, float Y)>? hostages = null)
    {
        if (moveX == 0 && moveY == 0)
            return;
        var speed = stealth ? options.StealthSpeed : options.DynamicSpeed;
        var len = MathF.Sqrt(moveX * moveX + moveY * moveY);
        var step = speed * delta / len;
        // Split large steps so a slow tick cannot tunnel through a wall.
        var steps = Math.Max(1, (int)MathF.Ceiling(step / 0.25f));
        for (var i = 0; i < steps; i++)
            body.Move(map, moveX * step / steps, moveY * step / steps, hostages);
    }
}

/// <summary>
/// Client-side prediction of the local player's movement. Inputs are applied immediately and remembered by sequence number;
/// when a snapshot arrives, the host's position is taken as truth and the not-yet-acknowledged inputs are replayed on top of it.
/// Any difference is blended away instead of snapping.
/// </summary>
public sealed class MovementPredictor
{
    private const int MaxPending = 240;
    private const float SnapDistance = 3f;
    private const float CorrectionRate = 10f;

    private readonly PlayerStealthOptions _options;
    private readonly List<(uint Seq, float MoveX, float MoveY, bool Stealth)> _pending = new();
    private TileMap? _map;
    private Player _body = new(0, 0);
    private uint _nextSeq = 1;
    private float _prevX, _prevY;
    private float _errX, _errY;

    public MovementPredictor(PlayerStealthOptions options) => _options = options;

    public bool Active => _map is not null;
    public float X => _body.X;
    public float Y => _body.Y;
    public int PendingCount => _pending.Count;

    /// <summary>Starts over at the host's position, e.g. on a new level.</summary>
    public void Reset(TileMap map, float x, float y)
    {
        _map = map;
        _body = new Player(x, y);
        _pending.Clear();
        _prevX = x;
        _prevY = y;
        _errX = _errY = 0;
    }

    public void Clear() => _map = null;

    /// <summary>Applies one tick of input locally and returns the sequence number to send with it.</summary>
    public uint Record(PlayerInput input, IReadOnlyList<(float X, float Y)>? hostages = null)
    {
        var seq = _nextSeq++;
        _prevX = X;
        _prevY = Y;
        PlayerMovement.Apply(_body, _map!, _options, input.MoveX, input.MoveY, input.Stealth, GameSimulation.TickSeconds, hostages);
        _pending.Add((seq, input.MoveX, input.MoveY, input.Stealth));
        if (_pending.Count > MaxPending)
            _pending.RemoveAt(0);
        return seq;
    }

    /// <summary>Rebases on the host's position after it applied inputs up to <paramref name="ackSeq"/>.</summary>
    public void Reconcile(float serverX, float serverY, uint ackSeq, IReadOnlyList<(float X, float Y)>? hostages = null)
    {
        var oldX = X;
        var oldY = Y;
        _pending.RemoveAll(p => p.Seq <= ackSeq);
        _body = new Player(serverX, serverY);
        _prevX = serverX;
        _prevY = serverY;
        foreach (var p in _pending)
        {
            _prevX = X;
            _prevY = Y;
            PlayerMovement.Apply(_body, _map!, _options, p.MoveX, p.MoveY, p.Stealth, GameSimulation.TickSeconds, hostages);
        }

        _errX += oldX - X;
        _errY += oldY - Y;
        if (_errX * _errX + _errY * _errY > SnapDistance * SnapDistance)
            _errX = _errY = 0;
    }

    /// <summary>Fades out the leftover correction offset.</summary>
    public void Decay(float delta)
    {
        var k = MathF.Exp(-CorrectionRate * delta);
        _errX *= k;
        _errY *= k;
    }

    /// <summary>Where to draw the player: interpolated between the last two predicted ticks plus the remaining correction.</summary>
    public (float X, float Y) View(float alpha) =>
        (_prevX + (X - _prevX) * alpha + _errX, _prevY + (Y - _prevY) * alpha + _errY);
}
