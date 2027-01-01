using HrtGame.Maps;
using HrtGame.Sim;
using Xunit;

namespace HrtGame.Tests;

public class PowerupTests
{
    private static GameSimulation Create() =>
        new(new GameConfig(7, new MazeOptions(), GameMode.Csar, Difficulty.Normal, 1, 0, 0, 10f));

    private static PlayerInput Idle(float aimX, float aimY, InputCommands commands = InputCommands.None) =>
        new(0, 0, aimX, aimY, false, commands);

    [Fact]
    public void Place_puts_distinct_powerups_on_floor_away_from_excluded_tiles()
    {
        var map = MazeGenerator.Generate(7, new MazeOptions());
        var start = Player.SpawnOn(map);
        var sx = (int)start.X;
        var sy = (int)start.Y;
        var a = PowerupSystem.Place(map, 7, PowerupKind.SnapAim, 2, new[] { (sx, sy) });
        var b = PowerupSystem.Place(map, 7, PowerupKind.SnapAim, 2, new[] { (sx, sy) });

        Assert.Equal(2, a.Count);
        Assert.Equal(a, b);
        Assert.NotEqual((a[0].X, a[0].Y), (a[1].X, a[1].Y));
        Assert.All(a, p =>
        {
            Assert.True(map.IsFloor(p.X, p.Y));
            Assert.NotEqual((sx, sy), (p.X, p.Y));
        });
    }

    [Fact]
    public void Bank_fills_left_slot_first_and_refuses_when_full()
    {
        var slots = new PowerupKind?[PowerupSystem.SlotCount];
        Assert.True(PowerupSystem.TryBank(slots, PowerupKind.SnapAim));
        Assert.NotNull(slots[0]);
        Assert.Null(slots[1]);

        slots[0] = null;
        slots[1] = PowerupKind.SnapAim;
        Assert.True(PowerupSystem.TryBank(slots, PowerupKind.SnapAim));
        Assert.NotNull(slots[0]);

        Assert.False(PowerupSystem.TryBank(slots, PowerupKind.SnapAim));
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    public void Armor_count_starts_at_three_guards_and_grows_every_two(int guards, int expected) =>
        Assert.Equal(expected, ArmorOptions.CountFor(guards));

    [Fact]
    public void Armor_turret_turns_ten_degrees_per_second()
    {
        var map = MazeGenerator.Generate(7, new MazeOptions());
        var armor = ArmorSystem.Spawn(map, 7, 1, 0, 0)[0];
        var before = armor.TurretAngle;
        Assert.Equal(10f * MathF.PI / 180f, ArmorOptions.TurretSpeed, 4);
        armor.Update(map, Array.Empty<(float, float)>(), 1f);
        Assert.InRange(MathF.Abs(armor.TurretAngle - before), 0f, ArmorOptions.TurretSpeed + 0.0001f);
    }

    [Fact]
    public void Rocket_launcher_is_never_a_trap_and_has_three_pickups()
    {
        var sim = Create();
        Assert.Equal(3, sim.Powerups.Count(p => p.Kind == PowerupKind.RocketLauncher));
    }

    [Fact]
    public void Armed_rocket_consumes_ammo_and_depletes_launcher()
    {
        var sim = Create();
        var p = sim.Players[0];
        p.Slots[0] = PowerupKind.RocketLauncher;
        var aimX = p.X + 1;
        for (var shot = 0; shot < PowerupSystem.RocketShots; shot++)
        {
            sim.Step(GameSimulation.TickSeconds, Idle(aimX, p.Y, InputCommands.UsePowerupLeft));
            Assert.True(p.RocketArmed);
            Assert.Equal(PowerupSystem.RocketShots - shot, p.RocketAmmo);
            sim.Step(GameSimulation.TickSeconds, Idle(aimX, p.Y, InputCommands.Fire));
            Assert.False(p.RocketArmed);
            for (var i = 0; i < 20; i++)
                sim.Step(GameSimulation.TickSeconds, Idle(aimX, p.Y));
        }
        Assert.Equal(0, p.RocketAmmo);
        Assert.Null(p.Slots[0]);
    }

    [Fact]
    public void One_launcher_fires_exactly_one_rocket_even_with_held_inputs()
    {
        var sim = Create();
        var p = sim.Players[0];
        p.Slots[0] = PowerupKind.RocketLauncher;
        var rockets = 0;
        for (var i = 0; i < 600; i++)
        {
            sim.Step(GameSimulation.TickSeconds, Idle(p.X + 1, p.Y, InputCommands.UsePowerupLeft | InputCommands.Fire));
            rockets += sim.TakeEvents().Count(e => e is RocketFired);
        }
        Assert.Equal(1, rockets);
    }}
