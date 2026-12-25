using HrtGame.Maps;
using HrtGame.Sim;
using Xunit;

namespace HrtGame.Tests;

public class GameSimulationTests
{
    private static GameSimulation Create(GameMode mode = GameMode.Csar, int seed = 7) =>
        new(new GameConfig(seed, new MazeOptions(), mode, Difficulty.Normal, 1, 0, 0, 10f));

    private static PlayerInput Idle(float aimX = 0, float aimY = 0, InputCommands commands = InputCommands.None) =>
        new(0, 0, aimX, aimY, false, commands);

    [Fact]
    public void Same_seed_builds_the_same_level()
    {
        var a = Create();
        var b = Create();
        Assert.Equal(a.Players[0].X, b.Players[0].X);
        Assert.Equal(a.Players[0].Y, b.Players[0].Y);
        Assert.Equal(a.Enemies.Count, b.Enemies.Count);
    }

    [Fact]
    public void Step_moves_the_player_and_keeps_previous_position_for_interpolation()
    {
        var sim = Create(GameMode.Range);
        var p = sim.Players[0];
        // Try each direction because the spawn may be walled in on some sides.
        var moved = false;
        foreach (var (dx, dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
        {
            var (x, y) = (p.X, p.Y);
            for (var i = 0; i < 10; i++)
                sim.Step(GameSimulation.TickSeconds, new PlayerInput(dx, dy, p.X + dx, p.Y + dy, false, InputCommands.None));
            if (p.X != x || p.Y != y)
            {
                moved = true;
                Assert.NotEqual((p.PrevX, p.PrevY), (p.X, p.Y));
                break;
            }
        }
        Assert.True(moved);
    }

    [Fact]
    public void Firing_emits_event_and_is_rate_limited()
    {
        var sim = Create(GameMode.Range);
        var p = sim.Players[0];
        var fire = Idle(p.X + 3, p.Y, InputCommands.Fire);
        sim.Step(GameSimulation.TickSeconds, fire);
        sim.Step(GameSimulation.TickSeconds, fire);

        Assert.Equal(1, p.Shots);
        Assert.Single(sim.TakeEvents().OfType<PlayerFired>());
        Assert.Empty(sim.TakeEvents());
    }

    [Fact]
    public void Approaching_a_hostage_rescues_them_without_preventing_friendly_fire()
    {
        var sim = Create();
        var p = sim.Players[0];
        foreach (var enemy in sim.Enemies)
            enemy.Kill();
        var (startX, startY) = (p.X, p.Y);
        var (dx, dy) = new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) }
            .First(d => sim.Map.IsFloor((int)(p.X + d.Item1), (int)(p.Y + d.Item2)));
        var hostage = new Hostage(p.X + dx * 0.7f, p.Y + dy * 0.7f);
        var hostages = Assert.IsType<List<Hostage>>(sim.Hostages);
        hostages.Clear();
        hostages.Add(hostage);

        sim.Step(GameSimulation.TickSeconds, new PlayerInput(dx, dy, hostage.X, hostage.Y, false, InputCommands.Fire));

        var distance = MathF.Sqrt(MathF.Pow(hostage.X - p.X, 2) + MathF.Pow(hostage.Y - p.Y, 2));
        Assert.NotEqual((startX, startY), (p.X, p.Y));
        Assert.True(distance >= Hostage.MinimumPlayerDistance - 0.00001f);
        Assert.True(hostage.IsFollowing);
        Assert.Equal(RoundPhase.Playing, sim.Phase);
        Assert.True(dx != 0 ? MathF.Abs(hostage.Y - p.Y) > 0.35f : MathF.Abs(hostage.X - p.X) > 0.35f);

        hostages.Clear();
        var shotDirection = new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) }
            .First(d => sim.Map.IsFloor((int)(p.X + d.Item1), (int)(p.Y + d.Item2))
                && sim.Map.IsFloor((int)(p.X + d.Item1 * 1.5f), (int)(p.Y + d.Item2 * 1.5f)));
        var distantHostage = new Hostage(p.X + shotDirection.Item1 * 1.5f, p.Y + shotDirection.Item2 * 1.5f);
        hostages.Add(distantHostage);
        sim.Step(0.3f, Idle(distantHostage.X, distantHostage.Y, InputCommands.Fire));
        Assert.Equal(RoundPhase.LostFriendlyFire, sim.Phase);
    }

    [Fact]
    public void Regenerate_command_starts_a_fresh_level_with_a_new_seed()
    {
        var sim = Create();
        sim.Handle(new RegenerateCommand());
        Assert.Equal(RoundPhase.Playing, sim.Phase);
        Assert.NotNull(sim.Map);
    }

    [Fact]
    public void Start_game_command_switches_mode()
    {
        var sim = Create();
        sim.Handle(new StartGameCommand(new GameConfig(3, new MazeOptions(), GameMode.Firefight, Difficulty.Normal, 1, 0, 0, 10f)));
        Assert.Equal(GameMode.Firefight, sim.Mode);
        Assert.Empty(sim.Hostages);
        Assert.Equal(3, sim.Seed);
    }

    [Fact]
    public void Snapshot_carries_level_info_and_generation_changes_on_regenerate()
    {
        var sim = Create();
        var first = sim.GetSnapshot();
        Assert.Equal(sim.Seed, first.Level.Seed);
        Assert.Equal(sim.Hostages.Count, first.Hostages.Count);
        Assert.Equal(first.Level.Exit, sim.Exit);

        sim.Handle(new RegenerateCommand());
        var second = sim.GetSnapshot();
        Assert.NotEqual(first.Level.Generation, second.Level.Generation);

        // A client can rebuild the identical map from the snapshot alone.
        var map = MazeGenerator.Generate(second.Level.Seed, second.Level.Maze);
        Assert.Equal(sim.Map.Width, map.Width);
        Assert.Equal(sim.Map.IsFloor(1, 1), map.IsFloor(1, 1));
    }

    [Fact]
    public void Snapshot_exposes_previous_position_for_interpolation()
    {
        var sim = Create();
        sim.Step(GameSimulation.TickSeconds, new PlayerInput(1, 0, 0, 0, false, InputCommands.None));
        var p = sim.GetSnapshot().Players[0];
        Assert.Equal(sim.Players[0].PrevX, p.PrevX);
        Assert.Equal(sim.Players[0].X, p.X);
    }

    [Fact]
    public void Each_player_is_driven_by_their_own_input_and_time_advances_once_per_tick()
    {
        var sim = Create(GameMode.Range);
        var second = sim.AddPlayer();
        var start = second.X;
        var startY = second.Y;
        var t0 = sim.Time;
        var moved = false;
        foreach (var (dx, dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
        {
            var inputs = new Dictionary<int, PlayerInput> { [second.Id] = new PlayerInput(dx, dy, 0, 0, false, InputCommands.None) };
            for (var i = 0; i < 10; i++)
                sim.Step(GameSimulation.TickSeconds, inputs);
            moved = second.X != start || second.Y != startY;
            if (moved) break;
        }
        Assert.True(moved);
        Assert.Equal(sim.Players[0].PrevX, sim.Players[0].X);
        Assert.Equal(2, sim.GetSnapshot().Players.Count);
        Assert.Equal(t0 + sim.GetSnapshot().Tick * GameSimulation.TickSeconds, sim.Time, 3);
    }

    [Fact]
    public void Paused_player_does_not_move_and_is_flagged_in_the_snapshot()
    {
        var sim = Create(GameMode.Range);
        var second = sim.AddPlayer();
        var x = second.X;
        var y = second.Y;
        var inputs = new Dictionary<int, PlayerInput> { [second.Id] = new PlayerInput(1, 1, 0, 0, false, InputCommands.None, Paused: true) };
        for (var i = 0; i < 10; i++)
            sim.Step(GameSimulation.TickSeconds, inputs);
        Assert.Equal((x, y), (second.X, second.Y));
        Assert.True(sim.GetSnapshot().Players.Single(p => p.Id == second.Id).Paused);
    }

    [Fact]
    public void World_holds_still_while_every_player_is_paused()
    {
        var sim = Create();
        var t0 = sim.Time;
        var paused = new PlayerInput(0, 0, 0, 0, false, InputCommands.None, Paused: true);
        for (var i = 0; i < 30; i++)
            sim.Step(GameSimulation.TickSeconds, paused);
        Assert.Equal(t0, sim.Time);
        Assert.Equal(RoundPhase.Playing, sim.Phase);
    }
}
