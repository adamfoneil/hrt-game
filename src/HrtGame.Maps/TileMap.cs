namespace HrtGame.Maps;

public enum Tile : byte
{
    Wall = 0,
    Floor = 1,
}

public sealed class TileMap
{
    private readonly Tile[] _tiles;

    public TileMap(int width, int height)
    {
        Width = width;
        Height = height;
        _tiles = new Tile[width * height];
    }

    public int Width { get; }
    public int Height { get; }

    public Tile this[int x, int y]
    {
        get => InBounds(x, y) ? _tiles[y * Width + x] : Tile.Wall;
        set => _tiles[y * Width + x] = value;
    }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public bool IsFloor(int x, int y) => this[x, y] == Tile.Floor;

    public int FloorCount => _tiles.Count(t => t == Tile.Floor);

    /// <summary>True when every floor tile is reachable from every other (4-neighbour).</summary>
    public bool IsFullyConnected()
    {
        var start = Array.IndexOf(_tiles, Tile.Floor);
        if (start < 0)
            return true;

        var seen = new bool[_tiles.Length];
        var stack = new Stack<int>();
        stack.Push(start);
        seen[start] = true;
        var count = 0;

        while (stack.Count > 0)
        {
            var i = stack.Pop();
            count++;
            int x = i % Width, y = i / Width;
            Visit(x + 1, y);
            Visit(x - 1, y);
            Visit(x, y + 1);
            Visit(x, y - 1);
        }

        return count == FloorCount;

        void Visit(int nx, int ny)
        {
            if (!IsFloor(nx, ny))
                return;
            var ni = ny * Width + nx;
            if (seen[ni])
                return;
            seen[ni] = true;
            stack.Push(ni);
        }
    }
}
