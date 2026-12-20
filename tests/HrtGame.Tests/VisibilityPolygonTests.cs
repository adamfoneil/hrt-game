using HrtGame.Maps;
using Xunit;

namespace HrtGame.Tests;

public class VisibilityPolygonTests
{
    private static TileMap OpenMap(int w = 20, int h = 20)
    {
        var map = new TileMap(w, h);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                map[x, y] = Tile.Floor;
        return map;
    }

    [Fact]
    public void Open_floor_is_visible_up_to_the_radius()
    {
        var poly = VisibilityPolygon.Compute(OpenMap(), 10f, 10f, 5f);

        Assert.True(poly.Contains(13f, 10f));
        Assert.False(poly.Contains(16f, 10f));
    }

    [Fact]
    public void Wall_casts_a_shadow_behind_it_but_not_beside_it()
    {
        var map = OpenMap();
        map[12, 10] = Tile.Wall;
        var poly = VisibilityPolygon.Compute(map, 10.5f, 10.5f, 6f);

        Assert.True(poly.Contains(11.5f, 10.5f));
        Assert.False(poly.Contains(14.5f, 10.5f));
        Assert.True(poly.Contains(14.5f, 8.5f));
        Assert.Contains((12, 10), poly.Walls);
    }

    [Fact]
    public void Fog_explores_only_tiles_in_view()
    {
        var map = OpenMap();
        map[12, 10] = Tile.Wall;
        var fog = new FogOfWar(map, 6f);
        fog.Update(10.5f, 10.5f);

        Assert.True(fog.IsExplored(11, 10));
        Assert.True(fog.IsExplored(12, 10));
        Assert.False(fog.IsExplored(14, 10));
    }
}
