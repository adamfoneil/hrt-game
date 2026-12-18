using HrtGame.Maps;
using Xunit;

namespace HrtGame.Tests;

public class MazeGeneratorTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(12345)]
    [InlineData(-7)]
    public void Maze_is_fully_connected(int seed)
    {
        var map = MazeGenerator.Generate(seed);
        Assert.True(map.FloorCount > 0);
        Assert.True(map.IsFullyConnected());
    }

    [Fact]
    public void Many_random_seeds_are_connected()
    {
        for (var seed = 0; seed < 200; seed++)
            Assert.True(MazeGenerator.Generate(seed, new MazeOptions { LoopChance = 0 }).IsFullyConnected(), $"seed {seed}");
    }

    [Fact]
    public void Same_seed_produces_identical_maps()
    {
        var a = MazeGenerator.Generate(99);
        var b = MazeGenerator.Generate(99);
        Assert.Equal(Flatten(a), Flatten(b));
    }

    [Fact]
    public void Different_seeds_produce_different_maps()
    {
        Assert.NotEqual(Flatten(MazeGenerator.Generate(1)), Flatten(MazeGenerator.Generate(2)));
    }

    [Fact]
    public void Map_is_enclosed_by_walls()
    {
        var map = MazeGenerator.Generate(5);
        for (var x = 0; x < map.Width; x++)
        {
            Assert.False(map.IsFloor(x, 0));
            Assert.False(map.IsFloor(x, map.Height - 1));
        }
        for (var y = 0; y < map.Height; y++)
        {
            Assert.False(map.IsFloor(0, y));
            Assert.False(map.IsFloor(map.Width - 1, y));
        }
    }

    [Fact]
    public void Corridor_widths_vary()
    {
        var map = MazeGenerator.Generate(7, new MazeOptions { CellsX = 20, CellsY = 20 });
        var widths = new HashSet<int>();
        for (var y = 0; y < map.Height; y++)
        {
            var run = 0;
            for (var x = 0; x <= map.Width; x++)
            {
                if (map.IsFloor(x, y)) { run++; continue; }
                if (run > 0) widths.Add(run);
                run = 0;
            }
        }
        Assert.True(widths.Count >= 3);
    }

    [Fact]
    public void Player_cannot_walk_through_walls()
    {
        var map = MazeGenerator.Generate(3);
        var player = Player.SpawnOn(map);
        foreach (var (dx, dy) in new[] { (0.2f, 0f), (-0.2f, 0f), (0f, 0.2f), (0f, -0.2f) })
            for (var i = 0; i < 500; i++)
            {
                player.Move(map, dx, dy);
                Assert.True(map.IsFloor((int)player.X, (int)player.Y));
            }
    }

    [Fact]
    public void Player_aims_toward_target()
    {
        var player = new Player(5, 5);
        player.AimAt(5, 10);
        Assert.Equal(MathF.PI / 2, player.Facing, 3);
    }

    private static string Flatten(TileMap m)
    {
        var chars = new char[m.Width * m.Height];
        for (var y = 0; y < m.Height; y++)
        for (var x = 0; x < m.Width; x++)
            chars[y * m.Width + x] = m.IsFloor(x, y) ? '.' : '#';
        return $"{m.Width}x{m.Height}:{new string(chars)}";
    }
}
