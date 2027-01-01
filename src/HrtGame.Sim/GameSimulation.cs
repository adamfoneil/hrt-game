using HrtGame.Maps;

namespace HrtGame.Sim;

/// <summary>A target that pops up in shooting-range mode.</summary>
public sealed class RangeTarget
{
    public int X, Y;
    public float ExpiresAt;
}

/// <summary>Per-player simulation state. The world supports several players; today the game creates one.</summary>
public sealed class PlayerState
{
    public PlayerState(int id, Player body)
    {
        Id = id;
        Body = body;
        PrevX = body.X;
        PrevY = body.Y;
    }

    public int Id { get; }
    public Player Body { get; internal set; }

    /// <summary>Position at the start of the latest tick, for render interpolation.</summary>
    public float PrevX { get; internal set; }
    public float PrevY { get; internal set; }

    public bool Stealth { get; internal set; }
    public bool IsDead { get; internal set; }
    public bool IsMoving { get; internal set; }

    /// <summary>The player's client is in a menu: immobile, untargetable and unable to act until it resumes.</summary>
    public bool Paused { get; internal set; }
    /// <summary>Last sequenced client input applied to this player, echoed in snapshots for client-side prediction.</summary>
    public uint InputSeq { get; internal set; }

    public float StillTime { get; internal set; }
    public float PingRadius { get; internal set; } = -1;
    public float[] EnemyRevealUntil { get; internal set; } = Array.Empty<float>();
    public float[] HostageRevealUntil { get; internal set; } = Array.Empty<float>();

    public PowerupKind?[] Slots { get; } = new PowerupKind?[PowerupSystem.SlotCount];
    public float SnapAimUntil { get; internal set; }
    public bool ExitRevealed { get; internal set; }

    /// <summary>Rocket shots left in the launcher; zero means no launcher is loaded.</summary>
    public int RocketAmmo { get; internal set; }

    /// <summary>The next shot will be a rocket.</summary>
    public bool RocketArmed { get; internal set; }
    public bool DroneActive { get; internal set; }
    public float DroneX { get; internal set; }
    public float DroneY { get; internal set; }
    internal float DronePathAt;
    internal List<(float X, float Y)> DronePath = new();
    internal readonly Dictionary<Enemy, float> DroneSeen = new();
    public Dictionary<Enemy, float> DroneRevealUntil { get; } = new();

    internal float NextFireAt;
    public int Shots { get; internal set; }
    public int TargetHits { get; internal set; }
    public int TargetMisses { get; internal set; }

    public float X => Body.X;
    public float Y => Body.Y;
}

/// <summary>
/// Authoritative game simulation: owns the map, players, enemies, hostages, powerups and round rules.
/// Driven by <see cref="Step"/> with per-player input; reports one-off happenings through <see cref="TakeEvents"/>.
/// Contains no rendering, audio or window code.
/// </summary>
public sealed class GameSimulation
{
    public const float TickSeconds = 1f / 60f;
    public const int FirefightStartGuards = 10;
    public const float GuardShotHearingRadius = 20f; // tiles

    private const float PingArmSeconds = 6f;
    private const float PingArmSecondsCaptured = 4f; // shorter while a hostage is held by a guard
    private const float PingArmMinSeconds = 1f;
    private const float PingMaxRadius = GuardShotHearingRadius * 1.5f;
    private const float PingSpeed = 24f; // tiles per second
    private const float PingRevealSeconds = 1.5f;

    private const float DroneRevealSeconds = 4f;
    private const float DroneSpeedMultiplier = 2f;
    private const float DroneEvasionMultiplier = 2.5f; // guards need 2.5x as long to shoot it down (half the hit rate of the previous 1.25x)

    private const float TrapChance = 0.18f;
    private const float TrapSoundSeconds = 3.65f; // length of enemy-ping.wav
    private const float TrapPauseSeconds = 2f; // silence after the warning before guards advance
    private const float TrapMinGuardDistance = 5f; // tiles
    private readonly List<(float At, float X, float Y)> _pendingTraps = new();

    private const float FireInterval = 0.25f;
    private const float RocketSpeed = 9f; // tiles per second
    private const float RocketBlastRadius = 1.5f;
    private readonly List<ArmorUnit> _armors = new();
    private readonly List<Rocket> _rockets = new();

    private sealed class Rocket
    {
        public float X, Y, Dx, Dy;
        public int OwnerId;
    }
    private const float TargetLifetime = 4f;
    private const int MaxTargets = 4;
    private const float MaxShotRange = 30f; // tiles
    public const float SpreadPerTile = 0.04f; // shot scatter radius (tiles) per tile of reticle distance

    private readonly Random _seedSource = new();
    private readonly Random _combatRng = new();
    private readonly Random _rangeRng = new();
    private readonly List<Enemy> _enemies = new();
    private readonly List<(float At, Enemy Source)> _pendingSpawns = new();
    private readonly List<(float At, ArmorUnit Source)> _pendingArmorSpawns = new();
    private readonly HashSet<Hostage> _exitedHostages = new();
    private readonly Dictionary<Hostage, int> _leaders = new(); // which player each following hostage trails
    private readonly List<RangeTarget> _targets = new();
    private readonly List<GameEvent> _events = new();
    private readonly List<PlayerState> _players = new();
    private int _nextPlayerId;
    private MazeOptions _maze = null!;
    private float _visionRadius;
    private FogOfWar? _fog; // server-side visibility, used only to place range-mode targets
    private float _nextTargetAt;
    private IReadOnlyList<Hostage> _hostages = Array.Empty<Hostage>();
    private IReadOnlyList<Powerup> _powerups = Array.Empty<Powerup>();
    private int _tick;

    public int Tick => _tick;
    private int _generation;

    public GameSimulation(GameConfig config)
    {
        ApplyConfig(config);
        Build(config.Seed);
    }

    public int Seed { get; private set; }
    public float Time { get; private set; }
    public GameMode Mode { get; private set; }
    public Difficulty Difficulty { get; private set; }
    public int Round { get; private set; } = 1;
    public int ExtraHostages { get; private set; }
    public int ExtraGuards { get; private set; }
    public int Wins { get; private set; }
    public int Losses { get; private set; }
    public RoundPhase Phase { get; private set; } = RoundPhase.Playing;
    public bool GuardIncreaseDue { get; private set; }

    public EnemyOptions EnemyOptions { get; private set; } = EnemyOptions.For(Difficulty.Normal);
    public PlayerStealthOptions StealthOptions { get; } = new();

    public TileMap Map { get; private set; } = null!;
    public LevelExit Exit { get; private set; }
    public IReadOnlyList<PlayerState> Players => _players;
    public IReadOnlyList<Enemy> Enemies => _enemies;
    public IReadOnlyList<Enemy> Alive => _enemies.Where(e => !e.IsDead).ToList();
    public IReadOnlyList<ArmorUnit> Armors => _armors;
    public IReadOnlyList<Hostage> Hostages => _hostages;
    public IReadOnlyList<Powerup> Powerups => _powerups;
    public IReadOnlyList<RangeTarget> Targets => _targets;

    public bool AllRescued => _hostages.Count > 0 && _hostages.All(h => h.IsFollowing);
    public bool HasCapturedHostage => _hostages.Any(h => h.IsCaptured);
    public int HostageTotal => HostageSystem.DefaultHostageCount + ExtraHostages;
    public int FirefightGuards => FirefightStartGuards + Round - 1;
    private int ExtraEnemies => Mode == GameMode.Firefight
        ? Math.Max(0, FirefightGuards - EnemyOptions.PatrolCount * EnemyOptions.EnemiesPerPatrol)
        : ExtraGuards;

    /// <summary>Seconds a player must stand still to arm a ping; shrinks each round and while a hostage is held.</summary>
    public float ArmSeconds => Math.Max(PingArmMinSeconds, (HasCapturedHostage ? PingArmSecondsCaptured : PingArmSeconds) - (Round - 1));

    public bool SnapAimActive(PlayerState p) => p.SnapAimUntil > Time;

    public void Handle(GameCommand command)
    {
        switch (command)
        {
            case StartGameCommand start:
                StartGame(start.Config);
                break;
            case StartNextRoundCommand next:
                StartNextRound(next.AddHostage, next.AddGuard);
                break;
            case RegenerateCommand:
                Build(_seedSource.Next());
                break;
            case SetDifficultyCommand diff:
                Difficulty = diff.Difficulty;
                EnemyOptions = EnemyOptions.For(Difficulty);
                break;
        }
    }

    /// <summary>Returns and clears the events raised since the last call.</summary>
    public IReadOnlyList<GameEvent> TakeEvents()
    {
        if (_events.Count == 0)
            return Array.Empty<GameEvent>();
        var events = _events.ToArray();
        _events.Clear();
        return events;
    }

    private void ApplyConfig(GameConfig config)
    {
        _maze = config.Maze;
        _visionRadius = config.VisionRadius;
        Mode = config.Mode;
        Difficulty = config.Difficulty;
        EnemyOptions = EnemyOptions.For(config.Difficulty);
        Round = config.Round;
        ExtraHostages = config.ExtraHostages;
        ExtraGuards = config.ExtraGuards;
    }

    private void StartGame(GameConfig config)
    {
        ApplyConfig(config);
        foreach (var p in _players)
        {
            Array.Clear(p.Slots);
            p.Shots = p.TargetHits = p.TargetMisses = 0;
        }
        Build(config.Seed);
    }

    private void StartNextRound(bool addHostage, bool addGuard)
    {
        if (Phase == RoundPhase.Won)
        {
            Round++;
            if (addHostage) ExtraHostages++;
            if (GuardIncreaseDue && addGuard) ExtraGuards++;
        }
        Build(_seedSource.Next());
    }

    /// <summary>Generates the level for <paramref name="seed"/> and resets all round state.</summary>
    private void Build(int seed)
    {
        Seed = seed;
        _generation++;
        Phase = RoundPhase.Playing;
        Map = MazeGenerator.Generate(seed, _maze);
        var body = Player.SpawnRandom(Map, seed);
        if (_players.Count == 0)
            _players.Add(new PlayerState(_nextPlayerId++, body));
        // Every player starts at the same spawn point; the first player owns the generated spawn body.
        foreach (var q in _players)
            ResetPlayer(q, ReferenceEquals(q, _players[0]) ? body : new Player(body.X, body.Y));
        _leaders.Clear();
        var p = _players[0];

        Exit = LevelExit.Place(Map, seed, (int)p.X, (int)p.Y);
        EventLog.Write(Time, $"Round {Round} started: {Mode}, seed {seed}, {_players.Count} player(s)", p.X, p.Y);        var csar = Mode == GameMode.Csar;
        _hostages = csar ? HostageSystem.Place(Map, seed, HostageTotal, (int)p.X, (int)p.Y) : Array.Empty<Hostage>();
        _enemies.Clear();
        _armors.Clear();
        _rockets.Clear();
        _pendingSpawns.Clear();
        _pendingArmorSpawns.Clear();
        _pendingTraps.Clear();
        _exitedHostages.Clear();
        if (Mode != GameMode.Range)
            _enemies.AddRange(EnemySystem.Spawn(Map, seed, EnemyOptions, p.X, p.Y, ExtraEnemies));
        if (csar)
            _armors.AddRange(ArmorSystem.Spawn(Map, seed,
                ArmorOptions.CountFor(EnemyOptions.PatrolCount * EnemyOptions.EnemiesPerPatrol + ExtraEnemies), p.X, p.Y));
        _targets.Clear();
        _nextTargetAt = Time + 1f;

        var range = Mode == GameMode.Range;
        var reserved = new List<(int X, int Y)> { ((int)p.X, (int)p.Y), (Exit.X, Exit.Y) };
        var snapAims = range ? Array.Empty<Powerup>()
            : PowerupSystem.Place(Map, seed, PowerupKind.SnapAim, PowerupSystem.DefaultSnapAimCount, reserved);
        reserved.AddRange(snapAims.Select(x => (x.X, x.Y)));
        var drones = range ? Array.Empty<Powerup>()
            : PowerupSystem.Place(Map, seed, PowerupKind.Drone, PowerupSystem.DefaultDroneCount, reserved);
        reserved.AddRange(drones.Select(x => (x.X, x.Y)));
        var revealers = range || Mode == GameMode.Firefight ? Array.Empty<Powerup>()
            : PowerupSystem.Place(Map, seed, PowerupKind.ExitRevealer, PowerupSystem.DefaultExitRevealerCount, reserved);
        reserved.AddRange(revealers.Select(x => (x.X, x.Y)));
        var rockets = range ? Array.Empty<Powerup>()
            : PowerupSystem.Place(Map, seed, PowerupKind.RocketLauncher, PowerupSystem.DefaultRocketLauncherCount, reserved);
        _powerups = snapAims.Concat(drones).Concat(revealers).Concat(rockets).ToList();

        if (range)
        {
            _fog = new FogOfWar(Map, _visionRadius);
            _fog.Update(p.X, p.Y);
        }
        else
            _fog = null;
    }

    /// <summary>Adds another player at the level's spawn point and returns it.</summary>
    public PlayerState AddPlayer()
    {
        var spawn = _players[0].Body;
        var p = new PlayerState(_nextPlayerId++, new Player(spawn.X, spawn.Y));
        ResetPlayer(p, p.Body);
        _players.Add(p);
        _events.Add(new PlayerJoined(p.Id));
        return p;
    }

    /// <summary>Takes a player out of the world. Hostages following them switch to another player. The last remaining player is never removed (the world always needs an anchor), so that call returns false.</summary>
    public bool RemovePlayer(int id)
    {
        var p = _players.FirstOrDefault(q => q.Id == id);
        if (p is null || _players.Count <= 1)
            return false;
        _players.Remove(p);
        var heir = _players.FirstOrDefault(q => !q.IsDead) ?? _players[0];
        foreach (var h in _leaders.Where(l => l.Value == id).Select(l => l.Key).ToList())
            _leaders[h] = heir.Id;
        _events.Add(new PlayerLeft(id));
        if (Phase == RoundPhase.Playing && _players.All(q => q.IsDead))
            EndRound(false, false);
        return true;
    }

    internal void SetInputSeq(int playerId, uint seq)
    {
        if (_players.FirstOrDefault(p => p.Id == playerId) is { } p)
            p.InputSeq = seq;
    }

    private static void ResetPlayer(PlayerState p, Player body)
    {
        p.Body = body;
        p.PrevX = body.X;
        p.PrevY = body.Y;
        p.IsDead = false;
        p.Paused = false;
        p.PingRadius = -1;
        p.EnemyRevealUntil = Array.Empty<float>();
        p.HostageRevealUntil = Array.Empty<float>();
        p.SnapAimUntil = 0;
        p.DroneActive = false;
        p.DroneSeen.Clear();
        p.DroneRevealUntil.Clear();
        p.ExitRevealed = false;
        p.RocketAmmo = 0;
        p.RocketArmed = false;
    }

    /// <summary>Single-player convenience: drives player 0; any other player idles.</summary>
    public void Step(float delta, PlayerInput input) =>
        Step(delta, new Dictionary<int, PlayerInput> { [_players[0].Id] = input });

    /// <summary>Advances the world by one fixed tick using each player's input (missing players idle). Does nothing once the round has ended.</summary>
    public void Step(float delta, IReadOnlyDictionary<int, PlayerInput> inputs)
    {
        if (Phase != RoundPhase.Playing)
            return;
        _tick++;
        // While every living player is paused the whole world holds still, exactly like single-player pause.
        var alive = _players.Where(q => !q.IsDead).ToList();
        var frozen = alive.Count > 0 && alive.All(q => inputs.TryGetValue(q.Id, out var i) && i.Paused);
        if (!frozen)
            AdvanceClock(delta);

        foreach (var p in _players)
        {
            p.PrevX = p.X;
            p.PrevY = p.Y;
            if (p.IsDead)
            {
                p.IsMoving = false;
                continue;
            }
            var input = inputs.TryGetValue(p.Id, out var given)
                ? given
                : new PlayerInput(0, 0, p.X + MathF.Cos(p.Body.Facing), p.Y + MathF.Sin(p.Body.Facing), false, InputCommands.None);
            p.Paused = input.Paused;
            if (p.Paused)
            {
                p.IsMoving = false;
                continue;
            }
            StepPlayer(p, input, delta);
            if (Phase != RoundPhase.Playing)
                return;
        }

        if (frozen || !UpdateHostages(delta))
            return;

        if (Mode == GameMode.Firefight && _enemies.Count > 0 && _enemies.All(e => e.IsDead))
        {
            EndRound(true, false);
            return;
        }

        // Paused players are invisible to the guards.
        var living = _players.Where(q => !q.IsDead && !q.Paused).ToList();
        var hit = new List<PlayerState>();
        foreach (var enemy in _enemies.ToList())
        {
            var target = PickTarget(enemy, living);
            var wasEngaging = enemy.State == EnemyState.Engaging;
            enemy.Update(Map, target.X, target.Y, StealthOptions.DetectScale(target.Stealth), EnemyOptions, delta);
            if (!wasEngaging && enemy.State == EnemyState.Engaging)
                _events.Add(new EnemyEngaged(_enemies.IndexOf(enemy)));
            enemy.NoticeBodies(Map, _enemies, target.X, target.Y, EnemyOptions);
            if (enemy.HitPlayer && !hit.Contains(target))
                hit.Add(target);
        }
        for (var i = 0; i < _enemies.Count; i++)
            if (_enemies[i].FiredThisFrame)
                _events.Add(new GuardFired(i, _enemies[i].X, _enemies[i].Y));
        foreach (var p in living)
            UpdateDrone(p, delta);
        UpdateArmors(living, delta, hit);
        UpdateRockets(delta);
        for (var i = _pendingTraps.Count - 1; i >= 0; i--)
        {
            var trap = _pendingTraps[i];
            if (Time < trap.At)
                continue;
            _pendingTraps.RemoveAt(i);
            foreach (var enemy in _enemies)
                enemy.AdvanceToward(Map, trap.X, trap.Y, TrapMinGuardDistance);
        }
        foreach (var p in hit)
        {
            EventLog.Write(Time, $"Player {p.Id} killed by guard", p.X, p.Y);
            p.IsDead = true;
            _events.Add(new PlayerHit(p.Id));
        }
        if (_players.All(q => q.IsDead))
        {
            EndRound(false, false);
            return;
        }
        if (living.FirstOrDefault(q => !q.IsDead) is { } first)
            UpdateTargets(first);
    }

    /// <summary>A guard goes after the nearest player it can currently detect, otherwise the nearest living player.</summary>
    private PlayerState PickTarget(Enemy enemy, List<PlayerState> living)
    {
        PlayerState? best = null, bestSeen = null;
        var bestDist = float.MaxValue;
        var bestSeenDist = float.MaxValue;
        foreach (var q in living)
        {
            var d = Dist(q, enemy.X, enemy.Y);
            if (d < bestDist) { best = q; bestDist = d; }
            if (d < bestSeenDist && enemy.Detects(Map, q.X, q.Y, EnemyOptions, StealthOptions.DetectScale(q.Stealth)))
            {
                bestSeen = q;
                bestSeenDist = d;
            }
        }
        return bestSeen ?? best!;
    }

    private void StepPlayer(PlayerState p, PlayerInput input, float delta)
    {
        p.Stealth = input.Stealth;
        p.IsMoving = input.IsMoving;

        AdvancePing(p, delta);
        var (previousX, previousY) = (p.X, p.Y);
        PlayerMovement.Apply(p.Body, Map, StealthOptions, input.MoveX, input.MoveY, p.Stealth, delta);
        foreach (var hostage in _hostages)
            hostage.YieldFromPlayer(Map, previousX, previousY, p.X, p.Y);
        RescueHostages(p);

        if (SnapAimActive(p) && SnapTarget(p) is { } snap)
            p.Body.AimAt(snap.X, snap.Y);
        else
            p.Body.AimAt(input.AimX, input.AimY);

        var nearbyPlayers = _players.Where(q => !q.IsDead).Select(q => (q.X, q.Y)).ToArray();
        foreach (var hostage in _hostages)
            hostage.DodgeLineOfFire(Map, p.X, p.Y, MathF.Cos(p.Body.Facing), MathF.Sin(p.Body.Facing), nearbyPlayers);

        if (input.Has(InputCommands.Ping))
            TryPing(p);
        if (input.Has(InputCommands.UsePowerupLeft))
            UsePowerup(p, 0);
        if (input.Has(InputCommands.UsePowerupRight))
            UsePowerup(p, 1);
        if (input.Has(InputCommands.Fire))
            Fire(p, input);
        if (Phase != RoundPhase.Playing)
            return;

        CollectPowerups(p);
        if (ReferenceEquals(p, _players[0]))
            _fog?.Update(p.X, p.Y, p.Body.Facing);
    }

    private void RescueHostages(PlayerState p)
    {
        for (var i = 0; i < _hostages.Count; i++)
        {
            var hostage = _hostages[i];
            if (hostage.IsFollowing || !hostage.TryRescue(p.X, p.Y))
                continue;
            _leaders[hostage] = p.Id;
            EventLog.Write(Time, $"Hostage rescued by player {p.Id}", hostage.X, hostage.Y);
            _events.Add(new HostageRescued(i));
        }
    }

    /// <summary>Returns false if the round ended this tick.</summary>
    private bool UpdateHostages(float delta)
    {
        var players = _players.Where(p => !p.IsDead).Select(p => (p.X, p.Y)).ToArray();
        for (var i = 0; i < _hostages.Count; i++)
        {
            var h = _hostages[i];
            if (!h.IsFollowing)
                foreach (var p in _players)
                {
                    if (p.IsDead || p.Paused || !h.TryRescue(p.X, p.Y))
                        continue;
                    _leaders[h] = p.Id;
                    EventLog.Write(Time, $"Hostage rescued by player {p.Id}", h.X, h.Y);
                    _events.Add(new HostageRescued(i));
                    break;
                }
            var wasCaptured = h.IsCaptured;
            if (h.IsFollowing)
            {
                var leader = _players.First(q => q.Id == _leaders[h]);
                if (AllRescued && Exit.Contains(leader.X, leader.Y))
                    h.Rush(leader.X, leader.Y, Exit.CentreX, Exit.CentreY, delta, players);
                else
                    h.Follow(leader.X, leader.Y, delta, players);
                if (HostageAtExit(h) && _exitedHostages.Add(h))
                    _events.Add(new HostageAtExit(i));
            }
            else
            {
                h.UpdateAutonomous(Map, Alive, EnemyOptions, StealthOptions, Exit, delta, players);
                if (h.IsCaptured && !wasCaptured)
                {
                    EventLog.Write(Time, $"Hostage captured by guard (escape hold {h.EscapeHoldSeconds:F1}s)", h.X, h.Y);
                    _events.Add(new HostageCaptured(i));
                }
            }
        }
        if (_hostages.FirstOrDefault(h => h.ReachedExit) is { } escaped)
        {
            EventLog.Write(Time, "Hostage delivered to exit by guard", escaped.X, escaped.Y);
            EndRound(false, false);
            return false;
        }
        if (AllRescued && _hostages.All(HostageAtExit))
        {
            EndRound(true, false);
            return false;
        }
        return true;
    }

    private bool HostageAtExit(Hostage h) =>
        Exit.Contains(h.X, h.Y) ||
        (h.IsFollowing && _players.Any(p => p.Id == _leaders[h] && Exit.Contains(p.X, p.Y))
            && Exit.TouchesHostage(h.X, h.Y));

    private void EndRound(bool won, bool friendlyFire)
    {
        var p = _players[0];
        if (won) Wins++; else Losses++;
        Phase = won ? RoundPhase.Won : friendlyFire ? RoundPhase.LostFriendlyFire : RoundPhase.Lost;
        EventLog.Write(Time, $"Level ended: {(won ? "WIN" : "LOSS")} (seed {Seed})", p.X, p.Y);
        // Guards grow every second round, matching the original (round - 1) / 2 rule.
        GuardIncreaseDue = won && Round / 2 > (Round - 1) / 2;
        _events.Add(new RoundEnded(won, friendlyFire));
    }

    private void AdvanceClock(float delta)
    {
        Time += delta;
        if (_pendingSpawns.Count > 0 && _pendingSpawns[0].At <= Time)
        {
            _enemies.Add(_pendingSpawns[0].Source.SpawnReplacement(_combatRng));
            _pendingSpawns.RemoveAt(0);
            _events.Add(new GuardsRespawned());
        }
        if (_pendingArmorSpawns.Count > 0 && _pendingArmorSpawns[0].At <= Time)
        {
            _armors.Add(_pendingArmorSpawns[0].Source.SpawnReplacement(_combatRng));
            _pendingArmorSpawns.RemoveAt(0);
            _events.Add(new GuardsRespawned());
        }
    }

    private void AdvancePing(PlayerState p, float delta)
    {
        p.StillTime = p.IsMoving ? 0 : Math.Min(ArmSeconds, p.StillTime + delta);
        if (p.PingRadius < 0)
            return;

        p.PingRadius += PingSpeed * delta;
        for (var i = 0; i < _enemies.Count && i < p.EnemyRevealUntil.Length; i++)
            if (p.EnemyRevealUntil[i] == 0 && Dist(p, _enemies[i].X, _enemies[i].Y) <= p.PingRadius)
                p.EnemyRevealUntil[i] = Time + PingRevealSeconds;
        for (var i = 0; i < _hostages.Count && i < p.HostageRevealUntil.Length; i++)
            if (p.HostageRevealUntil[i] == 0 && Dist(p, _hostages[i].X, _hostages[i].Y) <= p.PingRadius)
                p.HostageRevealUntil[i] = Time + PingRevealSeconds;
        if (p.PingRadius >= PingMaxRadius)
            p.PingRadius = -1;
    }

    private void TryPing(PlayerState p)
    {
        if (p.StillTime < ArmSeconds || p.PingRadius >= 0)
            return;
        p.StillTime = 0;
        p.PingRadius = 0;
        _events.Add(new PingFired(p.Id));
        p.EnemyRevealUntil = new float[_enemies.Count];
        p.HostageRevealUntil = new float[_hostages.Count];
    }

    private void UsePowerup(PlayerState p, int slot)
    {
        if (p.Slots[slot] is not { } kind)
            return;
        if (kind == PowerupKind.SnapAim)
        {
            if (SnapAimActive(p))
                return;
            p.SnapAimUntil = Time + PowerupSystem.SnapAimSeconds;
        }
        else if (kind == PowerupKind.Drone)
        {
            if (p.DroneActive)
                return;
            p.DroneActive = true;
            (p.DroneX, p.DroneY) = (p.X, p.Y);
            p.DronePathAt = 0;
            p.DronePath.Clear();
            p.DroneSeen.Clear();
        }
        else if (kind == PowerupKind.ExitRevealer)
        {
            if (p.ExitRevealed)
                return;
            p.ExitRevealed = true;
        }
        else if (kind == PowerupKind.RocketLauncher)
        {
            // The launcher stays banked until its last shot is fired.
            if (p.RocketArmed)
                return;
            if (p.RocketAmmo == 0)
                p.RocketAmmo = PowerupSystem.RocketShots;
            p.RocketArmed = true;
            _events.Add(new PowerupActivated(p.Id));
            return;
        }
        p.Slots[slot] = null;
        _events.Add(new PowerupActivated(p.Id));
        CompactSlots(p, slot);
    }

    private static void CompactSlots(PlayerState p, int freed)
    {
        var other = 1 - freed;
        if (p.Slots[other] is { } moved)
        {
            p.Slots[freed] = moved;
            p.Slots[other] = null;
        }
    }

    private void LaunchRocket(PlayerState p)
    {
        p.RocketArmed = false;
        p.RocketAmmo--;
        _rockets.Add(new Rocket { X = p.X, Y = p.Y, Dx = MathF.Cos(p.Body.Facing), Dy = MathF.Sin(p.Body.Facing), OwnerId = p.Id });
        _events.Add(new RocketFired(p.Id));
        EventLog.Write(Time, $"Player {p.Id} fired a rocket ({p.RocketAmmo} left)", p.X, p.Y);
        if (p.RocketAmmo > 0)
            return;
        var slot = Array.IndexOf(p.Slots, (PowerupKind?)PowerupKind.RocketLauncher);
        if (slot >= 0)
        {
            p.Slots[slot] = null;
            CompactSlots(p, slot);
        }
    }

    private void UpdateArmors(List<PlayerState> living, float delta, List<PlayerState> hit)
    {
        if (_armors.Count == 0)
            return;
        var targets = living.Select(q => (q.X, q.Y)).ToArray();
        for (var i = 0; i < _armors.Count; i++)
        {
            var a = _armors[i];
            a.Update(Map, targets, delta);
            if (!a.FiredThisFrame)
                continue;
            _events.Add(new ArmorFired(i, a.X, a.Y));
            if (a.HitPlayer && a.TargetIndex >= 0 && !hit.Contains(living[a.TargetIndex]))
                hit.Add(living[a.TargetIndex]);
        }
    }

    private void UpdateRockets(float delta)
    {
        for (var r = _rockets.Count - 1; r >= 0; r--)
        {
            var rocket = _rockets[r];
            var remaining = RocketSpeed * delta;
            var exploded = false;
            while (remaining > 0 && !exploded)
            {
                var step = MathF.Min(0.05f, remaining);
                remaining -= step;
                rocket.X += rocket.Dx * step;
                rocket.Y += rocket.Dy * step;
                var tx = (int)MathF.Floor(rocket.X);
                var ty = (int)MathF.Floor(rocket.Y);
                exploded = !Map.InBounds(tx, ty) || !Map.IsFloor(tx, ty)
                    || _armors.Any(a => !a.IsDead && a.Contains(rocket.X, rocket.Y, 0.1f))
                    || _enemies.Any(e => !e.IsDead && (e.X - rocket.X) * (e.X - rocket.X) + (e.Y - rocket.Y) * (e.Y - rocket.Y) <= 0.25f);
            }
            if (!exploded)
                continue;
            _rockets.RemoveAt(r);
            Explode(rocket);
        }
    }

    private void Explode(Rocket rocket)
    {
        var owner = _players.FirstOrDefault(q => q.Id == rocket.OwnerId);
        _events.Add(new RocketExploded(rocket.X, rocket.Y));
        for (var i = 0; i < _armors.Count; i++)
            if (!_armors[i].IsDead && _armors[i].Contains(rocket.X, rocket.Y, RocketBlastRadius - 0.5f))
            {
                _armors[i].Kill();
                EventLog.Write(Time, "Armor destroyed by rocket", _armors[i].X, _armors[i].Y);
                _events.Add(new ArmorDestroyed(i));
                if (Mode != GameMode.Firefight)
                {
                    var start = _pendingArmorSpawns.Count > 0 ? Math.Max(Time, _pendingArmorSpawns[^1].At) : Time;
                    _pendingArmorSpawns.Add((start + 4f + _combatRng.NextSingle() * 6f, _armors[i]));
                }
            }
        foreach (var e in _enemies.ToList())
            if (!e.IsDead && (e.X - rocket.X) * (e.X - rocket.X) + (e.Y - rocket.Y) * (e.Y - rocket.Y) <= RocketBlastRadius * RocketBlastRadius)
                KillGuard(e, rocket.OwnerId);
        foreach (var e in _enemies)
            e.ReactToShot(rocket.X, rocket.Y, owner?.X ?? rocket.X, owner?.Y ?? rocket.Y, EnemyOptions);
    }

    private void KillGuard(Enemy guard, int playerId)
    {
        EventLog.Write(Time, $"Guard killed by player {playerId}", guard.X, guard.Y);
        guard.Kill();
        _events.Add(new GuardKilled(_enemies.IndexOf(guard)));
        if (Mode == GameMode.Firefight)
            return;
        // Serial queue: each respawn waits a fresh 4-10s after the previous scheduled one.
        var start = _pendingSpawns.Count > 0 ? Math.Max(Time, _pendingSpawns[^1].At) : Time;
        _pendingSpawns.Add((start + 4f + _combatRng.NextSingle() * 6f, guard));
    }

    /// <summary>The drone trails the nearest live guard at patrol speed until a guard sees and shoots it.</summary>
    private void UpdateDrone(PlayerState p, float delta)
    {
        if (!p.DroneActive)
            return;

        Enemy? target = null;
        var best = float.MaxValue;
        foreach (var e in _enemies)
        {
            if (e.IsDead)
                continue;
            var d = (e.X - p.DroneX) * (e.X - p.DroneX) + (e.Y - p.DroneY) * (e.Y - p.DroneY);
            if (d < best) { best = d; target = e; }
        }

        if (target is not null)
        {
            if (Time >= p.DronePathAt)
            {
                p.DronePathAt = Time + 0.5f;
                p.DronePath = Pathfinder.FindPath(Map, (int)MathF.Floor(p.DroneX), (int)MathF.Floor(p.DroneY),
                    (int)MathF.Floor(target.X), (int)MathF.Floor(target.Y));
            }
            var remaining = EnemyOptions.PatrolSpeed * DroneSpeedMultiplier * delta;
            while (remaining > 0)
            {
                var (wx, wy) = p.DronePath.Count > 0 ? p.DronePath[0] : (target.X, target.Y);
                float dx = wx - p.DroneX, dy = wy - p.DroneY;
                var dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist <= remaining)
                {
                    (p.DroneX, p.DroneY) = (wx, wy);
                    remaining -= dist;
                    if (p.DronePath.Count == 0)
                        break;
                    p.DronePath.RemoveAt(0);
                }
                else
                {
                    p.DroneX += dx / dist * remaining;
                    p.DroneY += dy / dist * remaining;
                    break;
                }
            }
        }

        foreach (var g in _enemies)
        {
            if (g.IsDead || !g.Detects(Map, p.DroneX, p.DroneY, EnemyOptions, 1f))
            {
                p.DroneSeen.Remove(g);
                continue;
            }
            var seen = p.DroneSeen.GetValueOrDefault(g) + delta;
            p.DroneSeen[g] = seen;
            if (seen < EnemyOptions.ReactionTime * DroneEvasionMultiplier)
                continue;
            _events.Add(new DroneDestroyed(p.Id, p.DroneX, p.DroneY));
            p.DroneRevealUntil[g] = Time + DroneRevealSeconds;
            EventLog.Write(Time, $"Player {p.Id}'s drone shot down by guard", g.X, g.Y);
            p.DroneActive = false;
            p.DroneSeen.Clear();
            break;
        }
    }

    private void CollectPowerups(PlayerState p)
    {
        var px = (int)MathF.Floor(p.X);
        var py = (int)MathF.Floor(p.Y);
        var pickup = _powerups.FirstOrDefault(x => x.X == px && x.Y == py);
        if (pickup is null || !p.Slots.Contains(null))
            return;
        if (_combatRng.NextDouble() < TrapChance && pickup.Kind != PowerupKind.RocketLauncher)
        {
            _powerups = _powerups.Where(x => x != pickup).ToList();
            _pendingTraps.Add((Time + TrapSoundSeconds + TrapPauseSeconds, p.X, p.Y));
            _events.Add(new TrapTriggered(p.Id));
            EventLog.Write(Time, $"Player {p.Id} triggered a trap powerup", p.X, p.Y);
            return;
        }
        if (!PowerupSystem.TryBank(p.Slots, pickup.Kind))
            return;
        _powerups = _powerups.Where(x => x != pickup).ToList();
        _events.Add(new PowerupCollected(p.Id));
    }

    /// <summary>Nearest live enemy the player has a clear line to; dead enemies are ignored.</summary>
    public Enemy? SnapTarget(PlayerState p)
    {
        Enemy? best = null;
        var bestDist = float.MaxValue;
        foreach (var e in _enemies)
        {
            if (e.IsDead)
                continue;
            var d = Dist(p, e.X, e.Y);
            if (d < bestDist && d <= MaxShotRange && HasLineOfSight(p, e.X, e.Y))
            {
                best = e;
                bestDist = d;
            }
        }
        return best;
    }

    private bool HasLineOfSight(PlayerState p, float tx, float ty)
    {
        float dx = tx - p.X, dy = ty - p.Y;
        var steps = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dy * dy) * 4));
        for (var s = 1; s < steps; s++)
            if (!Map.IsFloor((int)MathF.Floor(p.X + dx * s / steps), (int)MathF.Floor(p.Y + dy * s / steps)))
                return false;
        return true;
    }

    private static float Dist(PlayerState p, float x, float y) =>
        MathF.Sqrt((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y));

    /// <summary>Radius in tiles of the circle a shot can land in around the reticle; grows with distance.</summary>
    public float AimSpread(PlayerState p, float reticleX, float reticleY)
    {
        var dx = reticleX - p.X;
        var dy = reticleY - p.Y;
        return MathF.Sqrt(dx * dx + dy * dy) * SpreadPerTile;
    }

    private void Fire(PlayerState p, PlayerInput input)
    {
        if (Time < p.NextFireAt)
            return;
        p.NextFireAt = Time + FireInterval;
        if (p.RocketArmed)
        {
            LaunchRocket(p);
            return;
        }
        p.Shots++;

        var dx = MathF.Cos(p.Body.Facing);
        var dy = MathF.Sin(p.Body.Facing);
        float rx = input.AimX, ry = input.AimY;
        var spread = AimSpread(p, rx, ry);
        var snapped = false;
        if (SnapAimActive(p) && SnapTarget(p) is { } snap)
        {
            snapped = true;
            EventLog.Write(Time, $"Player {p.Id} aim snap in effect - shot locked onto enemy", snap.X, snap.Y);
            var len = Dist(p, snap.X, snap.Y);
            dx = (snap.X - p.X) / len;
            dy = (snap.Y - p.Y) / len;
        }
        else if (spread > 0)
        {
            var ang = _combatRng.NextSingle() * MathF.Tau;
            var rad = MathF.Sqrt(_combatRng.NextSingle()) * spread;
            rx += MathF.Cos(ang) * rad;
            ry += MathF.Sin(ang) * rad;
            var len = MathF.Sqrt((rx - p.X) * (rx - p.X) + (ry - p.Y) * (ry - p.Y));
            if (len > 0.001f)
            {
                dx = (rx - p.X) / len;
                dy = (ry - p.Y) / len;
            }
        }

        float x = p.X, y = p.Y;
        RangeTarget? hit = null;
        Enemy? guard = null;
        Hostage? shotHostage = null;
        var hitWall = false;
        var hitArmor = false;
        var radius = p.Body.Radius;
        for (var d = 0f; d < MaxShotRange && hit is null && guard is null && shotHostage is null && !hitArmor; d += 0.05f)
        {
            x = p.X + dx * d;
            y = p.Y + dy * d;
            var tx = (int)MathF.Floor(x);
            var ty = (int)MathF.Floor(y);
            if (!Map.InBounds(tx, ty) || !Map.IsFloor(tx, ty))
            {
                hitWall = true;
                break;
            }
            // Armor shrugs off ordinary bullets and stops them.
            if (_armors.Any(a => !a.IsDead && a.Contains(x, y)))
            {
                hitArmor = true;
                break;
            }
            hit = _targets.FirstOrDefault(t => t.X == tx && t.Y == ty);
            guard = _enemies.FirstOrDefault(e => !e.IsDead
                && (e.X - x) * (e.X - x) + (e.Y - y) * (e.Y - y) <= radius * radius);
            if (guard is null && !snapped)
                shotHostage = _hostages.FirstOrDefault(h => (h.X - x) * (h.X - x) + (h.Y - y) * (h.Y - y) <= radius * radius);
        }

        _events.Add(new PlayerFired(p.Id, p.X, p.Y, x, y));
        if (hitWall)
            foreach (var e in _enemies)
                e.ReactToShot(x, y, p.X, p.Y, EnemyOptions);
        if (shotHostage is not null)
        {
            EventLog.Write(Time, $"Hostage shot by player {p.Id} - mission failed", shotHostage.X, shotHostage.Y);
            _events.Add(new HostageKilled(_hostages.ToList().IndexOf(shotHostage)));
            EndRound(false, true);
            return;
        }
        if (guard is not null)
        {
            KillGuard(guard, p.Id);
            return;
        }
        if (Mode != GameMode.Range)
            return;
        if (hit is not null)
        {
            _targets.Remove(hit);
            p.TargetHits++;
        }
        else
            p.TargetMisses++;
    }

    /// <summary>Pops targets up on random visible floor tiles near the player every few seconds.</summary>
    private void UpdateTargets(PlayerState p)
    {
        if (Mode != GameMode.Range || _fog is null)
            return;
        _targets.RemoveAll(t => t.ExpiresAt <= Time);
        if (Time < _nextTargetAt || _targets.Count >= MaxTargets)
            return;
        _nextTargetAt = Time + 1.5f + (float)_rangeRng.NextDouble() * 2f;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var tx = (int)p.X + _rangeRng.Next(-8, 9);
            var ty = (int)p.Y + _rangeRng.Next(-8, 9);
            if (!Map.InBounds(tx, ty) || !Map.IsFloor(tx, ty) || !_fog.IsVisible(tx, ty))
                continue;
            var ddx = tx + 0.5f - p.X;
            var ddy = ty + 0.5f - p.Y;
            if (ddx * ddx + ddy * ddy < 9 || _targets.Any(t => t.X == tx && t.Y == ty))
                continue;
            _targets.Add(new RangeTarget { X = tx, Y = ty, ExpiresAt = Time + TargetLifetime });
            return;
        }
    }

    /// <summary>Plain-data view of the world; includes (and clears) any pending events.</summary>
    public WorldSnapshot GetSnapshot()
    {
        var players = _players.Select(p =>
        {
            var snap = SnapAimActive(p) ? SnapTarget(p) : null;
            var revealedEnemies = Enumerable.Range(0, _enemies.Count)
                .Where(i => (i < p.EnemyRevealUntil.Length && p.EnemyRevealUntil[i] > Time)
                    || (p.DroneRevealUntil.TryGetValue(_enemies[i], out var until) && until > Time))
                .ToArray();
            var revealedHostages = Enumerable.Range(0, _hostages.Count)
                .Where(i => i < p.HostageRevealUntil.Length && p.HostageRevealUntil[i] > Time)
                .ToArray();
            return new PlayerSnapshot(
                p.Id, p.X, p.Y, p.PrevX, p.PrevY, p.Body.Radius, p.Body.Facing, p.IsMoving, p.Stealth, p.IsDead, p.InputSeq,
                Math.Clamp(p.StillTime / ArmSeconds, 0f, 1f), p.PingRadius,
                p.Slots.ToArray(), Math.Max(0f, p.SnapAimUntil - Time),
                snap is null ? null : new SnapTargetSnapshot(snap.X, snap.Y),
                p.DroneActive ? new DroneSnapshot(p.DroneX, p.DroneY) : null,
                p.ExitRevealed, revealedEnemies, revealedHostages, p.Shots, p.TargetHits, p.TargetMisses, p.Paused,
                p.RocketAmmo, p.RocketArmed);
        }).ToList();
        var enemies = _enemies.Select((e, i) => new EnemySnapshot(i, e.X, e.Y, e.Facing, e.State, e.Awareness, e.IsDead)).ToList();
        var hostages = _hostages.Select((h, i) => new HostageSnapshot(
            i, h.X, h.Y, h.IsFollowing, h.IsCaptured,
            h.Captor is { } c && _enemies.IndexOf(c) is var ci && ci >= 0 ? ci : null, h.EscapeProgress)).ToList();
        var targets = _targets.Select(t => new TargetSnapshot(t.X, t.Y)).ToList();
        var level = new LevelSnapshot(_generation, Seed, _maze, _visionRadius, Mode, Difficulty, Round,
            HostageTotal, FirefightGuards, ArmSeconds, GuardIncreaseDue, Exit);
        return new WorldSnapshot(_tick, Time, level, players, enemies, hostages, _powerups, targets,
            new ScoreSnapshot(Wins, Losses), Phase, TakeEvents(),
            _armors.Select((a, i) => new ArmorSnapshot(i, a.X, a.Y, a.Heading, a.TurretAngle, a.IsDead, a.AimLevel)).ToList(),
            _rockets.Select(r => new RocketSnapshot(r.X, r.Y, MathF.Atan2(r.Dy, r.Dx))).ToList());
    }
}
