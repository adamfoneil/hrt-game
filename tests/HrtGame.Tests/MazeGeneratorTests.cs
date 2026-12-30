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
    public void No_passage_is_narrower_than_the_minimum_width()
    {
        // With a 2-tile minimum every floor tile must belong to a 2x2 block of floor.
        for (var seed = 0; seed < 50; seed++)
        {
            var map = MazeGenerator.Generate(seed, new MazeOptions { ClippedAreaCount = 0 });
            Assert.True(map.IsFullyConnected(), $"seed {seed}");
            for (var y = 0; y < map.Height; y++)
                for (var x = 0; x < map.Width; x++)
                {
                    if (!map.IsFloor(x, y))
                        continue;
                    var inBlock = false;
                    for (var oy = -1; oy <= 0 && !inBlock; oy++)
                        for (var ox = -1; ox <= 0 && !inBlock; ox++)
                            inBlock = map.IsFloor(x + ox, y + oy) && map.IsFloor(x + ox + 1, y + oy)
                                && map.IsFloor(x + ox, y + oy + 1) && map.IsFloor(x + ox + 1, y + oy + 1);
                    Assert.True(inBlock, $"narrow passage at {x},{y} seed {seed}");
                }
        }
    }

    [Theory]
    [InlineData(0.15)]
    [InlineData(0.05)]
    public void Clipped_parallelograms_open_wall_tiles_without_breaking_connectivity_or_area_limit(double fraction)
    {
        var options = new MazeOptions { MaxClippedAreaFraction = fraction };
        for (var seed = 0; seed < 50; seed++)
        {
            var original = MazeGenerator.Generate(seed, options with { ClippedAreaCount = 0 });
            var clipped = MazeGenerator.Generate(seed, options);

            var removedWalls = clipped.FloorCount - original.FloorCount;
            Assert.True(removedWalls > 0, $"seed {seed}");
            Assert.True(removedWalls <= (int)(clipped.Width * clipped.Height * fraction), $"seed {seed}");
            Assert.True(clipped.IsFullyConnected(), $"seed {seed}");
            Assert.Equal(Flatten(clipped), Flatten(MazeGenerator.Generate(seed, options)));
        }
    }

    [Fact]
    public void     Clipping_defaults_to_ten_percent_and_rejects_limits_above_fifteen_percent()
    {
            Assert.Equal(0.10, new MazeOptions().MaxClippedAreaFraction);
        Assert.Throws<ArgumentException>(() =>
            MazeGenerator.Generate(1, new MazeOptions { MaxClippedAreaFraction = 0.151 }));
    }

    [Fact]
    public void Corridor_widths_stay_within_configured_range_and_vary()
    {
        var sizes = MazeGenerator.RandomSizes(new Random(1), 5000, new MazeOptions());
        Assert.All(sizes, s => Assert.InRange(s, 2, 3));
        Assert.Contains(2, sizes);
        Assert.Contains(3, sizes);
    }

    [Fact]
    public void Same_seed_is_deterministic_with_default_widths()
    {
        var a = MazeGenerator.Generate(5);
        var b = MazeGenerator.Generate(5);
        Assert.Equal(a.FloorCount, b.FloorCount);
        Assert.Equal(a.Width, b.Width);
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
        var map = MazeGenerator.Generate(7, new MazeOptions { CellsX = 20, CellsY = 20, ClippedAreaCount = 0 });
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

    [Fact]
    public void Fog_blocks_line_of_sight_and_remembers_explored_tiles()
    {
        var map = new TileMap(9, 3);
        for (var x = 1; x <= 7; x++)
            map[x, 1] = Tile.Floor;
        map[4, 1] = Tile.Wall;

        var fog = new FogOfWar(map, 5f);
        fog.Update(1.5f, 1.5f);

        Assert.True(fog.IsVisible(3, 1));
        Assert.True(fog.IsVisible(4, 1));   // the blocking wall itself is seen
        Assert.False(fog.IsVisible(5, 1));  // hidden behind the wall
        Assert.False(fog.IsExplored(5, 1));

        fog.Update(7.5f, 1.5f);
        Assert.True(fog.IsVisible(5, 1));
        Assert.False(fog.IsVisible(2, 1));  // out of radius / behind wall
        Assert.True(fog.IsExplored(3, 1));  // remembered
    }

    [Fact]
    public void Fog_respects_radius()
    {
        var map = new TileMap(20, 3);
        for (var x = 1; x < 19; x++)
            map[x, 1] = Tile.Floor;
        var fog = new FogOfWar(map, 3f);
        fog.Update(1.5f, 1.5f);
        Assert.True(fog.IsVisible(4, 1));
        Assert.False(fog.IsVisible(6, 1));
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
