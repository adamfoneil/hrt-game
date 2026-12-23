using Chroma;
using Chroma.Audio.Sources;
using Chroma.ContentManagement;
using Chroma.Graphics;
using Chroma.Input;
using HrtGame.Maps;
using HrtGame.Sim;
using System.Drawing;
using System.Numerics;
using Color = Chroma.Graphics.Color;

namespace HrtGame;

internal class GameCore : Game
{
    private const int TileSize = 24;
    private const float PlayerSpeed = 6f; // tiles per second

    private static readonly Color FloorColor = new(214, 208, 190);
    private static readonly Color WallColor = new(70, 76, 90);
    private static readonly Color MemoryLineColor = new(96, 106, 130);
    private static readonly Color PlayerColor = new(52, 120, 220);
    private static readonly Color FacingColor = new(220, 40, 40);

    private const int HostageCount = HostageSystem.DefaultHostageCount;
    private const float ProximityRadius = HostageSystem.DefaultProximityRadius;
    private const float CompassRadius = 40f;
    private const int HudHeight = 130;

    private static readonly Color HostageColor = new(30, 200, 70);
    private static readonly Color ExitColor = new(40, 110, 255);
    private static readonly Color CapturedColor = new(235, 40, 40);
    private static readonly Color FirefightFarColor = new(240, 210, 40);
    private bool _showHostages;
    private int _round = 1;
    private int _extraHostages;
    private int _extraGuards;
    private bool _dialogOpen;
    private bool _lastWon;
    private bool _friendlyFire;
    private bool _guardIncreaseDue;
    private bool _addHostage = true;
    private bool _addGuard = true;
    private Rectangle _hostageBox, _guardBox, _startBox;
    private int _wins;
    private int _losses;
    private LevelExit _exit;
    private static readonly Color HudBackColor = new(0, 0, 0, 160);
    private static readonly Color HudOffColor = new(70, 70, 70);
    private static readonly Color HudLitColor = new(40, 220, 80);

    private static readonly Color EnemyColor = new(128, 0, 32);
    private static readonly Color BodyColor = new(128, 128, 128);
    private static readonly Color ConeFill = new(220, 40, 40, 50);
    private static readonly Color ConeEdge = new(255, 90, 90, 160);
    private static readonly Color CircleEdge = new(255, 160, 40, 160);
    private static readonly Color NoiseEdge = new(80, 160, 255, 160);
    private static readonly Color AlertColor = new(255, 220, 0);

    private const float PingArmSeconds = 6f;
    private const float PingArmSecondsCaptured = 4f; // shorter while a hostage is held by a guard
    private const float PingArmMinSeconds = 1f;
    // Charge time drops by 1 second each round (floor of 1s).
    private float ArmSeconds => Math.Max(PingArmMinSeconds, (HasCapturedHostage ? PingArmSecondsCaptured : PingArmSeconds) - (_round - 1));
    private const float GuardShotHearingRadius = 20f; // tiles
    private const float PingMaxRadius = GuardShotHearingRadius * 1.5f; // tiles
    private const float PingSpeed = 24f; // tiles per second
    private const float PingRevealSeconds = 1.5f;
    private static readonly Color PingColor = new(255, 0, 255);
    private static readonly Color PingMeterColor = new(255, 0, 255, 110);
    private float _stillTime;
    private float _clock;
    private float _pingRadius = -1;
    private float[] _enemyRevealUntil = Array.Empty<float>();
    private float[] _hostageRevealUntil = Array.Empty<float>();

    private static readonly Color PowerupColor = new(255, 190, 0);
    private static readonly Color PowerupMarkColor = new(0, 0, 0);
    private IReadOnlyList<Powerup> _powerups = Array.Empty<Powerup>();
    private readonly PowerupKind?[] _slots = new PowerupKind?[PowerupSystem.SlotCount];
    private float _snapAimUntil;
    private bool SnapAimActive => _snapAimUntil > _clock;

    private const float DroneSize = 15f; // pixels
    private const float DroneRevealSeconds = 4f;
    private const float DroneSpeedMultiplier = 2f;
    private const float DroneEvasionMultiplier = 1.25f; // guards need 25% longer to shoot it down
    private static readonly Color DroneColor = new(150, 150, 150);
    private bool _droneActive;
    private float _droneX, _droneY;
    private float _dronePathAt;
    private List<(float X, float Y)> _dronePath = new();
    private readonly Dictionary<Enemy, float> _droneSeen = new();
    private readonly Dictionary<Enemy, float> _droneRevealUntil = new();

    private const float FireInterval = 0.25f;
    private const float TargetLifetime = 4f;
    private const int MaxTargets = 4;
    private const float MaxShotRange = 30f; // tiles
    private static readonly Color TargetColor = new(240, 240, 240);
    private static readonly Color TargetRingColor = new(220, 40, 40);
    private static readonly Color ReticleColor = new(255, 255, 255, 230);
    private static readonly Color TracerColor = new(255, 230, 120, 220);

    private sealed class RangeTarget
    {
        public int X, Y;
        public float ExpiresAt;
    }

    private AudioClip _playerShot = null!;
    private AudioClip _guardShot = null!;
    private AudioClip _powerupSound = null!;
    private AudioClip _acquireSound = null!;
    private AudioClip _alertAlarm = null!;
    private AudioClip _escapeAlarm = null!;
    private AudioClip _successSound = null!;
    private readonly HashSet<Hostage> _exitedHostages = new();
    private AudioClip _pingSound = null!;
    private AudioClip[] _runSteps = Array.Empty<AudioClip>();
    private AudioClip[] _walkSteps = Array.Empty<AudioClip>();
    private readonly Random _stepRng = new();
    private int _stepVariant;
    private int _stepRepeatsLeft;
    private bool _lastStepStealth;
    private float _nextStepAt;
    private const float FootstepVolume = 0.5f;
    private const float RunStepInterval = 0.3f;
    private const float WalkStepInterval = 0.5f;
    private bool _menuOpen = true;
    private bool _paused;
    private Rectangle _resumeBox, _quitBox;
    private bool _rangeMode;
    private bool _firefightMode;
    private Rectangle _normalBox, _firefightBox, _rangeBox;
    private readonly List<RangeTarget> _targets = new();
    private readonly Random _rangeRng = new();
    private float _nextTargetAt;
    private float _nextFireAt;
    private int _shots;
    private int _targetHits;
    private int _targetMisses;
    private Vector2? _tracerEnd;
    private float _tracerUntil;

    private readonly PlayerStealthOptions _stealthOptions = new();
    private EnemyOptions _enemyOptions = EnemyOptions.For(Difficulty.Normal);
    private Difficulty _difficulty = Difficulty.Normal;
    private readonly List<Enemy> _enemies = new();
    private readonly List<(float At, Enemy Source)> _pendingSpawns = new();
    private float _guardAlertUntil;
    private IReadOnlyList<Enemy> Alive => _enemies.Where(e => !e.IsDead).ToList();
    private readonly Random _combatRng = new();
    private bool _showAwareness = true;
    private bool _revealEnemies;
    private bool _exitRevealed;
    private bool _stealth;
    private InputCommands _pendingCommands;
    private GameMode Mode => _rangeMode ? GameMode.Range : _firefightMode ? GameMode.Firefight : GameMode.Csar;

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
        _playerShot = content.Load<AudioClip>(Path.Combine(AppContext.BaseDirectory, "assets", "weapon", "rifle1-burst.wav"));
        _guardShot = content.Load<AudioClip>(Path.Combine(AppContext.BaseDirectory, "assets", "weapon", "rifle2-burst.wav"));
        _runSteps = LoadSteps(content, "run").Take(2).ToArray();
        _powerupSound = LoadAsset(content, "powerup.wav");
        _acquireSound = LoadAsset(content, "acquire.wav");
        _alertAlarm = LoadAsset(content, "alarm1.wav");
        _escapeAlarm = LoadAsset(content, "alarm2.wav");
        _successSound = LoadAsset(content, "success.wav");
        _pingSound = LoadAsset(content, "ping1.wav");
        _walkSteps = LoadSteps(content, "walk");
        Regenerate();
    }

    private static AudioClip LoadAsset(IContentProvider content, string file) =>
        content.Load<AudioClip>(Path.Combine(AppContext.BaseDirectory, "assets", file))!;

    private static AudioClip[] LoadSteps(IContentProvider content, string kind)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "assets", "movement");
        if (!Directory.Exists(dir))
            return Array.Empty<AudioClip>();
        return Directory.GetFiles(dir, $"*_{kind}_*.wav").OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f =>
            {
                var clip = content.Load<AudioClip>(f)!;
                clip.Volume = FootstepVolume;
                return clip;
            }).ToArray();
    }

    // Cycles through the variants in order, repeating each one a few times so changes sound organic.
    private void UpdateFootsteps(bool moving)
    {
        if (!moving)
        {
            _nextStepAt = 0;
            return;
        }

        var clips = _stealth ? _walkSteps : _runSteps;
        if (clips.Length == 0 || _clock < _nextStepAt)
            return;

        if (_stealth != _lastStepStealth)
        {
            _lastStepStealth = _stealth;
            _stepVariant = 0;
            _stepRepeatsLeft = 0;
        }

        if (_stepRepeatsLeft <= 0)
        {
            _stepVariant = (_stepVariant + 1) % clips.Length;
            _stepRepeatsLeft = _stepRng.Next(2, 5);
        }

        _stepRepeatsLeft--;
        PlayShot(clips[_stepVariant % clips.Length]);
        _nextStepAt = _clock + (_stealth ? WalkStepInterval : RunStepInterval);
    }

    protected override void KeyPressed(KeyEventArgs e)
    {
        if (_paused)
        {
            if (e.KeyCode == KeyCode.Escape)
                _paused = false;
            else if (e.KeyCode == KeyCode.Return || e.KeyCode == KeyCode.Space)
                Quit();
            return;
        }

        if (_menuOpen)
        {
            if (e.KeyCode == KeyCode.Alpha1 || e.KeyCode == KeyCode.Return || e.KeyCode == KeyCode.Space)
                StartGame(false);
            else if (e.KeyCode == KeyCode.Alpha2)
                StartGame(false, true);
            else if (e.KeyCode == KeyCode.Alpha3)
                StartGame(true);
            else if (e.KeyCode == KeyCode.Escape)
                Quit();
            return;
        }

        if (_dialogOpen)
        {
            if (e.KeyCode == KeyCode.H && _lastWon)
                _addHostage = !_addHostage;
            else if (e.KeyCode == KeyCode.G && _lastWon && _guardIncreaseDue)
                _addGuard = !_addGuard;
            else if (e.KeyCode == KeyCode.Return || e.KeyCode == KeyCode.Space)
                StartNextRound();
            else if (e.KeyCode == KeyCode.Escape)
                Quit();
            return;
        }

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
        else if (e.KeyCode == KeyCode.Grave)
            _pendingCommands |= InputCommands.Ping;
        else if (e.KeyCode == KeyCode.LeftControl)
            _pendingCommands |= InputCommands.UsePowerupLeft;
        else if (e.KeyCode == KeyCode.RightControl)
            _pendingCommands |= InputCommands.UsePowerupRight;
        else if (e.KeyCode == KeyCode.M)
            _menuOpen = true;
        else if (e.KeyCode == KeyCode.Escape)
            _paused = true;
    }

    protected override void MousePressed(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left)
            return;
        var p = e.Position;
        if (_paused)
        {
            if (_resumeBox.Contains((int)p.X, (int)p.Y))
                _paused = false;
            else if (_quitBox.Contains((int)p.X, (int)p.Y))
                Quit();
            return;
        }
        if (_menuOpen)
        {
            if (_normalBox.Contains((int)p.X, (int)p.Y))
                StartGame(false);
            else if (_firefightBox.Contains((int)p.X, (int)p.Y))
                StartGame(false, true);
            else if (_rangeBox.Contains((int)p.X, (int)p.Y))
                StartGame(true);
            return;
        }
        if (!_dialogOpen)
        {
            _pendingCommands |= InputCommands.Fire;
            return;
        }
        if (_hostageBox.Contains((int)p.X, (int)p.Y) && _lastWon)
            _addHostage = !_addHostage;
        else if (_guardBox.Contains((int)p.X, (int)p.Y) && _lastWon && _guardIncreaseDue)
            _addGuard = !_addGuard;
        else if (_startBox.Contains((int)p.X, (int)p.Y))
            StartNextRound();
    }

    private const float SpreadPerTile = 0.04f; // shot scatter radius (tiles) per tile of reticle distance
    /// <summary>Radius in tiles of the circle a shot can land in around the reticle; grows with distance.</summary>
    private float AimSpread(float reticleX, float reticleY)
    {
        var dx = reticleX - _player.X;
        var dy = reticleY - _player.Y;
        return MathF.Sqrt(dx * dx + dy * dy) * SpreadPerTile;
    }

    private void UsePowerup(int slot)
    {
        if (_menuOpen || _dialogOpen || _slots[slot] is not { } kind)
            return;
        if (kind == PowerupKind.SnapAim)
        {
            if (SnapAimActive)
                return;
            _snapAimUntil = _clock + PowerupSystem.SnapAimSeconds;
        }
        else if (kind == PowerupKind.Drone)
        {
            if (_droneActive)
                return;
            _droneActive = true;
            (_droneX, _droneY) = (_player.X, _player.Y);
            _dronePathAt = 0;
            _dronePath.Clear();
            _droneSeen.Clear();
        }
        else if (kind == PowerupKind.ExitRevealer)
        {
            if (_exitRevealed)
                return;
            _exitRevealed = true;
        }
        _slots[slot] = null;
        var other = 1 - slot;
        if (_slots[other] is { } moved)
        {
            _slots[slot] = moved;
            _slots[other] = null;
        }
    }

    /// <summary>The drone trails the nearest live guard at patrol speed until a guard sees and shoots it.</summary>
    private void UpdateDrone(float delta)
    {
        if (!_droneActive)
            return;

        Enemy? target = null;
        var best = float.MaxValue;
        foreach (var e in _enemies)
        {
            if (e.IsDead)
                continue;
            var d = (e.X - _droneX) * (e.X - _droneX) + (e.Y - _droneY) * (e.Y - _droneY);
            if (d < best) { best = d; target = e; }
        }

        if (target is not null)
        {
            if (_clock >= _dronePathAt)
            {
                _dronePathAt = _clock + 0.5f;
                _dronePath = Pathfinder.FindPath(_map, (int)MathF.Floor(_droneX), (int)MathF.Floor(_droneY),
                    (int)MathF.Floor(target.X), (int)MathF.Floor(target.Y));
            }
            var remaining = _enemyOptions.PatrolSpeed * DroneSpeedMultiplier * delta;
            while (remaining > 0)
            {
                var (wx, wy) = _dronePath.Count > 0 ? _dronePath[0] : (target.X, target.Y);
                float dx = wx - _droneX, dy = wy - _droneY;
                var dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist <= remaining)
                {
                    (_droneX, _droneY) = (wx, wy);
                    remaining -= dist;
                    if (_dronePath.Count == 0)
                        break;
                    _dronePath.RemoveAt(0);
                }
                else
                {
                    _droneX += dx / dist * remaining;
                    _droneY += dy / dist * remaining;
                    break;
                }
            }
        }

        foreach (var g in _enemies)
        {
            if (g.IsDead || !g.Detects(_map, _droneX, _droneY, _enemyOptions, 1f))
            {
                _droneSeen.Remove(g);
                continue;
            }
            var seen = _droneSeen.GetValueOrDefault(g) + delta;
            _droneSeen[g] = seen;
            if (seen < _enemyOptions.ReactionTime * DroneEvasionMultiplier)
                continue;
            PlayShot(_guardShot);
            _droneRevealUntil[g] = _clock + DroneRevealSeconds;
            EventLog.Write(_clock, "Drone shot down by guard", g.X, g.Y);
            _droneActive = false;
            _droneSeen.Clear();
            break;
        }
    }

    private void CollectPowerups()
    {
        var px = (int)MathF.Floor(_player.X);
        var py = (int)MathF.Floor(_player.Y);
        var pickup = _powerups.FirstOrDefault(p => p.X == px && p.Y == py);
        if (pickup is null || !PowerupSystem.TryBank(_slots, pickup.Kind))
            return;
        _powerups = _powerups.Where(p => p != pickup).ToList();
        PlayShot(_powerupSound);
    }

    /// <summary>Nearest live enemy the player has a clear line to; dead enemies are ignored.</summary>
    private Enemy? SnapTarget()
    {
        Enemy? best = null;
        var bestDist = float.MaxValue;
        foreach (var e in _enemies)
        {
            if (e.IsDead)
                continue;
            var d = Dist(e.X, e.Y);
            if (d < bestDist && d <= MaxShotRange && HasLineOfSight(e.X, e.Y))
            {
                best = e;
                bestDist = d;
            }
        }
        return best;
    }

    private bool HasLineOfSight(float tx, float ty)
    {
        float dx = tx - _player.X, dy = ty - _player.Y;
        var steps = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dy * dy) * 4));
        for (var s = 1; s < steps; s++)
            if (!_map.IsFloor((int)MathF.Floor(_player.X + dx * s / steps), (int)MathF.Floor(_player.Y + dy * s / steps)))
                return false;
        return true;
    }

    private void TryPing()
    {
        if (_stillTime < ArmSeconds || _pingRadius >= 0)
            return;
        _stillTime = 0;
        _pingRadius = 0;
        PlayShot(_pingSound);
        _enemyRevealUntil = new float[_enemies.Count];
        _hostageRevealUntil = new float[_hostages.Count];
    }

    private void UpdatePing(float delta, bool moving)
    {
        _clock += delta;
        if (_pendingSpawns.Count > 0 && _pendingSpawns[0].At <= _clock)
        {
            _enemies.Add(_pendingSpawns[0].Source.SpawnReplacement(_combatRng));
            _pendingSpawns.RemoveAt(0);
            _guardAlertUntil = _clock + 3f;
        }
        _stillTime = moving ? 0 : Math.Min(ArmSeconds, _stillTime + delta);
        if (_pingRadius < 0)
            return;

        _pingRadius += PingSpeed * delta;
        for (var i = 0; i < _enemies.Count && i < _enemyRevealUntil.Length; i++)
            if (_enemyRevealUntil[i] == 0 && Dist(_enemies[i].X, _enemies[i].Y) <= _pingRadius)
                _enemyRevealUntil[i] = _clock + PingRevealSeconds;
        for (var i = 0; i < _hostages.Count && i < _hostageRevealUntil.Length; i++)
            if (_hostageRevealUntil[i] == 0 && Dist(_hostages[i].X, _hostages[i].Y) <= _pingRadius)
                _hostageRevealUntil[i] = _clock + PingRevealSeconds;
        if (_pingRadius >= PingMaxRadius)
            _pingRadius = -1;
    }

    private float Dist(float x, float y) => MathF.Sqrt((x - _player.X) * (x - _player.X) + (y - _player.Y) * (y - _player.Y));

    private bool EnemyPinged(int i) => i < _enemyRevealUntil.Length && _enemyRevealUntil[i] > _clock;
    private bool HostagePinged(int i) => i < _hostageRevealUntil.Length && _hostageRevealUntil[i] > _clock;

    private void ResetPing()
    {
        _stillTime = 0;
        _pingRadius = -1;
        _enemyRevealUntil = Array.Empty<float>();
        _hostageRevealUntil = Array.Empty<float>();
    }

    protected override void Update(float delta)
    {
        if (_menuOpen || _dialogOpen || _paused)
        {
            _pendingCommands = InputCommands.None;
            return;
        }

        var input = ReadInput();
        _stealth = input.Stealth;
        var speed = _stealth ? _stealthOptions.StealthSpeed : _stealthOptions.DynamicSpeed;
        float dx = input.MoveX, dy = input.MoveY;

        UpdatePing(delta, input.IsMoving);
        UpdateFootsteps(input.IsMoving);
        if (input.IsMoving)
        {
            var len = MathF.Sqrt(dx * dx + dy * dy);
            var step = speed * delta / len;
            // Split large steps so a slow frame cannot tunnel through a wall.
            var steps = Math.Max(1, (int)MathF.Ceiling(step / 0.25f));
            for (var i = 0; i < steps; i++)
                _player.Move(_map, dx * step / steps, dy * step / steps);
        }

        if (SnapAimActive && SnapTarget() is { } snap)
            _player.AimAt(snap.X, snap.Y);
        else
            _player.AimAt(input.AimX, input.AimY);
        ApplyCommands(input);
        if (_dialogOpen)
            return;
        CollectPowerups();
        _fog.Update(_player.X, _player.Y, _player.Facing);

        foreach (var h in _hostages)
        {
            if (h.TryRescue(_player.X, _player.Y))
            {
                EventLog.Write(_clock, "Hostage rescued by player", h.X, h.Y);
                PlayShot(_acquireSound);
            }
            var wasCaptured = h.IsCaptured;
            if (h.IsFollowing)
            {
                if (AllRescued && _exit.Contains(_player.X, _player.Y))
                    h.Rush(_player.X, _player.Y, _exit.CentreX, _exit.CentreY, delta);
                else
                    h.Follow(_player.X, _player.Y, delta);
                if (_exit.Contains(h.X, h.Y) && _exitedHostages.Add(h))
                    PlayShot(_successSound);
            }
            else
            {
                h.UpdateAutonomous(_map, Alive, _enemyOptions, _stealthOptions, _exit, delta);
                if (h.IsCaptured && !wasCaptured)
                {
                    EventLog.Write(_clock, $"Hostage captured by guard (escape hold {h.EscapeHoldSeconds:F1}s)", h.X, h.Y);
                    PlayShot(_escapeAlarm);
                }
            }
        }
        if (_hostages.FirstOrDefault(h => h.ReachedExit) is { } escaped)
        {
            EventLog.Write(_clock, "Hostage delivered to exit by guard", escaped.X, escaped.Y);
            _losses++;
            OpenRoundDialog(false);
            return;
        }
        if (AllRescued && _hostages.All(h => _exit.Contains(h.X, h.Y)))
        {
            _wins++;
            OpenRoundDialog(true);
            return;
        }

        if (_firefightMode && _enemies.Count > 0 && _enemies.All(e => e.IsDead))
        {
            _wins++;
            OpenRoundDialog(true);
            return;
        }

        var scale = _stealthOptions.DetectScale(_stealth);
        foreach (var enemy in _enemies.ToList())
        {
            var wasEngaging = enemy.State == EnemyState.Engaging;
            enemy.Update(_map, _player.X, _player.Y, scale, _enemyOptions, delta);
            if (!wasEngaging && enemy.State == EnemyState.Engaging)
                PlayShot(_alertAlarm);
            enemy.NoticeBodies(_map, _enemies, _player.X, _player.Y, _enemyOptions);
        }
        UpdateGuardShots();
        UpdateDrone(delta);
        if (_enemies.Any(e => e.HitPlayer))
        {
            EventLog.Write(_clock, "Player killed by guard", _player.X, _player.Y);
            _losses++;
            OpenRoundDialog(false);
            return;
        }
        UpdateTargets();
    }

    /// <summary>Samples keyboard and mouse into a camera-independent input; aim is converted to world tiles here.</summary>
    private PlayerInput ReadInput()
    {
        float dx = 0, dy = 0;
        if (Keyboard.IsKeyDown(KeyCode.W)) dy -= 1;
        if (Keyboard.IsKeyDown(KeyCode.S)) dy += 1;
        if (Keyboard.IsKeyDown(KeyCode.A)) dx -= 1;
        if (Keyboard.IsKeyDown(KeyCode.D)) dx += 1;
        var mouse = Mouse.GetPosition();
        var cam = CameraOffset();
        var commands = _pendingCommands;
        _pendingCommands = InputCommands.None;
        return new PlayerInput(dx, dy, (mouse.X + cam.X) / TileSize, (mouse.Y + cam.Y) / TileSize,
            Keyboard.IsKeyDown(KeyCode.LeftShift) || Keyboard.IsKeyDown(KeyCode.RightShift), commands);
    }

    private void ApplyCommands(PlayerInput input)
    {
        if (input.Has(InputCommands.Ping))
            TryPing();
        if (input.Has(InputCommands.UsePowerupLeft))
            UsePowerup(0);
        if (input.Has(InputCommands.UsePowerupRight))
            UsePowerup(1);
        if (input.Has(InputCommands.Fire))
            Fire(input);
    }

    private GameConfig CreateConfig() => new(
        _nextSeed ?? _seedSource.Next(), _options, Mode, _difficulty, _round, _extraHostages, _extraGuards, _visionRadius);

    private void StartGame(bool range, bool firefight = false)
    {
        _rangeMode = range;
        _firefightMode = firefight;
        _round = 1;
        _extraHostages = _extraGuards = 0;
        _menuOpen = false;
        _dialogOpen = false;
        _shots = _targetHits = _targetMisses = 0;
        Array.Clear(_slots);
        Regenerate();
    }

    /// <summary>Guards fire (rifle2) when they take a shot, if they are near enough to be heard.</summary>
    private void UpdateGuardShots()
    {
        foreach (var e in _enemies)
            if (e.FiredThisFrame && Dist(e.X, e.Y) <= GuardShotHearingRadius)
            {
                PlayShot(_guardShot);
                break;
            }
    }

    private static void PlayShot(AudioClip clip)
    {
        clip.Stop();
        clip.Rewind();
        clip.Play();
    }

    private void Fire(PlayerInput input)
    {
        if (_clock < _nextFireAt)
            return;
        _nextFireAt = _clock + FireInterval;
        _shots++;
        PlayShot(_playerShot);

        var dx = MathF.Cos(_player.Facing);
        var dy = MathF.Sin(_player.Facing);
        float rx = input.AimX, ry = input.AimY;
        var spread = AimSpread(rx, ry);
        var snapped = false;
        if (SnapAimActive && SnapTarget() is { } snap)
        {
            snapped = true;
            EventLog.Write(_clock, "Aim snap in effect - shot locked onto enemy", snap.X, snap.Y);
            var len = Dist(snap.X, snap.Y);
            dx = (snap.X - _player.X) / len;
            dy = (snap.Y - _player.Y) / len;
        }
        else if (spread > 0)
        {
            var ang = _combatRng.NextSingle() * MathF.Tau;
            var rad = MathF.Sqrt(_combatRng.NextSingle()) * spread;
            rx += MathF.Cos(ang) * rad;
            ry += MathF.Sin(ang) * rad;
            var len = MathF.Sqrt((rx - _player.X) * (rx - _player.X) + (ry - _player.Y) * (ry - _player.Y));
            if (len > 0.001f)
            {
                dx = (rx - _player.X) / len;
                dy = (ry - _player.Y) / len;
            }
        }
        float x = _player.X, y = _player.Y;
        RangeTarget? hit = null;
        Enemy? guard = null;
        Hostage? shotHostage = null;
        var hitWall = false;
        for (var d = 0f; d < MaxShotRange && hit is null && guard is null && shotHostage is null; d += 0.05f)
        {
            x = _player.X + dx * d;
            y = _player.Y + dy * d;
            var tx = (int)MathF.Floor(x);
            var ty = (int)MathF.Floor(y);
            if (!_map.InBounds(tx, ty) || !_map.IsFloor(tx, ty))
            {
                hitWall = true;
                break;
            }
            hit = _targets.FirstOrDefault(t => t.X == tx && t.Y == ty);
            guard = _enemies.FirstOrDefault(e => !e.IsDead
                && (e.X - x) * (e.X - x) + (e.Y - y) * (e.Y - y) <= _player.Radius * _player.Radius);
                            if (guard is null && !snapped)
                                shotHostage = _hostages.FirstOrDefault(h => (h.X - x) * (h.X - x) + (h.Y - y) * (h.Y - y) <= _player.Radius * _player.Radius);
        }

        _tracerEnd = new Vector2(x, y);
        _tracerUntil = _clock + 0.06f;
        if (hitWall)
            foreach (var e in _enemies)
                e.ReactToShot(x, y, _player.X, _player.Y, _enemyOptions);
                        if (shotHostage is not null)
                        {
                            EventLog.Write(_clock, "Hostage shot by player - mission failed", shotHostage.X, shotHostage.Y);
                            _losses++;
                                                        OpenRoundDialog(false, friendlyFire: true);
                            return;
                        }
        if (guard is not null)
        {
            EventLog.Write(_clock, "Guard killed by player", guard.X, guard.Y);
            guard.Kill();
            if (!_firefightMode)
            {
                // Serial queue: each respawn waits a fresh 4-10s after the previous scheduled one.
                var start = _pendingSpawns.Count > 0 ? Math.Max(_clock, _pendingSpawns[^1].At) : _clock;
                _pendingSpawns.Add((start + 4f + _combatRng.NextSingle() * 6f, guard));
            }
            return;
        }
        if (!_rangeMode)
            return;
        if (hit is not null)
        {
            _targets.Remove(hit);
            _targetHits++;
        }
        else
            _targetMisses++;
    }

    /// <summary>Pops targets up on random visible floor tiles near the player every few seconds.</summary>
    private void UpdateTargets()
    {
        if (!_rangeMode)
            return;
        _targets.RemoveAll(t => t.ExpiresAt <= _clock);
        if (_clock < _nextTargetAt || _targets.Count >= MaxTargets)
            return;
        _nextTargetAt = _clock + 1.5f + (float)_rangeRng.NextDouble() * 2f;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var tx = (int)_player.X + _rangeRng.Next(-8, 9);
            var ty = (int)_player.Y + _rangeRng.Next(-8, 9);
            if (!_map.InBounds(tx, ty) || !_map.IsFloor(tx, ty) || !_fog.IsVisible(tx, ty))
                continue;
            var ddx = tx + 0.5f - _player.X;
            var ddy = ty + 0.5f - _player.Y;
            if (ddx * ddx + ddy * ddy < 9 || _targets.Any(t => t.X == tx && t.Y == ty))
                continue;
            _targets.Add(new RangeTarget { X = tx, Y = ty, ExpiresAt = _clock + TargetLifetime });
            return;
        }
    }

    private bool ExploredFloor(int x, int y) => _map.IsFloor(x, y) && _fog.IsExplored(x, y);

    private void DrawVisible(RenderContext context, VisibilityPolygon? poly, Vector2 cam)
    {
        if (poly is null)
            return;

        var o = new Vector2(poly.Origin.X * TileSize - cam.X, poly.Origin.Y * TileSize - cam.Y);
        var pts = poly.Points;
        for (var i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            context.Triangle(ShapeMode.Fill, o.X, o.Y,
                a.X * TileSize - cam.X, a.Y * TileSize - cam.Y,
                b.X * TileSize - cam.X, b.Y * TileSize - cam.Y, FloorColor);
        }

        foreach (var (wx, wy) in poly.Walls)
            context.Rectangle(ShapeMode.Fill, wx * TileSize - cam.X, wy * TileSize - cam.Y, TileSize, TileSize, WallColor);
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
        var y1 = Math.Min(_map.Height - 1, (int)MathF.Floor((cam.Y + vh - HudHeight) / TileSize));

        // Remembered areas show only wall outlines; the currently seen area is drawn from the exact visibility polygon.
        for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                if (_map.IsFloor(x, y) || !_fog.IsExplored(x, y))
                    continue;
                float sx = x * TileSize - cam.X, sy = y * TileSize - cam.Y;
                if (ExploredFloor(x, y - 1))
                    context.Line(sx, sy, sx + TileSize, sy, MemoryLineColor);
                if (ExploredFloor(x, y + 1))
                    context.Line(sx, sy + TileSize, sx + TileSize, sy + TileSize, MemoryLineColor);
                if (ExploredFloor(x - 1, y))
                    context.Line(sx, sy, sx, sy + TileSize, MemoryLineColor);
                if (ExploredFloor(x + 1, y))
                    context.Line(sx + TileSize, sy, sx + TileSize, sy + TileSize, MemoryLineColor);
            }

        DrawVisible(context, _fog.VisiblePolygon, cam);

        // Like hostages, the exit is only drawn while it is in the player's line of sight.
        if (!_firefightMode && (_exitRevealed || _fog.IsVisible(_exit.X, _exit.Y)))
            context.Rectangle(ShapeMode.Fill, _exit.X * TileSize - cam.X, _exit.Y * TileSize - cam.Y, TileSize, TileSize, ExitColor);

        foreach (var p in _powerups)
            if (_fog.IsVisible(p.X, p.Y))
                DrawPowerupIcon(context, p.X * TileSize - cam.X, p.Y * TileSize - cam.Y, TileSize, p.Kind);

        var px = _player.X * TileSize - cam.X;
        var py = _player.Y * TileSize - cam.Y;
        var radius = _player.Radius * TileSize;
        var dir = new Vector2(MathF.Cos(_player.Facing), MathF.Sin(_player.Facing));
        context.Circle(ShapeMode.Fill, px, py, radius, PlayerColor);
        context.Circle(ShapeMode.Fill, px + dir.X * radius * 0.65f, py + dir.Y * radius * 0.65f, radius * 0.3f, FacingColor);

        if (_pingRadius >= 0)
            DrawRing(context, px, py, _pingRadius * TileSize, PingColor);

        for (var i = 0; i < _hostages.Count; i++)
        {
            var h = _hostages[i];
            if (!h.IsFollowing && !h.IsCaptured && !_showHostages && !HostagePinged(i) && !_fog.IsVisible((int)h.X, (int)h.Y))
                continue;
            context.Circle(ShapeMode.Fill, h.X * TileSize - cam.X, h.Y * TileSize - cam.Y, TileSize * 0.3f, h.IsCaptured ? CapturedColor : HostageColor);
        }

        DrawEnemies(context, cam);
        if (_droneActive)
            context.Rectangle(ShapeMode.Fill, _droneX * TileSize - cam.X - DroneSize / 2, _droneY * TileSize - cam.Y - DroneSize / 2, DroneSize, DroneSize, DroneColor);
        foreach (var t in _targets)
        {
            var tx = t.X * TileSize - cam.X;
            var ty = t.Y * TileSize - cam.Y;
            if (!_fog.IsVisible(t.X, t.Y))
                continue;
            var c = new Vector2(tx + TileSize / 2f, ty + TileSize / 2f);
            context.Circle(ShapeMode.Fill, c.X, c.Y, TileSize * 0.45f, TargetColor);
            context.Circle(ShapeMode.Fill, c.X, c.Y, TileSize * 0.3f, TargetRingColor);
            context.Circle(ShapeMode.Fill, c.X, c.Y, TileSize * 0.12f, TargetColor);
        }
        if (_tracerEnd is { } end && _clock < _tracerUntil)
            context.Line(px, py, end.X * TileSize - cam.X, end.Y * TileSize - cam.Y, TracerColor);
        context.Rectangle(ShapeMode.Fill, 0, vh - HudHeight, vw, HudHeight, new Color(12, 12, 16));
        if (!_rangeMode)
            DrawCompass(context, vw, vh);
        DrawAwarenessBar(context, vw, vh);
        DrawCounters(context, vh);
        if (_dialogOpen)
            DrawRoundDialog(context, vw, vh);
        if (_menuOpen)
            DrawStartMenu(context, vw, vh);
        if (_paused)
            DrawPauseMenu(context, vw, vh);
        DrawReticle(context);

        Window.Title = $"HRT - seed {_seed}, {_map.Width}x{_map.Height} tiles (WASD move, Shift stealth, F1 awareness, F3 difficulty, F4 reveal enemies, F5 show hostage, ~ ping (after standing still {ArmSeconds:0}s), mouse aim, Space/R new map, Esc pause)";
    }

    private void DrawPauseMenu(RenderContext context, int vw, int vh)
    {
        context.Rectangle(ShapeMode.Fill, 0, 0, vw, vh, new Color(0, 0, 0, 170));
        const int w = 400, h = 190;
        var x = (vw - w) / 2;
        var y = (vh - h) / 2;
        context.Rectangle(ShapeMode.Fill, x, y, w, h, new Color(20, 20, 30, 240));
        context.Rectangle(ShapeMode.Stroke, x, y, w, h, Color.White);
        context.DrawString("Paused", x + 20, y + 16, Color.White);

        _resumeBox = new Rectangle(x + 20, y + 60, w - 40, 44);
        _quitBox = new Rectangle(x + 20, y + 116, w - 40, 44);
        context.Rectangle(ShapeMode.Fill, _resumeBox.X, _resumeBox.Y, _resumeBox.Width, _resumeBox.Height, new Color(40, 130, 60));
        context.DrawString("Resume (Esc)", _resumeBox.X + 14, _resumeBox.Y + 12, Color.White);
        context.Rectangle(ShapeMode.Fill, _quitBox.X, _quitBox.Y, _quitBox.Width, _quitBox.Height, new Color(130, 50, 50));
        context.DrawString("Quit (Enter / Space)", _quitBox.X + 14, _quitBox.Y + 12, Color.White);
    }

    /// <summary>Screen-space compass at bottom centre: four arc quadrants plus a centre proximity light.</summary>
    private void DrawCompass(RenderContext context, int vw, int vh)
    {
        var state = _hostages.Any(h => !h.IsFollowing && !h.IsCaptured)
            ? HostageSystem.Evaluate(_player.X, _player.Y, _hostages, ProximityRadius)
            : ExitCompass();
        var litColor = _hostages.Any(h => !h.IsFollowing && !h.IsCaptured) ? HudLitColor : HasCapturedHostage ? CapturedColor : ExitColor;
        var litDirections = new HashSet<CompassDirection>();
        var centreLit = state.InRange;
        if (_firefightMode)
        {
            // Ghost Recon style: guards inside the radius light the centre red; farther guards light their quadrant yellow.
            litColor = FirefightFarColor;
            foreach (var g in Alive)
            {
                var dx = g.X - _player.X;
                var dy = g.Y - _player.Y;
                if (dx * dx + dy * dy <= ProximityRadius * ProximityRadius)
                    centreLit = true;
                else
                    litDirections.Add(HostageSystem.QuadrantFor(dx, dy));
            }
        }
        else if (state.Direction is { } d)
            litDirections.Add(d);
        float cx = vw / 2f, cy = vh - HudHeight + 28 + CompassRadius + 6;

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
            var color = litDirections.Contains(dir) ? litColor : HudOffColor;
            for (var i = 0; i < dots; i++)
            {
                // Spans 70 degrees of each 90 degree quadrant, leaving a gap between arcs.
                var a = centre + (i / (dots - 1f) - 0.5f) * (70f * MathF.PI / 180f);
                context.Circle(ShapeMode.Fill, cx + MathF.Cos(a) * CompassRadius, cy + MathF.Sin(a) * CompassRadius, 5, color);
            }
        }

        DrawHostileIndicator(context, cx, cy);
        DrawPingMeter(context, cx, cy);
        DrawEscapeMeter(context, cx, cy);
        DrawPowerupMeter(context, cx, cy);

        context.Circle(ShapeMode.Fill, cx, cy, CompassRadius * 0.4f, !centreLit ? HudOffColor : _firefightMode ? CapturedColor : litColor);
    }

    /// <summary>Gold ring outside the escape meter that drains as the active powerup's time runs out.</summary>
    private void DrawPowerupMeter(RenderContext context, float cx, float cy)
    {
        if (!SnapAimActive)
            return;
        var remaining = (_snapAimUntil - _clock) / PowerupSystem.SnapAimSeconds;
        DrawProgressArc(context, cx, cy, CompassRadius + 20, Math.Clamp(remaining, 0f, 1f), PowerupColor);
    }

    /// <summary>Gold tile: a black target reticle for snap aim, a black drone box with rotors for the drone.</summary>
    private static void DrawPowerupIcon(RenderContext context, float x, float y, float size, PowerupKind kind)
    {
        context.Rectangle(ShapeMode.Fill, x, y, size, size, PowerupColor);
        float cx = x + size / 2f, cy = y + size / 2f;
        if (kind == PowerupKind.Drone)
        {
            var h = size * 0.17f;
            context.Rectangle(ShapeMode.Fill, cx - h, cy - h, h * 2, h * 2, PowerupMarkColor);
            foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
            {
                var rx = cx + sx * size * 0.3f;
                var ry = cy + sy * size * 0.3f;
                context.Line(cx + sx * h, cy + sy * h, rx, ry, PowerupMarkColor);
                DrawRing(context, rx, ry, size * 0.1f, PowerupMarkColor);
            }
            return;
        }
        if (kind == PowerupKind.ExitRevealer)
        {
            // Open door: frame, dark opening, and a swung-open leaf with a knob.
            float l = x + size * 0.22f, rgt = x + size * 0.78f, t = y + size * 0.14f, b = y + size * 0.86f;
            context.Rectangle(ShapeMode.Fill, l, t, rgt - l, b - t, PowerupMarkColor);
            var leafR = l + (rgt - l) * 0.45f;
            context.Rectangle(ShapeMode.Fill, leafR, t + size * 0.06f, rgt - leafR - size * 0.06f, b - t - size * 0.06f, PowerupColor);
            context.Line(l, t, leafR, t + size * 0.06f, PowerupColor);
            context.Line(l, b, leafR, b, PowerupColor);
            context.Circle(ShapeMode.Fill, leafR + size * 0.06f, cy + size * 0.04f, MathF.Max(1.5f, size * 0.05f), PowerupMarkColor);
            return;
        }
        var r = size * 0.27f;
        DrawRing(context, cx, cy, r, PowerupMarkColor);
        DrawRing(context, cx, cy, r - 1, PowerupMarkColor);
        context.Line(cx - size * 0.42f, cy, cx + size * 0.42f, cy, PowerupMarkColor);
        context.Line(cx, cy - size * 0.42f, cx, cy + size * 0.42f, PowerupMarkColor);
        context.Circle(ShapeMode.Fill, cx, cy, MathF.Max(1.5f, size * 0.06f), PowerupMarkColor);
    }

    /// <summary>Banked powerups: left slot (left Ctrl) sits left of the counts, right slot (right Ctrl) to their right.</summary>
    private void DrawPowerupSlots(RenderContext context, float leftEdge, float rightEdge, float y)
    {
        const float size = 44;
        for (var i = 0; i < _slots.Length; i++)
        {
            var x = i == 0 ? leftEdge - size : rightEdge;
            if (_slots[i] is { } slotKind)
                DrawPowerupIcon(context, x, y, size, slotKind);
            else
                context.Rectangle(ShapeMode.Stroke, x, y, size, size, HudOffColor);
            context.DrawString(i == 0 ? "L-CTRL" : "R-CTRL", x - 2, y + size + 4, HudOffColor);
        }
    }

    /// <summary>Subtle magenta progress ring around the compass; fills while standing still and turns solid when a ping is armed.</summary>
    private void DrawPingMeter(RenderContext context, float cx, float cy)
    {
        var r = CompassRadius + 12;
        var progress = Math.Clamp(_stillTime / ArmSeconds, 0f, 1f);
        var armed = progress >= 1f;
        var color = armed ? PingColor : PingMeterColor;
        DrawProgressArc(context, cx, cy, r, progress, color);
    }

    /// <summary>Clockwise-from-top arc, 3px wide (three concentric 1px strokes).</summary>
    private static void DrawProgressArc(RenderContext context, float cx, float cy, float r, float progress, Color color)
    {
        const int segs = 96;
        var count = (int)(segs * progress);
        for (var i = 0; i < count; i++)
        {
            var a0 = -MathF.PI / 2 + 2 * MathF.PI * i / segs;
            var a1 = -MathF.PI / 2 + 2 * MathF.PI * (i + 1) / segs;
            for (var w = -1; w <= 1; w++)
            {
                var rr = r + w;
                context.Line(cx + MathF.Cos(a0) * rr, cy + MathF.Sin(a0) * rr, cx + MathF.Cos(a1) * rr, cy + MathF.Sin(a1) * rr, color);
            }
        }
    }

    /// <summary>Red ring outside the ping meter: progress of the nearest-to-escaping captured hostage's minimum escape time.</summary>
    private void DrawEscapeMeter(RenderContext context, float cx, float cy)
    {
        var captured = _hostages.Where(h => h.IsCaptured && h.EscapeProgress < 1f).ToList();
        if (captured.Count == 0)
            return;
        var r = CompassRadius + 16;
        DrawProgressArc(context, cx, cy, r, captured.Max(h => h.EscapeProgress), CapturedColor);
    }

    /// <summary>Middle ring of the compass: lights the quadrant of the nearest enemy, yellow (far) to red (close).</summary>
    private void DrawHostileIndicator(RenderContext context, float cx, float cy)
    {
        const float maxRange = 12f; // tiles; enemies farther than this aren't detected, at this distance the indicator is yellow
        Enemy? nearest = null;
        var best = float.MaxValue;
        foreach (var e in Alive)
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
        for (var ei = 0; ei < _enemies.Count; ei++)
        {
            var e = _enemies[ei];
            var ex = e.X * TileSize - cam.X;
            var ey = e.Y * TileSize - cam.Y;

            var enemyVisible = _revealEnemies || EnemyPinged(ei) || _hostages.Any(h => h.IsCaptured && h.Captor == e) || _fog.IsVisible((int)e.X, (int)e.Y)
                || (_droneRevealUntil.TryGetValue(e, out var droneUntil) && droneUntil > _clock);

            if (e.IsDead)
            {
                if (enemyVisible)
                    context.Circle(ShapeMode.Fill, ex, ey, _player.Radius * TileSize, BodyColor);
                continue;
            }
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
        var live = Alive;
        var level = live.Count == 0 ? 0f : live.Max(e => e.Awareness);
        const float w = 240, h = 10;
        var x = (vw - w) / 2f;
        var y = vh - HudHeight + 8;
        context.Rectangle(ShapeMode.Fill, x - 2, y - 2, w + 4, h + 4, HudBackColor);
        if (level > 0)
            context.Rectangle(ShapeMode.Fill, x, y, w * level, h, level >= 1f ? FacingColor : AlertColor);
    }

    /// <summary>Top-left of the viewport in world pixels: follows the player, clamped to the map; centred if the map is smaller than the window.</summary>
    private Vector2 CameraOffset()
    {
        return new Vector2(
            Axis(_player.X * TileSize, _map.Width * TileSize, Window.Size.Width),
            Axis(_player.Y * TileSize, _map.Height * TileSize, Window.Size.Height - HudHeight));

        static float Axis(float target, float worldSize, float viewSize)
        {
            if (worldSize <= viewSize)
                return -(viewSize - worldSize) / 2f;
            return Math.Clamp(target - viewSize / 2f, 0, worldSize - viewSize);
        }
    }

    private bool AllRescued => _hostages.Count > 0 && _hostages.All(h => h.IsFollowing);
    private bool HasCapturedHostage => _hostages.Any(h => h.IsCaptured);

    private int HostageTotal => HostageCount + _extraHostages;
    private const int FirefightStartGuards = 10;
    private int FirefightGuards => FirefightStartGuards + _round - 1;
    private int ExtraEnemies => _firefightMode
        ? Math.Max(0, FirefightGuards - _enemyOptions.PatrolCount * _enemyOptions.EnemiesPerPatrol)
        : _extraGuards;

    private void DrawReticle(RenderContext context)
    {
        var m = Mouse.GetPosition();
        const float r = 10, gap = 4, len = 8;
        var e = 0f;
        var snapColor = ReticleColor;
        if (!_menuOpen && !_dialogOpen)
        {
            var cam = CameraOffset();
            if (SnapAimActive && SnapTarget() is { } snap)
            {
                m = new Vector2(snap.X * TileSize - cam.X, snap.Y * TileSize - cam.Y);
                snapColor = new Color(255, 200, 40, 255);
            }
            else
                e =  AimSpread((m.X + cam.X) / TileSize, (m.Y + cam.Y) / TileSize) * TileSize;
        }
        DrawRing(context, m.X, m.Y, r + e, snapColor);
        context.Line(m.X - r - len - e, m.Y, m.X - gap - e, m.Y, snapColor);
        context.Line(m.X + gap + e, m.Y, m.X + r + len + e, m.Y, snapColor);
        context.Line(m.X, m.Y - r - len - e, m.X, m.Y - gap - e, snapColor);
        context.Line(m.X, m.Y + gap + e, m.X, m.Y + r + len + e, snapColor);
    }

    private void DrawStartMenu(RenderContext context, int vw, int vh)
    {
        context.Rectangle(ShapeMode.Fill, 0, 0, vw, vh, new Color(0, 0, 0, 200));
        const int w = 560, h = 286;
        var x = (vw - w) / 2;
        var y = (vh - h) / 2;
        context.Rectangle(ShapeMode.Fill, x, y, w, h, new Color(20, 20, 30, 240));
        context.Rectangle(ShapeMode.Stroke, x, y, w, h, Color.White);
        context.DrawString("HRT", x + 20, y + 16, Color.White);

        _normalBox = new Rectangle(x + 20, y + 60, w - 40, 44);
        _firefightBox = new Rectangle(x + 20, y + 116, w - 40, 44);
        _rangeBox = new Rectangle(x + 20, y + 172, w - 40, 44);
        context.Rectangle(ShapeMode.Fill, _normalBox.X, _normalBox.Y, _normalBox.Width, _normalBox.Height, new Color(40, 130, 60));
        context.DrawString("[1] CSAR - combat search and rescue (Enter / Space)", _normalBox.X + 14, _normalBox.Y + 12, Color.White);
        context.Rectangle(ShapeMode.Fill, _firefightBox.X, _firefightBox.Y, _firefightBox.Width, _firefightBox.Height, new Color(50, 50, 70));
        context.DrawString($"[2] Firefight ({FirefightStartGuards} guards, +1 each round, no hostages)", _firefightBox.X + 14, _firefightBox.Y + 12, Color.White);
        context.Rectangle(ShapeMode.Fill, _rangeBox.X, _rangeBox.Y, _rangeBox.Width, _rangeBox.Height, new Color(50, 50, 70));
        context.DrawString("[3] Shooting range (no guards or hostages)", _rangeBox.X + 14, _rangeBox.Y + 12, Color.White);
        context.DrawString("Press M during play to return here. Esc quits.", x + 20, y + 236, Color.Gray);
    }

    private void DrawCounters(RenderContext context, int vh)
    {
        var bandTop = vh - HudHeight;
        var cx = Window.Size.Width / 2f;

        if (_rangeMode)
        {
            var lines = new[] { $"Targets hit: {_targetHits}", $"Shots: {_shots}  Missed: {_targetMisses}" };
            context.Rectangle(ShapeMode.Fill, 6, bandTop + 12, 190, 48, HudBackColor);
            for (var i = 0; i < lines.Length; i++)
                context.DrawString(lines[i], 12, bandTop + 18 + i * 20, Color.White);
            return;
        }

        if (_firefightMode)
        {
            var fy = bandTop + (HudHeight - 42f) / 2f;
            const float fgap = CompassRadius + 40;
            context.DrawString($"ROUND {_round}  GUARDS", cx + fgap, fy - 16, AlertColor);
            DrawBigText(context, $"{Alive.Count}", cx + fgap, fy, 42f, AlertColor, rightAlign: false);
            DrawPowerupSlots(context, cx - fgap - 16, cx + fgap + 110, fy);
            var fscore = new[] { $"Wins: {_wins}", $"Losses: {_losses}" };
            var fsx = Window.Size.Width - 156;
            context.Rectangle(ShapeMode.Fill, fsx, bandTop + 12, 150, 48, HudBackColor);
            for (var i = 0; i < fscore.Length; i++)
                context.DrawString(fscore[i], fsx + 6, bandTop + 18 + i * 20, Color.White);
            return;
        }

        var found = _hostages.Count(h => h.IsFollowing);
        var hostageText = $"{found}/{_hostages.Count}";
        var guardText = $"{Alive.Count}";
        const float gap = CompassRadius + 40;
        const float digitH = 42;
        var y = bandTop + (HudHeight - digitH) / 2f;

        context.DrawString("HOSTAGES", cx - gap - TextWidth(hostageText, digitH), y - 16, HudLitColor);
        DrawBigText(context, hostageText, cx - gap, y, digitH, HudLitColor, rightAlign: true);
        context.DrawString("GUARDS", cx + gap, y - 16, AlertColor);
        DrawBigText(context, guardText, cx + gap, y, digitH, AlertColor, rightAlign: false);
        if (_clock < _guardAlertUntil && (int)(_clock * 6) % 2 == 0)
        {
            var ax = cx + gap + Math.Max(TextWidth(guardText, digitH), 80f) + 4;
            var bar = digitH * 0.14f;
            context.Rectangle(ShapeMode.Fill, ax, y, bar, digitH * 0.65f, Color.Yellow);
            context.Rectangle(ShapeMode.Fill, ax, y + digitH - bar, bar, bar, Color.Yellow);
        }
        var hostageLeft = cx - gap - Math.Max(TextWidth(hostageText, digitH), 80f);
        var guardRight = cx + gap + Math.Max(TextWidth(guardText, digitH), 80f);
        DrawPowerupSlots(context, hostageLeft - 16, guardRight + 16, y);

        var score = new[] { $"Wins: {_wins}", $"Losses: {_losses}" };
        var sx = Window.Size.Width - 156;
        context.Rectangle(ShapeMode.Fill, sx, bandTop + 12, 150, 48, HudBackColor);
        for (var i = 0; i < score.Length; i++)
            context.DrawString(score[i], sx + 6, bandTop + 18 + i * 20, Color.White);
    }

    // Seven-segment bit masks (a=top, b=top-right, c=bottom-right, d=bottom, e=bottom-left, f=top-left, g=middle).
    private static readonly byte[] DigitSegments = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };

    private static float CharWidth(char c, float h) => c == '/' ? h * 0.45f : h * 0.55f;

    private static float TextWidth(string text, float h) => text.Sum(c => CharWidth(c, h) + h * 0.15f) - h * 0.15f;

    private static void DrawBigText(RenderContext context, string text, float x, float y, float h, Color color, bool rightAlign)
    {
        if (rightAlign)
            x -= TextWidth(text, h);

        foreach (var c in text)
        {
            var w = CharWidth(c, h);
            var t = h * 0.14f;
            if (c == '/')
                context.Line(x + w, y, x, y + h, color);
            else if (char.IsDigit(c))
            {
                var m = DigitSegments[c - '0'];
                var half = h / 2f;
                if ((m & 0x01) != 0) context.Rectangle(ShapeMode.Fill, x, y, w, t, color);
                if ((m & 0x02) != 0) context.Rectangle(ShapeMode.Fill, x + w - t, y, t, half, color);
                if ((m & 0x04) != 0) context.Rectangle(ShapeMode.Fill, x + w - t, y + half, t, half, color);
                if ((m & 0x08) != 0) context.Rectangle(ShapeMode.Fill, x, y + h - t, w, t, color);
                if ((m & 0x10) != 0) context.Rectangle(ShapeMode.Fill, x, y + half, t, half, color);
                if ((m & 0x20) != 0) context.Rectangle(ShapeMode.Fill, x, y, t, half, color);
                if ((m & 0x40) != 0) context.Rectangle(ShapeMode.Fill, x, y + half - t / 2f, w, t, color);
            }
            x += w + h * 0.15f;
        }
    }


    private void OpenRoundDialog(bool won, bool friendlyFire = false)
    {
        _lastWon = won;
        _friendlyFire = friendlyFire;
        EventLog.Write(_clock, $"Level ended: {(won ? "WIN" : "LOSS")} (seed {_seed})", _player.X, _player.Y);
        // Guards grow every second round, matching the original (round - 1) / 2 rule.
        _guardIncreaseDue = won && _round / 2 > (_round - 1) / 2;
        _addHostage = !_firefightMode;
        _addGuard = true;
        _dialogOpen = true;
    }

    private void StartNextRound()
    {
        if (_lastWon)
        {
            _round++;
            if (_addHostage) _extraHostages++;
            if (_guardIncreaseDue && _addGuard) _extraGuards++;
        }
        _dialogOpen = false;
        Regenerate();
    }

    private void DrawRoundDialog(RenderContext context, int vw, int vh)
    {
        context.Rectangle(ShapeMode.Fill, 0, 0, vw, vh, new Color(0, 0, 0, 170));
        const int w = 560, h = 250;
        var x = (vw - w) / 2;
        var y = (vh - h) / 2;
        context.Rectangle(ShapeMode.Fill, x, y, w, h, new Color(20, 20, 30, 240));
        context.Rectangle(ShapeMode.Stroke, x, y, w, h, Color.White);
        context.DrawString(_lastWon ? $"Round {_round} won!" : _friendlyFire ? "Round lost - friendly fire: you shot a hostage" : "Round lost", x + 20, y + 16, _friendlyFire ? new Color(255, 80, 80) : Color.White);

        _hostageBox = _guardBox = Rectangle.Empty;
        if (_firefightMode)
            context.DrawString(_lastWon ? $"Guards: {FirefightGuards} -> {FirefightGuards + 1}" : $"Guards: {FirefightGuards}", x + 20, y + 60, Color.White);
        else if (_lastWon)
        {
            _hostageBox = new Rectangle(x + 20, y + 60, w - 40, 36);
            DrawToggle(context, _hostageBox, true, _addHostage, "H",
                $"Hostages: {HostageTotal} -> {HostageTotal + (_addHostage ? 1 : 0)}");
            _guardBox = new Rectangle(x + 20, y + 106, w - 40, 36);
            DrawToggle(context, _guardBox, _guardIncreaseDue, _addGuard, "G",
                _guardIncreaseDue
                    ? $"Guards: {Alive.Count} -> {Alive.Count + (_addGuard ? 1 : 0)}"
                    : $"Guards: {Alive.Count} (no increase this round)");
            context.DrawString("Checked = add one more (click or press the key to toggle)", x + 20, y + 150, Color.Gray);
        }
        else
            context.DrawString($"Hostages: {HostageTotal}   Guards: {Alive.Count}", x + 20, y + 60, Color.White);

        _startBox = new Rectangle(x + w - 240, y + h - 56, 220, 40);
        context.Rectangle(ShapeMode.Fill, _startBox.X, _startBox.Y, _startBox.Width, _startBox.Height, new Color(40, 130, 60));
        context.DrawString("Start (Enter / Space)", _startBox.X + 14, _startBox.Y + 10, Color.White);
    }

    private static void DrawToggle(RenderContext context, Rectangle r, bool enabled, bool on, string key, string text)
    {
        var fg = enabled ? Color.White : Color.Gray;
        context.Rectangle(ShapeMode.Fill, r.X, r.Y, r.Width, r.Height, new Color(50, 50, 70));
        context.Rectangle(ShapeMode.Stroke, r.X + 8, r.Y + 7, 22, 22, fg);
        if (enabled && on)
            context.Rectangle(ShapeMode.Fill, r.X + 12, r.Y + 11, 14, 14, new Color(80, 220, 110));
        context.DrawString(enabled ? $"[{key}] {text}" : text, r.X + 42, r.Y + 8, fg);
    }
    private void Regenerate()
    {
        var config = CreateConfig();
        _seed = config.Seed;
        _nextSeed = null;
        _map = MazeGenerator.Generate(config.Seed, config.Maze);
        _player = Player.SpawnRandom(_map, _seed);
        _exit = LevelExit.Place(_map, _seed, (int)_player.X, (int)_player.Y);
        _hostages = _rangeMode || _firefightMode ? Array.Empty<Hostage>() : HostageSystem.Place(_map, _seed, HostageTotal, (int)_player.X, (int)_player.Y);
        _enemies.Clear();
        _pendingSpawns.Clear();
        _guardAlertUntil = 0;
        _exitedHostages.Clear();
        if (!_rangeMode)
            _enemies.AddRange(EnemySystem.Spawn(_map, _seed, _enemyOptions, _player.X, _player.Y, ExtraEnemies));
        _targets.Clear();
        _nextTargetAt = _clock + 1f;
        ResetPing();
        _snapAimUntil = 0;
        _droneActive = false;
        _droneSeen.Clear();
        _droneRevealUntil.Clear();
        var reserved = new List<(int X, int Y)> { ((int)_player.X, (int)_player.Y), (_exit.X, _exit.Y) };
        var snapAims = _rangeMode ? Array.Empty<Powerup>()
            : PowerupSystem.Place(_map, _seed, PowerupKind.SnapAim, PowerupSystem.DefaultSnapAimCount, reserved);
        reserved.AddRange(snapAims.Select(p => (p.X, p.Y)));
        var drones = _rangeMode ? Array.Empty<Powerup>()
            : PowerupSystem.Place(_map, _seed, PowerupKind.Drone, PowerupSystem.DefaultDroneCount, reserved);
        reserved.AddRange(drones.Select(p => (p.X, p.Y)));
        var revealers = _rangeMode || _firefightMode ? Array.Empty<Powerup>()
            : PowerupSystem.Place(_map, _seed, PowerupKind.ExitRevealer, PowerupSystem.DefaultExitRevealerCount, reserved);
        _exitRevealed = false;
        _powerups = snapAims.Concat(drones).Concat(revealers).ToList();
        _fog = new FogOfWar(_map, config.VisionRadius);
        _fog.Update(_player.X, _player.Y);
    }
}
