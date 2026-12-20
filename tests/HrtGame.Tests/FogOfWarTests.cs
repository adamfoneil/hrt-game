using HrtGame.Maps;
using Xunit;

namespace HrtGame.Tests;

public class FogOfWarTests
{
    private static TileMap OpenMap()
    {
        var map = new TileMap(40, 10);
        for (var y = 0; y < 10; y++)
            for (var x = 0; x < 40; x++)
                map[x, y] = Tile.Floor;
        return map;
    }

    [Fact]
    public void Facing_extends_view_forward_to_the_wall_with_the_same_width()
    {
        var map = OpenMap();
        map[20, 5] = Tile.Wall;
        var fog = new FogOfWar(map, 3f);
        fog.Update(2.5f, 5.5f, 0f);

        Assert.True(fog.IsVisible(19, 5));
        Assert.True(fog.IsVisible(20, 5));
        Assert.False(fog.IsVisible(21, 5));
        Assert.True(fog.IsVisible(15, 7));
        Assert.False(fog.IsVisible(15, 9));
        Assert.False(fog.IsVisible(2, 9));
    }
}