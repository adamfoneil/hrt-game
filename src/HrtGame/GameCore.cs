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

internal partial class GameCore : Game
{
    private const int TileSize = 24;
    private const float PlayerSpeed = 6f; // tiles per second

    private static readonly Color FloorColor = new(214, 208, 190);
    private static readonly Color WallColor = new(70, 76, 90);
    private static readonly Color MemoryLineColor = new(96, 106, 130);
    private static readonly Color PlayerColor = new(52, 120, 220);
    private static readonly Color OtherPlayerColor = new(60, 200, 190);
    private static readonly Color DeadColor = new(90, 90, 90);
    private static readonly Color FacingColor = new(220, 40, 40);

    private const int HostageCount = HostageSystem.DefaultHostageCount;
    private const float ProximityRadius = HostageSystem.DefaultProximityRadius;
    private const float CompassRadius = 40f;
    private const float CompassShakeSeconds = 0.15f;
    private const float CompassShakePixels = 6f;
    private float _compassShakeUntil;
    private const float EnemyFireFlashSeconds = 0.5f;
    private static readonly Color EnemyFireColor = new(255, 0, 0);
    private readonly Dictionary<CompassDirection, float> _fireFlashUntil = new();
    private const int HudHeight = 130;

    private static readonly Color HostageColor = new(30, 200, 70);
    private static readonly Color ExitColor = new(40, 110, 255);
    private static readonly Color CapturedColor = new(235, 40, 40);
    private static readonly Color FirefightFarColor = new(240, 210, 40);
    private bool _showHostages;
    private bool _dialogOpen;
    private bool _lastWon;
    private bool _friendlyFire;
    private bool _addHostage = true;
    private bool _addGuard = true;
    private Rectangle _hostageBox, _guardBox, _startBox;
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

    private static readonly Color PingColor = new(255, 0, 255);
    private static readonly Color TrapPingColor = new(255, 30, 30);
    private const float TrapRingSpeed = 8f; // tiles per second; slow enough to span the warning sound
    private const float TrapRingMaxRadius = 30f; // tiles
    private Vector2? _trapRingAt;
    private float _trapRingStart;
    private static readonly Color PingMeterColor = new(255, 0, 255, 110);

    private static readonly Color PowerupColor = new(255, 190, 0);
    private static readonly Color PowerupMarkColor = new(0, 0, 0);

    private const float DroneSize = 15f; // pixels
    private static readonly Color DroneColor = new(150, 150, 150);

    private static readonly Color TargetColor = new(240, 240, 240);
    private static readonly Color TargetRingColor = new(220, 40, 40);
    private static readonly Color ReticleColor = new(255, 255, 255, 230);
    private static readonly Color TracerColor = new(255, 230, 120, 220);

    private static readonly Color ArmorHullColor = new(90, 100, 70);
    private static readonly Color ArmorTurretColor = new(60, 70, 50);
    private static readonly Color RocketBodyColor = new(210, 210, 210);
    private static readonly Color RocketFlameColor = new(255, 140, 20);
    private readonly List<(Vector2 At, float Start)> _explosions = new();
    private AudioClip _playerShot = null!;
    private AudioClip _guardShot = null!;
    private AudioClip _acquireSound = null!;
    private AudioClip[] _alertSounds = Array.Empty<AudioClip>();
    private AudioClip[] _powerupSounds = Array.Empty<AudioClip>();
    private AudioClip[] _spawnSounds = Array.Empty<AudioClip>();
    private AudioClip[] _tankAttackSounds = Array.Empty<AudioClip>();
    private AudioClip _tankDestroyed = null!;
    private AudioClip _rocketAttack = null!;
    private AudioClip _enemyDied = null!;
    private AudioClip _playerHit = null!;
    private AudioClip[] _hostageDiedSounds = Array.Empty<AudioClip>();
    private const float GuardDeathDelaySeconds = 0f;
    private readonly List<float> _deathSoundsAt = new();
    private AudioClip _levelExit = null!;
    private readonly Random _sfxRng = new();
    private AudioClip _escapeAlarm = null!;
    private AudioClip _successSound = null!;
    private AudioClip _pingSound = null!;
    private AudioClip _trapSound = null!;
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
    private Rectangle _normalBox, _firefightBox, _rangeBox, _levelDownBox, _levelUpBox;
    private int _startLevel = 1;
    private const int MaxStartLevel = 99;
    private Vector2? _tracerEnd;
    private float _tracerUntil;
    private float _guardAlertUntil;
    private bool _showAwareness = true;
    private bool _revealEnemies;
    private InputCommands _pendingCommands;

    // Either a local simulation stepped directly (single-player) or a client of a host (hosting or joining a game).
    private readonly GameSimulation? _sim;
    private GameClient? _client;
    private Action<float>? _pump;
    private int _myId;
    private IReadOnlyList<GameEvent> _events = Array.Empty<GameEvent>();
    private int _lastTick = -1;
    private float _sinceSnapshot;
    private float _accumulator;
    private const int MaxStepsPerFrame = 5;

    // The client only ever sees the world through the latest snapshot.
    private WorldSnapshot _snap = null!;
    private TileMap _map = null!;
    private int _mapGeneration = -1;
    private EnemyOptions _enemyOptions = null!;
    private readonly PlayerStealthOptions _stealthOptions = new();
    private LevelSnapshot _level => _snap.Level;
    private PlayerSnapshot _ps => _snap.Players.FirstOrDefault(p => p.Id == _myId) ?? _snap.Players[0];
    private LevelExit _exit => _level.Exit;
    private IReadOnlyList<HostageSnapshot> _hostages => _snap.Hostages;
    private IReadOnlyList<EnemySnapshot> _enemies => _snap.Enemies;
    private IReadOnlyList<EnemySnapshot> Alive => _snap.Enemies.Where(e => !e.IsDead).ToList();
    private IReadOnlyList<Powerup> _powerups => _snap.Powerups;
    private IReadOnlyList<TargetSnapshot> _targets => _snap.Targets;
    private float _clock => _snap.Time;
    private int _round => _level.Round;
    private int _seed => _level.Seed;
    private bool _rangeMode => _level.Mode == GameMode.Range;
    private bool _firefightMode => _level.Mode == GameMode.Firefight;
    private bool HasCapturedHostage => _hostages.Any(h => h.IsCaptured);
    private bool SnapAimActive => _ps.SnapAimRemaining > 0f;
    private float ArmSeconds => _level.ArmSeconds;
    private int HostageTotal => _level.HostageTotal;
    private int FirefightGuards => _level.FirefightGuards;
    private const int FirefightStartGuards = GameSimulation.FirefightStartGuards;
    private bool _stealth => _ps.Stealth;
    private float _pingRadius => _ps.PingRadius;
    private float _pingCharge => _ps.PingCharge;
    private IReadOnlyList<PowerupKind?> _slots => _ps.Slots;
    private bool _exitRevealed => _ps.ExitRevealed;
    private bool _guardIncreaseDue => _level.GuardIncreaseDue;
    private int _wins => _snap.Score.Wins;
    private int _losses => _snap.Score.Losses;
    private int _shots => _ps.Shots;
    private int _targetHits => _ps.TargetHits;
    private int _targetMisses => _ps.TargetMisses;

    // Player position blended between the last two simulation ticks so motion is smooth at any frame rate.
    private float _alpha = 1f;
    private float ViewX => _predictor is { Active: true } ? _predictor.View(_predictAlpha).X : _ps.PrevX + (_ps.X - _ps.PrevX) * _alpha;
    private float ViewY => _predictor is { Active: true } ? _predictor.View(_predictAlpha).Y : _ps.PrevY + (_ps.Y - _ps.PrevY) * _alpha;

    // Joining clients move their own player immediately and let the host's snapshots correct it.
    private MovementPredictor? _predictor;
    private float _inputAccumulator;
    private float _predictAlpha;
    private FogOfWar _fog = null!; // client-side visibility and explored memory, drawn from the player's position
    private readonly float _visionRadius;
    private readonly MazeOptions _options;
    private int _smokeFramesLeft = -1; // >= 0 in --smoke mode: quit after this many drawn frames

    public bool SmokeTest
    {
        init => _smokeFramesLeft = value ? 30 : -1;
    }

    public GameCore(int? seed, MazeOptions options, float visionRadius)
    {
        _visionRadius = visionRadius;
        _options = options;
        _sim = new GameSimulation(new GameConfig(seed ?? Random.Shared.Next(), options, GameMode.Csar, Difficulty.Normal, 1, 0, 0, visionRadius));
        Sync();
    }

    protected override void Initialize(IContentProvider content)
    {
        Window.Mode.SetWindowed(1280, 800, true);
        _playerShot = content.Load<AudioClip>(Path.Combine(AppContext.BaseDirectory, "assets", "weapon", "rifle1-burst.wav"))!;
        _guardShot = content.Load<AudioClip>(Path.Combine(AppContext.BaseDirectory, "assets", "weapon", "rifle2-burst.wav"))!;
        _runSteps = LoadSteps(content, "run").Take(2).ToArray();
        _powerupSounds = LoadAssets(content, "powerup-activated-01.wav", "powerup-activated-02.wav", "powerup-activated-03.wav");
        _alertSounds = LoadAssets(content, "enemy-alert-01.wav", "enemy-alert-02.wav");
        _spawnSounds = LoadAssets(content, "enemy-spawned-01.wav", "enemy-spawned-02.wav");
        _enemyDied = LoadAsset(content, "enemy-died-01.wav");
        _playerHit = LoadAsset(content, "player-hit.wav");
        _hostageDiedSounds = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "assets"), "hostage-died*.wav")
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f => content.Load<AudioClip>(f)!).ToArray();
        _levelExit = LoadAsset(content, "level-exit.wav");
        _acquireSound = LoadAsset(content, "acquire.wav");
        _escapeAlarm = LoadAsset(content, "alarm2.wav");
        _successSound = LoadAsset(content, "success.wav");
        _pingSound = LoadAsset(content, "ping1.wav");
        _trapSound = LoadAsset(content, "enemy-ping.wav");
        _tankAttackSounds = LoadAssets(content, "tank-attack-01.wav", "tank-attack-02.wav", "tank-attack-03.wav");
        _tankDestroyed = LoadAsset(content, "tank-destroyed.wav");
        _rocketAttack = LoadAsset(content, "rocket-attack.wav");
        _walkSteps = LoadSteps(content, "walk");
        ResetView();
    }

    private static AudioClip[] LoadAssets(IContentProvider content, params string[] files) =>
        files.Select(f => LoadAsset(content, f)).ToArray();

    private void PlayRandom(AudioClip[] clips)
    {
        if (clips.Length > 0)
            PlayShot(clips[_sfxRng.Next(clips.Length)]);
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
        if (_snap is null)
        {
            if (e.KeyCode == KeyCode.Escape)
            {
                if (_connecting)
                    CancelJoin("Cancelled.");
                else
                    Quit();
            }
            return;
        }

        if (_screen != Screen.None)
        {
            HandleLobbyKey(e);
            return;
        }

        if (HandleHostKey(e))
            return;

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
            else if (e.KeyCode == KeyCode.Up)
                _startLevel = Math.Min(MaxStartLevel, _startLevel + 1);
            else if (e.KeyCode == KeyCode.Down)
                _startLevel = Math.Max(1, _startLevel - 1);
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
            ToggleFullScreen();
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
            Send(new SetDifficultyCommand((Difficulty)(((int)_level.Difficulty + 1) % 3)));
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

    private Rectangle FullScreenButton => new(8, ViewHeight - 40, 32, 32);

    private void ToggleFullScreen()
    {
        if (Window.IsBorderlessFullScreen)
            Window.Mode.SetWindowed(960, 640, true);
        else
            Window.Mode.SetBorderlessFullScreen();
    }

    private void DrawFullScreenButton(RenderContext context)
    {
        var b = FullScreenButton;
        context.Rectangle(ShapeMode.Fill, b.X, b.Y, b.Width, b.Height, new Color(30, 30, 40, 220));
        context.Rectangle(ShapeMode.Stroke, b.X, b.Y, b.Width, b.Height, Color.White);
        // Corner brackets: pointing outward when windowed, inward when fullscreen.
        const int m = 7, a = 7;
        var l = b.X + m; var t = b.Y + m; var r = b.Right - m; var bt = b.Bottom - m;
        if (Window.IsBorderlessFullScreen)
        {
            l += 3; t += 3; r -= 3; bt -= 3;
        }
        context.Line(l, t, l + a, t, Color.White);
        context.Line(l, t, l, t + a, Color.White);
        context.Line(r, t, r - a, t, Color.White);
        context.Line(r, t, r, t + a, Color.White);
        context.Line(l, bt, l + a, bt, Color.White);
        context.Line(l, bt, l, bt - a, Color.White);
        context.Line(r, bt, r - a, bt, Color.White);
        context.Line(r, bt, r, bt - a, Color.White);
    }

    protected override void MousePressed(MouseButtonEventArgs e)
    {
        if (_snap is null)
            return;
        if (e.Button != MouseButton.Left)
            return;
        var p = ToView(e.Position);
        if (FullScreenButton.Contains((int)p.X, (int)p.Y))
        {
            ToggleFullScreen();
            return;
        }
        if (_screen != Screen.None)
        {
            HandleLobbyClick(new Point((int)p.X, (int)p.Y));
            return;
        }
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
            else if (_levelDownBox.Contains((int)p.X, (int)p.Y))
                _startLevel = Math.Max(1, _startLevel - 1);
            else if (_levelUpBox.Contains((int)p.X, (int)p.Y))
                _startLevel = Math.Min(MaxStartLevel, _startLevel + 1);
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

    /// <summary>Takes the latest snapshot and rebuilds the local map when the host has generated a new level.</summary>
    private void Sync()
    {
        var latest = _client is null ? _sim!.GetSnapshot() : _client.Latest;
        if (latest is null)
            return;
        _snap = latest;
        if (_client?.PlayerId is { } id)
            _myId = id;
        _enemyOptions = EnemyOptions.For(_level.Difficulty);
        if (_level.Generation != _mapGeneration)
        {
            _mapGeneration = _level.Generation;
            _map = MazeGenerator.Generate(_level.Seed, _level.Maze);
            _fog = new FogOfWar(_map, _level.VisionRadius);
            _fog.Update(_ps.X, _ps.Y);
            _predictor?.Reset(_map, _ps.X, _ps.Y);
            _guardAlertUntil = 0;
            _tracerEnd = null;
            _alpha = 1f;
            // Somebody else may have started the next round or a new game.
            if (_client is not null)
                _dialogOpen = false;
        }
    }

    private void ResetView()
    {
        Sync();
        if (_snap is null)
            return;
        _fog = new FogOfWar(_map, _visionRadius);
        _fog.Update(_ps.X, _ps.Y);
        _guardAlertUntil = 0;
        _tracerEnd = null;
        _alpha = 1f;
        _accumulator = 0;
        _pendingCommands = InputCommands.None;
    }

    private void Send(GameCommand command)
    {
        if (_client is not null)
            _client.SendCommand(command);
        else
            _sim!.Handle(command);
    }

    private void StartGame(bool range, bool firefight = false)
    {
        var mode = range ? GameMode.Range : firefight ? GameMode.Firefight : GameMode.Csar;
        // Apply the per-round growth rules as if levels 1..N-1 were all won: +1 hostage each round, +1 guard every second round.
        var level = range ? 1 : _startLevel;
        var extraHostages = mode == GameMode.Csar ? level - 1 : 0;
        var extraGuards = mode == GameMode.Csar ? (level - 1) / 2 : 0;
        Send(new StartGameCommand(new GameConfig(Random.Shared.Next(), _options, mode, _level.Difficulty, level, extraHostages, extraGuards, _visionRadius)));
        _menuOpen = false;
        _dialogOpen = false;
        ResetView();
    }

    private void Regenerate()
    {
        Send(new RegenerateCommand());
        ResetView();
    }

    private void StartNextRound()
    {
        Send(new StartNextRoundCommand(_addHostage, _addGuard));
        _dialogOpen = false;
        ResetView();
    }

    protected override void Update(float delta)
    {
        if (_client is not null)
        {
            UpdateClient(delta);
            return;
        }

        if (_menuOpen || _dialogOpen || _paused)
        {
            _pendingCommands = InputCommands.None;
            return;
        }

        _accumulator += Math.Min(delta, 0.25f);
        var steps = 0;
        while (_accumulator >= GameSimulation.TickSeconds && !_dialogOpen)
        {
            if (steps == MaxStepsPerFrame)
            {
                _accumulator = 0;
                break;
            }

            var input = ReadInput();
            _sim!.Step(GameSimulation.TickSeconds, steps == 0 ? input : input with { Commands = InputCommands.None });
            if (steps == 0)
                _pendingCommands = InputCommands.None;
            _accumulator -= GameSimulation.TickSeconds;
            steps++;
            if (_sim.Phase != RoundPhase.Playing)
                break;
        }
        Sync();
        _events = _snap.Events;
        _fog.Update(_ps.X, _ps.Y, _ps.Facing, TeammateViews());
        _alpha = Math.Clamp(_accumulator / GameSimulation.TickSeconds, 0f, 1f);

        UpdateFootsteps(_ps.IsMoving);
        HandleEvents();
    }

    /// <summary>Views of the other living players; their fields of view are shared with the local player.</summary>
    private IEnumerable<(float X, float Y, float? Facing)> TeammateViews() =>
        _snap.Players.Where(p => p.Id != _ps.Id && !p.IsDead).Select(p => (p.X, p.Y, (float?)p.Facing));

    private void UpdateClient(float delta)
    {
        // Input goes out every frame (idle while a menu is up) and the host or network is always serviced.
        var idle = _menuOpen || _dialogOpen || _paused || _snap is null || _ps.IsDead;
        var paused = _menuOpen || _dialogOpen || _paused;
        var idleInput = default(PlayerInput) with { Paused = paused };
        if (_predictor is { Active: true } predictor)
        {
            // Fixed-rate sequenced inputs, so the host can tell the client exactly which ones it has applied.
            _inputAccumulator = Math.Min(_inputAccumulator + delta, 0.1f);
            while (_inputAccumulator >= GameSimulation.TickSeconds)
            {
                var input = idle ? idleInput : ReadInput();
                _client!.SendInput(input, predictor.Record(input));
                _pendingCommands = InputCommands.None;
                _inputAccumulator -= GameSimulation.TickSeconds;
            }
            _predictAlpha = _inputAccumulator / GameSimulation.TickSeconds;
        }
        else
        {
            _client!.SendInput(idle ? idleInput : ReadInput());
            _pendingCommands = InputCommands.None;
        }
        _pump!(delta);

        Sync();
        UpdateConnecting(delta);
        if (_client is null || _snap is null)
            return;
        _events = _client.TakeEvents();

        if (_snap.Tick != _lastTick)
        {
            _lastTick = _snap.Tick;
            _sinceSnapshot = 0;
            if (_predictor is { Active: true })
                _predictor.Reconcile(_ps.X, _ps.Y, _ps.InputSeq);
        }
        else
            _sinceSnapshot += delta;
        _predictor?.Decay(delta);
        _alpha = Math.Clamp(_sinceSnapshot / GameSimulation.TickSeconds, 0f, 1f);

        _fog.Update(ViewX, ViewY, _ps.Facing, TeammateViews());
        UpdateFootsteps(_ps.IsMoving);
        HandleEvents();
    }

    private void HandleEvents()
    {
        var guardHeard = false;
        foreach (var ev in _events)
        {
            switch (ev)
            {
                case PlayerFired f:
                    PlayShot(_playerShot);
                    _tracerEnd = new Vector2(f.ToX, f.ToY);
                    _tracerUntil = _clock + 0.06f;
                    _compassShakeUntil = _clock + CompassShakeSeconds;
                    break;
                case GuardFired g:
                    var dx = g.X - _ps.X;
                    var dy = g.Y - _ps.Y;
                    _fireFlashUntil[HostageSystem.QuadrantFor(dx, dy)] = _clock + EnemyFireFlashSeconds;
                    guardHeard |= dx * dx + dy * dy <= GameSimulation.GuardShotHearingRadius * GameSimulation.GuardShotHearingRadius;
                    break;
                case RocketFired:
                    PlayShot(_rocketAttack);
                    break;
                case ArmorDestroyed:
                    PlayShot(_tankDestroyed);
                    break;
                case RocketExploded rx:
                    _explosions.Add((new Vector2(rx.X, rx.Y), _clock));
                    break;
                case ArmorFired af:
                    PlayRandom(_tankAttackSounds);
                    var adx = af.X - _ps.X;
                    var ady = af.Y - _ps.Y;
                    _fireFlashUntil[HostageSystem.QuadrantFor(adx, ady)] = _clock + EnemyFireFlashSeconds;
                    break;
                case DroneDestroyed:
                    guardHeard = true;
                    break;
                case EnemyEngaged:
                    PlayRandom(_alertSounds);
                    break;
                case GuardKilled:
                    _deathSoundsAt.Add(_clock + GuardDeathDelaySeconds);
                    break;
                case HostageRescued:
                    PlayShot(_acquireSound);
                    break;
                case HostageCaptured:
                    PlayShot(_escapeAlarm);
                    break;
                case HostageKilled:
                    PlayRandom(_hostageDiedSounds);
                    break;
                case HostageAtExit:
                    // The last hostage ends the round; level-exit plays instead of the per-hostage sound.
                    if (!_events.Any(e => e is RoundEnded { Won: true }))
                        PlayShot(_successSound);
                    break;
                case PowerupCollected:
                    PlayShot(_powerupSounds[^1]);
                    break;
                case PlayerHit:
                    PlayShot(_playerHit);
                    break;
                case PowerupActivated:
                    PlayRandom(_powerupSounds);
                    break;
                case TrapTriggered t:
                    PlayShot(_trapSound);
                    if (t.PlayerId == _ps.Id)
                    {
                        _trapRingAt = new Vector2(_ps.X, _ps.Y);
                        _trapRingStart = _clock;
                    }
                    break;
                case PingFired:
                    PlayShot(_pingSound);
                    break;
                case PlayerJoined j:
                    ShowNotice($"Player {j.PlayerId + 1} joined");
                    break;
                case PlayerLeft l:
                    ShowNotice($"Player {l.PlayerId + 1} left");
                    break;
                case GuardsRespawned:
                    _guardAlertUntil = _clock + 3f;
                    PlayRandom(_spawnSounds);
                    break;
                case RoundEnded r:
                    if (r.Won)
                        PlayShot(_levelExit);
                    _lastWon = r.Won;
                    _friendlyFire = r.FriendlyFire;
                    _addHostage = !_firefightMode;
                    _addGuard = true;
                    _dialogOpen = true;
                    break;
            }
        }
        if (guardHeard)
            PlayShot(_guardShot);
        // Let the shot be heard before the death sound plays.
        if (_deathSoundsAt.RemoveAll(t => t <= _clock) > 0)
            PlayShot(_enemyDied);
    }


    /// <summary>Samples keyboard and mouse into a camera-independent input; aim is converted to world tiles here.</summary>
    private PlayerInput ReadInput()
    {
        float dx = 0, dy = 0;
        if (Keyboard.IsKeyDown(KeyCode.W)) dy -= 1;
        if (Keyboard.IsKeyDown(KeyCode.S)) dy += 1;
        if (Keyboard.IsKeyDown(KeyCode.A)) dx -= 1;
        if (Keyboard.IsKeyDown(KeyCode.D)) dx += 1;
        var mouse = ToView(Mouse.GetPosition());
        var cam = CameraOffset();
        var commands = _pendingCommands;
        return new PlayerInput(dx, dy, (mouse.X + cam.X) / TileSize, (mouse.Y + cam.Y) / TileSize,
            Keyboard.IsKeyDown(KeyCode.LeftShift) || Keyboard.IsKeyDown(KeyCode.RightShift), commands);
    }

    private static void PlayShot(AudioClip clip)
    {
        clip.Stop();
        clip.Rewind();
        clip.Play();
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
        if (_smokeFramesLeft == 0)
        {
            Console.WriteLine("SMOKE OK");
            Quit();
            return;
        }
        if (_smokeFramesLeft > 0)
            _smokeFramesLeft--;

        context.Clear(0, 0, 0, 255);
        if (_snap is null)
        {
            DrawConnecting(context);
            return;
        }

        var cam = CameraOffset();
        var vw = ViewWidth;
        var vh = ViewHeight;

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

        foreach (var poly in _fog.VisiblePolygons)
            DrawVisible(context, poly, cam);

        // Like hostages, the exit is only drawn while it is in the player's line of sight.
        if (!_firefightMode && (_exitRevealed || _fog.IsVisible(_exit.X, _exit.Y)))
            context.Rectangle(ShapeMode.Fill, _exit.X * TileSize - cam.X, _exit.Y * TileSize - cam.Y, TileSize, TileSize, ExitColor);

        foreach (var p in _powerups)
            if (_fog.IsVisible(p.X, p.Y))
                DrawPowerupIcon(context, p.X * TileSize - cam.X, p.Y * TileSize - cam.Y, TileSize, p.Kind);

        var px = ViewX * TileSize - cam.X;
        var py = ViewY * TileSize - cam.Y;
        var radius = _ps.Radius * TileSize;
        var dir = new Vector2(MathF.Cos(_ps.Facing), MathF.Sin(_ps.Facing));
        context.Circle(ShapeMode.Fill, px, py, radius, _ps.IsDead ? DeadColor : PlayerColor);
        context.Circle(ShapeMode.Fill, px + dir.X * radius * 0.65f, py + dir.Y * radius * 0.65f, radius * 0.3f, FacingColor);
        if (_ps.Paused)
            DrawPauseIcon(context, px, py - radius - 8);

        foreach (var other in _snap.Players)
        {
            if (other.Id == _ps.Id)
                continue;
            var ox = (other.PrevX + (other.X - other.PrevX) * _alpha) * TileSize - cam.X;
            var oy = (other.PrevY + (other.Y - other.PrevY) * _alpha) * TileSize - cam.Y;
            var or = other.Radius * TileSize;
            var odir = new Vector2(MathF.Cos(other.Facing), MathF.Sin(other.Facing));
            context.Circle(ShapeMode.Fill, ox, oy, or, other.IsDead ? DeadColor : OtherPlayerColor);
            context.Circle(ShapeMode.Fill, ox + odir.X * or * 0.65f, oy + odir.Y * or * 0.65f, or * 0.3f, FacingColor);
            if (other.Paused)
                DrawPauseIcon(context, ox, oy - or - 8);
        }

        if (_pingRadius >= 0)
            DrawRing(context, px, py, _pingRadius * TileSize, PingColor);

        if (_trapRingAt is { } trapAt)
        {
            var trapRadius = (_clock - _trapRingStart) * TrapRingSpeed;
            if (trapRadius > TrapRingMaxRadius)
                _trapRingAt = null;
            else
                DrawRing(context, trapAt.X * TileSize - cam.X, trapAt.Y * TileSize - cam.Y, trapRadius * TileSize, TrapPingColor);
        }

        for (var i = 0; i < _hostages.Count; i++)
        {
            var h = _hostages[i];
            if (!h.IsFollowing && !h.IsCaptured && !_showHostages && !_ps.RevealedHostages.Contains(h.Id) && !_fog.IsVisible((int)h.X, (int)h.Y))
                continue;
            context.Circle(ShapeMode.Fill, h.X * TileSize - cam.X, h.Y * TileSize - cam.Y, TileSize * 0.3f, h.IsCaptured ? CapturedColor : HostageColor);
        }

        DrawEnemies(context, cam);
        DrawArmorAndRockets(context, cam);
        if (_ps.Drone is { } drone)
            context.Rectangle(ShapeMode.Fill, drone.X * TileSize - cam.X - DroneSize / 2, drone.Y * TileSize - cam.Y - DroneSize / 2, DroneSize, DroneSize, DroneColor);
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
        if (_screen != Screen.None)
            DrawLobby(context, vw, vh);
        else if (_menuOpen)
            DrawStartMenu(context, vw, vh);
        if (_paused)
            DrawPauseMenu(context, vw, vh);
        DrawFullScreenButton(context);
        DrawHostInfo(context);
        DrawNotice(context);
        DrawConnectionStatus(context);
        var overButton = FullScreenButton.Contains((int)ToView(Mouse.GetPosition()).X, (int)ToView(Mouse.GetPosition()).Y);
        if (!overButton)
            DrawReticle(context);

        // The reticle replaces the OS cursor during play; menus, dialogs and the lobby need the real one.
        var hideCursor = _screen == Screen.None && !_menuOpen && !_dialogOpen && !_paused && !overButton;
        SetOsCursorHidden(hideCursor);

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
            ? EvaluateHostages()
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
                var dx = g.X - _ps.X;
                var dy = g.Y - _ps.Y;
                if (dx * dx + dy * dy <= ProximityRadius * ProximityRadius)
                    centreLit = true;
                else
                    litDirections.Add(HostageSystem.QuadrantFor(dx, dy));
            }
        }
        else if (state.Direction is { } d)
            litDirections.Add(d);
        float cx = vw / 2f, cy = vh - HudHeight + 28 + CompassRadius + 6;
        var shakeLeft = _compassShakeUntil - _clock;
        var blur = 0f;
        if (shakeLeft > 0)
        {
            // Recoil: kick down instantly, then ease back to rest.
            var t = shakeLeft / CompassShakeSeconds;
            cy += CompassShakePixels * t * t;
            blur = t;
        }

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
                var px = cx + MathF.Cos(a) * CompassRadius;
                var py = cy + MathF.Sin(a) * CompassRadius;
                // Motion-blur ghosts trailing back toward the resting position.
                for (var g = 1; g <= 2 && blur > 0; g++)
                    context.Circle(ShapeMode.Fill, px, py - g * 3f * blur, 5, new Color(color.R, color.G, color.B, (int)(color.A * 0.35f * blur)));
                context.Circle(ShapeMode.Fill, px, py, 5, color);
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
        var remaining = _ps.SnapAimRemaining / PowerupSystem.SnapAimSeconds;
        DrawProgressArc(context, cx, cy, CompassRadius + 20, Math.Clamp(remaining, 0f, 1f), PowerupColor);
    }

    private void DrawArmorAndRockets(RenderContext context, Vector2 cam)
    {
        foreach (var a in _snap.Armors ?? Array.Empty<ArmorSnapshot>())
        {
            if (a.IsDead)
                continue;
            float cx = a.X * TileSize - cam.X, cy = a.Y * TileSize - cam.Y;
            float hx = MathF.Cos(a.Heading) * TileSize, hy = MathF.Sin(a.Heading) * TileSize; // one tile along the hull
            float sx = -hy * 0.5f, sy = hx * 0.5f; // half a tile across the hull
            Vector2 p1 = new(cx - hx + sx, cy - hy + sy), p2 = new(cx + hx + sx, cy + hy + sy);
            Vector2 p3 = new(cx + hx - sx, cy + hy - sy), p4 = new(cx - hx - sx, cy - hy - sy);
            context.Triangle(ShapeMode.Fill, p1.X, p1.Y, p2.X, p2.Y, p3.X, p3.Y, ArmorHullColor);
            context.Triangle(ShapeMode.Fill, p1.X, p1.Y, p3.X, p3.Y, p4.X, p4.Y, ArmorHullColor);
            context.Line(p1.X, p1.Y, p2.X, p2.Y, Color.Black);
            context.Line(p2.X, p2.Y, p3.X, p3.Y, Color.Black);
            context.Line(p3.X, p3.Y, p4.X, p4.Y, Color.Black);
            context.Line(p4.X, p4.Y, p1.X, p1.Y, Color.Black);
            context.Circle(ShapeMode.Fill, cx, cy, TileSize * 0.32f, ArmorTurretColor);
            var ex = cx + MathF.Cos(a.TurretAngle) * TileSize * 0.9f;
            var ey = cy + MathF.Sin(a.TurretAngle) * TileSize * 0.9f;
            context.Line(cx, cy, ex, ey, Color.Black);
            context.Line(cx + 1, cy, ex + 1, ey, Color.Black);
            context.Line(cx, cy + 1, ex, ey + 1, Color.Black);
        }

        foreach (var r in _snap.Rockets ?? Array.Empty<RocketSnapshot>())
        {
            float cx = r.X * TileSize - cam.X, cy = r.Y * TileSize - cam.Y;
            float dx = MathF.Cos(r.Angle), dy = MathF.Sin(r.Angle);
            context.Line(cx - dx * 5, cy - dy * 5, cx + dx * 5, cy + dy * 5, RocketBodyColor);
            context.Line(cx - dx * 5 + 1, cy - dy * 5, cx + dx * 5 + 1, cy + dy * 5, RocketBodyColor);
            // Flickering propellant flame trailing behind.
            var flame = 6f + 6f * (0.5f + 0.5f * MathF.Sin(_clock * 60f));
            context.Line(cx - dx * 5, cy - dy * 5, cx - dx * (5 + flame), cy - dy * (5 + flame), RocketFlameColor);
            context.Line(cx - dx * 5, cy - dy * 5, cx - dx * (5 + flame * 0.5f), cy - dy * (5 + flame * 0.5f), Color.Yellow);
        }

        _explosions.RemoveAll(e => _clock - e.Start > 0.4f);
        foreach (var (at, start) in _explosions)
            DrawRing(context, at.X * TileSize - cam.X, at.Y * TileSize - cam.Y, TileSize * 1.5f * (_clock - start) / 0.4f, RocketFlameColor);
    }

    /// <summary>Rocket ammo count with a launcher-armed highlight, shown left of the hostage count.</summary>
    private void DrawRocketAmmo(RenderContext context, float rightEdge, float y)
    {
        if (_ps.RocketAmmo <= 0)
            return;
        var color = _ps.RocketArmed ? PowerupColor : HudLitColor;
        var text = $"{_ps.RocketAmmo}";
        const float digitH = 42;
        context.DrawString(_ps.RocketArmed ? "ROCKET ARMED" : "ROCKETS", rightEdge - TextWidth(text, digitH) - 90, y - 16, color);
        DrawBigText(context, text, rightEdge, y, digitH, color, rightAlign: true);
    }

    /// <summary>Gold tile: a black target reticle for snap aim, a black drone box with rotors for the drone.</summary>
    private static void DrawPowerupIcon(RenderContext context, float x, float y, float size, PowerupKind kind)
    {
        context.Rectangle(ShapeMode.Fill, x, y, size, size, PowerupColor);
        float cx = x + size / 2f, cy = y + size / 2f;
        if (kind == PowerupKind.RocketLauncher)
        {
            // Diagonal rocket: body, nose cone, fins and a flame.
            var ux = 0.7071f;
            var uy = -0.7071f;
            float tx = cx + ux * size * 0.3f, ty = cy + uy * size * 0.3f;
            float bx = cx - ux * size * 0.12f, by = cy - uy * size * 0.12f;
            for (var w = -1; w <= 1; w++)
                context.Line(bx + w * uy * 1.5f, by - w * ux * 1.5f, tx + w * uy * 1.5f, ty - w * ux * 1.5f, PowerupMarkColor);
            context.Triangle(ShapeMode.Fill, tx + uy * 3, ty - ux * 3, tx - uy * 3, ty + ux * 3,
                tx + ux * size * 0.16f, ty + uy * size * 0.16f, PowerupMarkColor);
            context.Line(bx, by, bx - uy * size * 0.14f - ux * size * 0.06f, by + ux * size * 0.14f - uy * size * 0.06f, PowerupMarkColor);
            context.Line(bx, by, bx + uy * size * 0.14f - ux * size * 0.06f, by - ux * size * 0.14f - uy * size * 0.06f, PowerupMarkColor);
            context.Line(bx, by, bx - ux * size * 0.2f, by - uy * size * 0.2f, PowerupMarkColor);
            return;
        }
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
        for (var i = 0; i < _slots.Count; i++)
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
        var progress = _pingCharge;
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
    private static void DrawPauseIcon(RenderContext context, float cx, float cy)
    {
        context.Rectangle(ShapeMode.Fill, cx - 5, cy - 6, 3, 12, Color.White);
        context.Rectangle(ShapeMode.Fill, cx + 2, cy - 6, 3, 12, Color.White);
    }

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
        EnemySnapshot? nearest = null;
        var best = float.MaxValue;
        foreach (var e in Alive)
        {
            var d = (e.X - _ps.X) * (e.X - _ps.X) + (e.Y - _ps.Y) * (e.Y - _ps.Y);
            if (d < best) { best = d; nearest = e; }
        }

        var detected = nearest is not null && best <= maxRange * maxRange;
        var direction = !detected || nearest is null ? (CompassDirection?)null : HostageSystem.QuadrantFor(nearest.X - _ps.X, nearest.Y - _ps.Y);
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
            if (_fireFlashUntil.TryGetValue(dir, out var flashUntil) && flashUntil > _clock)
                color = EnemyFireColor;
            for (var i = 0; i < dots; i++)
            {
                var a = centre + (i / (dots - 1f) - 0.5f) * (70f * MathF.PI / 180f);
                context.Circle(ShapeMode.Fill, cx + MathF.Cos(a) * CompassRadius * 0.7f, cy + MathF.Sin(a) * CompassRadius * 0.7f, 3, color);
            }
        }
    }

    private CompassState EvaluateHostages()
    {
        HostageSnapshot? nearest = null;
        var best = float.MaxValue;
        foreach (var h in _hostages)
        {
            if (h.IsCaptured || h.IsFollowing)
                continue;
            var dx = h.X - _ps.X;
            var dy = h.Y - _ps.Y;
            var d = dx * dx + dy * dy;
            if (d < best) { best = d; nearest = h; }
        }
        return nearest is null
            ? new CompassState(null, false)
            : new CompassState(HostageSystem.QuadrantFor(nearest.X - _ps.X, nearest.Y - _ps.Y), best <= ProximityRadius * ProximityRadius);
    }

    private CompassState ExitCompass()
    {
        var dx = _exit.CentreX - _ps.X;
        var dy = _exit.CentreY - _ps.Y;
        return new CompassState(HostageSystem.QuadrantFor(dx, dy), dx * dx + dy * dy <= ProximityRadius * ProximityRadius);
    }

    private void DrawEnemies(RenderContext context, Vector2 cam)
    {
        var scale = _stealthOptions.DetectScale(_stealth);
        for (var ei = 0; ei < _enemies.Count; ei++)
        {
            var e = _enemies[ei];
            var revealed = _ps.RevealedEnemies.Contains(e.Id);
            var ex = e.X * TileSize - cam.X;
            var ey = e.Y * TileSize - cam.Y;

            var enemyVisible = _revealEnemies || revealed || _hostages.Any(h => h.IsCaptured && h.CaptorId == e.Id) || _fog.IsVisible((int)e.X, (int)e.Y);

            if (e.IsDead)
            {
                if (enemyVisible)
                    context.Circle(ShapeMode.Fill, ex, ey, _ps.Radius * TileSize, BodyColor);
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

            var radius = _ps.Radius * TileSize;
            var dir = new Vector2(MathF.Cos(e.Facing), MathF.Sin(e.Facing));
            context.Circle(ShapeMode.Fill, ex, ey, radius, EnemyColor);
            context.Circle(ShapeMode.Fill, ex + dir.X * radius * 0.65f, ey + dir.Y * radius * 0.65f, radius * 0.3f, FacingColor);

            if (e.State == EnemyState.Suspicious)
                DrawExclamation(context, ex, ey - radius - 16);
            else if (e.State == EnemyState.Engaging)
            {
                DrawExclamation(context, ex, ey - radius - 16);
                context.Line(ex, ey, ViewX * TileSize - cam.X, ViewY * TileSize - cam.Y, FacingColor);
            }
        }

        if (_showAwareness)
            DrawRing(context, ViewX * TileSize - cam.X, ViewY * TileSize - cam.Y,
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
        foreach (var a in _snap.Armors ?? Array.Empty<ArmorSnapshot>())
            if (!a.IsDead)
                level = MathF.Max(level, a.AimLevel);
        const float w = 240, h = 10;
        var x = (vw - w) / 2f;
        var y = vh - HudHeight + 8;
        context.Rectangle(ShapeMode.Fill, x - 2, y - 2, w + 4, h + 4, HudBackColor);
        if (level > 0)
            context.Rectangle(ShapeMode.Fill, x, y, w * level, h, level >= 1f ? FacingColor : AlertColor);
    }

    // On HiDPI displays (e.g. Retina) drawing happens in drawable pixels while window/mouse coordinates are in
    // logical points, so everything is laid out in drawable pixels and mouse positions are scaled to match.
    private int ViewWidth => Graphics.DrawableSize.Width;
    private int ViewHeight => Graphics.DrawableSize.Height;

    private Vector2 ToView(Vector2 p)
    {
        var logical = Window.Size;
        var sx = logical.Width > 0 ? (float)ViewWidth / logical.Width : 1f;
        var sy = logical.Height > 0 ? (float)ViewHeight / logical.Height : 1f;
        return new Vector2(p.X * sx, p.Y * sy);
    }
    /// <summary>Top-left of the viewport in world pixels: follows the player, clamped to the map; centred if the map is smaller than the window.</summary>
    private Vector2 CameraOffset()
    {
        return new Vector2(
            Axis(ViewX * TileSize, _map.Width * TileSize, ViewWidth),
            Axis(ViewY * TileSize, _map.Height * TileSize, ViewHeight - HudHeight));

        static float Axis(float target, float worldSize, float viewSize)
        {
            if (worldSize <= viewSize)
                return -(viewSize - worldSize) / 2f;
            return Math.Clamp(target - viewSize / 2f, 0, worldSize - viewSize);
        }
    }

    private static System.Reflection.MethodInfo? _showCursor;
    private static bool? _cursorHidden;

    // Chroma exposes no cursor API, so call its bundled SDL binding directly.
    private static void SetOsCursorHidden(bool hidden)
    {
        if (_cursorHidden == hidden)
            return;
        _showCursor ??= Type.GetType("Chroma.Natives.Bindings.SDL.SDL2, Chroma.Natives")?.GetMethod("SDL_ShowCursor");
        if (_showCursor is null)
            return;
        _showCursor.Invoke(null, new object[] { hidden ? 0 : 1 });
        _cursorHidden = hidden;
    }
    private void DrawReticle(RenderContext context)
    {
        var m = ToView(Mouse.GetPosition());
        const float r = 10, gap = 4, len = 8;
        var e = 0f;
        var snapColor = ReticleColor;
        if (!_menuOpen && !_dialogOpen)
        {
            var cam = CameraOffset();
            if (_ps.SnapTarget is { } snap)
            {
                m = new Vector2(snap.X * TileSize - cam.X, snap.Y * TileSize - cam.Y);
                snapColor = new Color(255, 200, 40, 255);
            }
            else
                {
                var rdx = (m.X + cam.X) / TileSize - _ps.X;
                var rdy = (m.Y + cam.Y) / TileSize - _ps.Y;
                e = MathF.Sqrt(rdx * rdx + rdy * rdy) * GameSimulation.SpreadPerTile * TileSize;
            }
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
        const int w = 560, h = 312;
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
        context.DrawString($"Start level: {_startLevel}   (Up / Down, or click - / +)", x + 56, y + 236, Color.White);
        _levelDownBox = new Rectangle(x + 20, y + 230, 28, 28);
        _levelUpBox = new Rectangle(x + w - 48, y + 230, 28, 28);
        context.Rectangle(ShapeMode.Fill, _levelDownBox.X, _levelDownBox.Y, _levelDownBox.Width, _levelDownBox.Height, new Color(50, 50, 70));
        context.DrawString("-", _levelDownBox.X + 10, _levelDownBox.Y + 6, Color.White);
        context.Rectangle(ShapeMode.Fill, _levelUpBox.X, _levelUpBox.Y, _levelUpBox.Width, _levelUpBox.Height, new Color(50, 50, 70));
        context.DrawString("+", _levelUpBox.X + 9, _levelUpBox.Y + 6, Color.White);
        context.DrawString("Press M during play to return here. Esc quits.", x + 20, y + 276, Color.Gray);
    }

    private void DrawCounters(RenderContext context, int vh)
    {
        var bandTop = vh - HudHeight;
        var cx = ViewWidth / 2f;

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
            DrawRocketAmmo(context, cx - fgap - 16 - 44 - 16, fy);
            var fscore = new[] { $"Wins: {_wins}", $"Losses: {_losses}" };
            var fsx = ViewWidth - 156;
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
        DrawRocketAmmo(context, hostageLeft - 16 - 44 - 16, y);

        var score = new[] { $"Wins: {_wins}", $"Losses: {_losses}" };
        var sx = ViewWidth - 156;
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
}
