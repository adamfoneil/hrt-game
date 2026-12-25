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
    public void Hostage_follows_player_after_touch_but_not_before()
    {
        var h = new Hostage(5.5f, 5.5f, 1);
        Assert.False(h.TryRescue(9, 5.5f));
        Assert.True(h.TryRescue(6, 5.5f));

        float px = 6;
        for (var i = 0; i < 300; i++)
        {
            px += 0.05f;
            h.Follow(px, 5.5f, 0.016f);
        }
        Assert.True(MathF.Abs(h.X - px) < 3f);
        Assert.True(h.X > 8f);
    }

    [Fact]
    public void Hostage_yields_ahead_of_player_moving_toward_it()
    {
        var map = new TileMap(10, 10);
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                map[x, y] = Tile.Floor;
        var h = new Hostage(2.8f, 2f);

        h.YieldFromPlayer(map, 2, 2, 3, 2);

        Assert.Equal(3f + Hostage.MinimumPlayerDistance, h.X, 5);
        Assert.Equal(2f, h.Y, 5);
        h.YieldFromPlayer(map, 3, 2, 2, 2);
        Assert.Equal(3f + Hostage.MinimumPlayerDistance, h.X, 5);
    }

    [Fact]
    public void Rushing_hostage_stops_before_player_and_can_touch_exit()
    {
        var h = new Hostage(2.5f, 3.5f);
        Assert.True(h.TryRescue(3.2f, 3.5f));
        var players = new[] { (X: 4.5f, Y: 3.5f) };
        var exit = new LevelExit(4, 3);

        h.Rush(4.5f, 3.5f, exit.CentreX, exit.CentreY, 2, players);

        Assert.Equal(4.5f - Hostage.MinimumPlayerDistance, h.X, 5);
        Assert.True(exit.TouchesHostage(h.X, h.Y));
    }

    [Fact]
    public void Movement_cannot_cross_another_player_even_with_a_large_step()
    {
        var players = new[] { (X: 3f, Y: 2f), (X: 5f, Y: 2f) };
        var fraction = Hostage.MovementFraction(1, 2, 8, 0, players);
        Assert.Equal((2f - Hostage.MinimumPlayerDistance) / 8f, fraction, 5);
        Assert.Equal(1f, Hostage.MovementFraction(2.5f, 2, -1, 0, players));
    }

    [Fact]
    public void Hostage_dodges_shot_when_near_player_but_not_when_far()
    {
        var map = new TileMap(10, 10);
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                map[x, y] = Tile.Floor;
        var close = new Hostage(2.5f, 2f);
        var players = new[] { (X: 2f, Y: 2f) };
            Assert.True(close.TryRescue(2f, 2f));

        Assert.True(close.DodgeLineOfFire(map, 2, 2, 1, 0, players));
        Assert.True(MathF.Abs(close.Y - 2f) > 0.35f);

        var far = new Hostage(3, 2);
        Assert.False(far.DodgeLineOfFire(map, 2, 2, 1, 0, players));
        Assert.Equal(3f, far.X);
        Assert.Equal(2f, far.Y);
    }

    [Fact]
    public void Exit_is_far_from_start_and_on_floor()
    {
        var map = MazeGenerator.Generate(7, new MazeOptions());
        var start = Player.SpawnOn(map);
        var exit = LevelExit.Place(map, 7, (int)start.X, (int)start.Y);
        Assert.True(map.IsFloor(exit.X, exit.Y));
        Assert.True(MathF.Abs(exit.X - start.X) + MathF.Abs(exit.Y - start.Y) > 10);
    }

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
        Assert.Equal(a.Select(h => (h.X, h.Y)), b.Select(h => (h.X, h.Y)));
    }
}
