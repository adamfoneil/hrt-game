using HrtGame.Maps;
using Xunit;

namespace HrtGame.Tests;

public class EnemyTests
{
    private static TileMap OpenRoom()
    {
        var map = new TileMap(40, 9);
        for (var y = 1; y < 8; y++)
            for (var x = 1; x < 39; x++)
                map[x, y] = Tile.Floor;
        return map;
    }

    private static Enemy EnemyFacingEast() =>
        new(new List<(float, float)> { (2.5f, 4.5f), (3.5f, 4.5f) }, 0);

    [Fact]
    public void Player_in_cone_is_recognised_after_recognition_time()
    {
        var map = OpenRoom();
        var o = new EnemyOptions();
        var enemy = EnemyFacingEast();
        enemy.Update(map, 8.5f, 4.5f, 1f, o, 0.1f);
        Assert.Equal(EnemyState.Suspicious, enemy.State);
        for (var i = 0; i < 20; i++)
            enemy.Update(map, 8.5f, 4.5f, 1f, o, 0.1f);
        Assert.Equal(EnemyState.Engaging, enemy.State);
    }

    [Fact]
    public void Stealth_shrinks_detection_range()
    {
        var map = OpenRoom();
        var enemy = EnemyFacingEast();
        Assert.True(enemy.Detects(map, 10.5f, 4.5f, new EnemyOptions(), 1f));
        Assert.False(enemy.Detects(map, 10.5f, 4.5f, new EnemyOptions(), 1f / 3f));
    }

    [Fact]
    public void Wall_blocks_sight_and_awareness_clears()
    {
        var map = OpenRoom();
        var o = new EnemyOptions();
        var enemy = EnemyFacingEast();
        enemy.Update(map, 8.5f, 4.5f, 1f, o, 0.5f);
        Assert.True(enemy.Awareness > 0);
        for (var y = 1; y < 8; y++)
            map[6, y] = Tile.Wall;
        enemy.Update(map, 8.5f, 4.5f, 1f, o, 1f);
        Assert.Equal(0f, enemy.Awareness);
    }

    [Fact]
    public void Difficulty_scales_enemy_counts()
    {
        var map = OpenRoom();
        var easy = EnemySystem.Spawn(map, 1, EnemyOptions.For(Difficulty.Easy), 1.5f, 1.5f).Count;
        var hard = EnemySystem.Spawn(map, 1, EnemyOptions.For(Difficulty.Hard), 1.5f, 1.5f).Count;
        Assert.True(hard > easy);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(12345)]
    public void Spawn_works_on_generated_maze(int seed)
    {
        var map = MazeGenerator.Generate(seed, new MazeOptions());
        var player = Player.SpawnOn(map);
        var enemies = EnemySystem.Spawn(map, seed, new EnemyOptions(), player.X, player.Y);
        Assert.Equal(2, enemies.Count);
        foreach (var e in enemies)
            for (var i = 0; i < 2000; i++)
                e.Update(map, player.X, player.Y, 1f, new EnemyOptions(), 0.05f);
    }
}
