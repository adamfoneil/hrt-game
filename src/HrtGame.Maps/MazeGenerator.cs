namespace HrtGame.Maps;

public sealed record MazeOptions
{
    /// <summary>Number of maze cells horizontally.</summary>
    public int CellsX { get; init; } = 12;

    /// <summary>Number of maze cells vertically.</summary>
    public int CellsY { get; init; } = 8;

    /// <summary>Smallest cell/corridor width in tiles.</summary>
    public int MinCorridorWidth { get; init; } = 1;

    /// <summary>Largest cell/corridor width in tiles.</summary>
    public int MaxCorridorWidth { get; init; } = 3;

    /// <summary>Chance (0..1) that a wall between two already-connected cells is opened, creating loops.</summary>
    public double LoopChance { get; init; } = 0.08;

    /// <summary>Chance (0..1) that a corridor is wide (at least 2 tiles, up to the max); otherwise it uses the minimum width.</summary>
    public double WideCorridorChance { get; init; } = 0.75;
}

/// <summary>
/// Generates mazes on a lattice of cells. Each lattice column/row gets its own width, so
/// corridors vary between 1 and N tiles wide. A randomised spanning tree guarantees that
/// every cell is reachable; extra openings add a few loops.
/// </summary>
public static class MazeGenerator
{
    public static TileMap Generate(int? seed = null, MazeOptions? options = null)
    {
        options ??= new MazeOptions();
        Validate(options);

        var rng = seed.HasValue ? new Random(seed.Value) : new Random();
        var nx = options.CellsX;
        var ny = options.CellsY;

        var colW = RandomSizes(rng, nx, options);
        var rowH = RandomSizes(rng, ny, options);
        var colX = Offsets(colW);
        var rowY = Offsets(rowH);

        var map = new TileMap(colX[^1] + 1, rowY[^1] + 1);

        for (var cy = 0; cy < ny; cy++)
        for (var cx = 0; cx < nx; cx++)
            Fill(map, colX[cx], rowY[cy], colW[cx], rowH[cy]);

        // Randomised DFS spanning tree over the cell lattice.
        var visited = new bool[nx * ny];
        var stack = new Stack<(int X, int Y)>();
        var startX = rng.Next(nx);
        var startY = rng.Next(ny);
        visited[startY * nx + startX] = true;
        stack.Push((startX, startY));

        while (stack.Count > 0)
        {
            var (x, y) = stack.Peek();
            var options4 = new List<(int X, int Y)>(4);
            foreach (var (dx, dy) in Directions)
            {
                int tx = x + dx, ty = y + dy;
                if (tx >= 0 && ty >= 0 && tx < nx && ty < ny && !visited[ty * nx + tx])
                    options4.Add((tx, ty));
            }

            if (options4.Count == 0)
            {
                stack.Pop();
                continue;
            }

            var next = options4[rng.Next(options4.Count)];
            visited[next.Y * nx + next.X] = true;
            Connect(map, rng, colX, rowY, colW, rowH, x, y, next.X, next.Y);
            stack.Push(next);
        }

        // Extra openings to create loops (right/down neighbours; already-open walls stay open).
        for (var cy = 0; cy < ny; cy++)
        for (var cx = 0; cx < nx; cx++)
        {
            if (cx + 1 < nx && rng.NextDouble() < options.LoopChance)
                Connect(map, rng, colX, rowY, colW, rowH, cx, cy, cx + 1, cy);
            if (cy + 1 < ny && rng.NextDouble() < options.LoopChance)
                Connect(map, rng, colX, rowY, colW, rowH, cx, cy, cx, cy + 1);
        }

        return map;
    }

    private static readonly (int, int)[] Directions = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    private static void Validate(MazeOptions o)
    {
        if (o.CellsX < 1 || o.CellsY < 1)
            throw new ArgumentException("Maze must have at least one cell in each direction.");
        if (o.MinCorridorWidth < 1 || o.MaxCorridorWidth < o.MinCorridorWidth)
            throw new ArgumentException("Invalid corridor width range.");
        if (o.WideCorridorChance is < 0 or > 1)
            throw new ArgumentException("WideCorridorChance must be between 0 and 1.");
    }

    /// <summary>
    /// Picks cell sizes: with probability <see cref="MazeOptions.WideCorridorChance"/> a size of at least 2
    /// (up to the max); otherwise the minimum width. Falls back to the plain range when no wide size exists.
    /// </summary>
    public static int[] RandomSizes(Random rng, int count, MazeOptions o)
    {
        var wideMin = Math.Max(2, o.MinCorridorWidth);
        var canBeWide = o.MaxCorridorWidth >= wideMin;
        var sizes = new int[count];
        for (var i = 0; i < count; i++)
        {
            if (!canBeWide)
                sizes[i] = rng.Next(o.MinCorridorWidth, o.MaxCorridorWidth + 1);
            else if (rng.NextDouble() < o.WideCorridorChance)
                sizes[i] = rng.Next(wideMin, o.MaxCorridorWidth + 1);
            else
                sizes[i] = o.MinCorridorWidth;
        }
        return sizes;
    }

    // Offsets include a 1-tile outer wall and 1-tile walls between cells; last entry is the map size - 1.
    private static int[] Offsets(int[] sizes)
    {
        var offsets = new int[sizes.Length + 1];
        var pos = 1;
        for (var i = 0; i < sizes.Length; i++)
        {
            offsets[i] = pos;
            pos += sizes[i] + 1;
        }
        offsets[^1] = pos - 1;
        return offsets;
    }

    private static void Fill(TileMap map, int x, int y, int w, int h)
    {
        for (var j = y; j < y + h; j++)
        for (var i = x; i < x + w; i++)
            map[i, j] = Tile.Floor;
    }

    private static void Connect(TileMap map, Random rng, int[] colX, int[] rowY, int[] colW, int[] rowH,
        int ax, int ay, int bx, int by)
    {
        if (ax != bx)
        {
            // Horizontal neighbours: open a door of random thickness in the wall between them.
            var left = Math.Min(ax, bx);
            var span = rowH[ay];
            var width = rng.Next(1, span + 1);
            var y = rowY[ay] + rng.Next(span - width + 1);
            Fill(map, colX[left] + colW[left], y, 1, width);
        }
        else
        {
            var top = Math.Min(ay, by);
            var span = colW[ax];
            var width = rng.Next(1, span + 1);
            var x = colX[ax] + rng.Next(span - width + 1);
            Fill(map, x, rowY[top] + rowH[top], width, 1);
        }
    }
}
