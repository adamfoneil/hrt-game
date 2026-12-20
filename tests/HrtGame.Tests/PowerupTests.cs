using HrtGame.Maps;
using Xunit;

namespace HrtGame.Tests;

public class PowerupTests
{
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
}
