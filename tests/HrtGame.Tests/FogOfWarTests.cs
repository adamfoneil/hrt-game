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
    public void Look_reveals_distant_tiles_without_exploring_them_and_is_forgotten()
    {
        var fog = new FogOfWar(OpenMap(), 3f);
        fog.Update(2.5f, 5.5f);
        fog.UpdateLook(30.5f, 5.5f);

        Assert.True(fog.IsVisible(30, 5));
        Assert.True(fog.IsLookVisible(30, 5));
        Assert.False(fog.IsExplored(30, 5));

        fog.ClearLook();
        Assert.False(fog.IsVisible(30, 5));
        Assert.False(fog.IsExplored(30, 5));
    }
}
