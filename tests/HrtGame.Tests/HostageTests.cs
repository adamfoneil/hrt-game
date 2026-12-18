using HrtGame.Maps;
using Xunit;

namespace HrtGame.Tests;

public class HostageTests
{
    [Theory]
    [InlineData(0, 5, CompassDirection.South)]
    [InlineData(0, -5, CompassDirection.North)]
    [InlineData(5, 0, CompassDirection.East)]
    [InlineData(-5, 0, CompassDirection.West)]
    [InlineData(2, 7, CompassDirection.South)]
    [InlineData(-8, 3, CompassDirection.West)]
    [InlineData(4, 4, CompassDirection.East)]
    public void Quadrant_follows_dominant_axis(float dx, float dy, CompassDirection expected) =>
        Assert.Equal(expected, HostageSystem.QuadrantFor(dx, dy));

    [Fact]
    public void Compass_points_to_nearest_hostage()
    {
        var hostages = new[] { new Hostage(0.5f, 30.5f), new Hostage(20.5f, 0.5f) };
        var state = HostageSystem.Evaluate(15.5f, 0.5f, hostages);
        Assert.Equal(CompassDirection.East, state.Direction);
    }

    [Fact]
    public void No_hostages_means_no_direction()
    {
        var state = HostageSystem.Evaluate(1, 1, Array.Empty<Hostage>());
        Assert.Null(state.Direction);
        Assert.False(state.InRange);
    }

    [Theory]
    [InlineData(9.9f, true)]
    [InlineData(10f, true)]
    [InlineData(10.1f, false)]
    public void Proximity_light_uses_radius(float distance, bool inRange)
    {
        var state = HostageSystem.Evaluate(0, 0, new[] { new Hostage(distance, 0) }, 10f);
        Assert.Equal(inRange, state.InRange);
    }

    [Fact]
    public void Placement_is_on_distinct_floor_tiles_and_avoids_start()
    {
        var map = MazeGenerator.Generate(5);
        var start = Player.SpawnOn(map);
        int sx = (int)start.X, sy = (int)start.Y;

        var hostages = HostageSystem.Place(map, 5, 20, sx, sy);

        Assert.Equal(20, hostages.Count);
        Assert.Equal(20, hostages.Select(h => ((int)h.X, (int)h.Y)).Distinct().Count());
        Assert.All(hostages, h =>
        {
            Assert.True(map.IsFloor((int)h.X, (int)h.Y));
            Assert.False((int)h.X == sx && (int)h.Y == sy);
        });
    }

    [Fact]
    public void Placement_is_reproducible_per_seed()
    {
        var map = MazeGenerator.Generate(77);
        var a = HostageSystem.Place(map, 77, 3, 1, 1);
        var b = HostageSystem.Place(map, 77, 3, 1, 1);
        Assert.Equal(a, b);
    }
}
