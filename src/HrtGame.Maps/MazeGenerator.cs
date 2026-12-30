namespace HrtGame.Maps;

public sealed record MazeOptions
{
    /// <summary>Number of maze cells horizontally.</summary>
    public int CellsX { get; init; } = 20;

    /// <summary>Number of maze cells vertically.</summary>
    public int CellsY { get; init; } = 14;

    /// <summary>Smallest cell/corridor/door width in tiles (default 2: no passage is narrower).</summary>
    public int MinCorridorWidth { get; init; } = 2;

    /// <summary>Largest cell/corridor width in tiles.</summary>
    public int MaxCorridorWidth { get; init; } = 3;

    /// <summary>
    /// Chance (0..1) that a wall between two cells is opened, creating loops. A fresh maze has ~95 tree
    /// openings and ~77 closed walls, so 0.35 adds roughly 27 extra openings (~28% more).
    /// </summary>
    public double LoopChance { get; init; } = 0.35;

    /// <summary>Number of randomly placed parallelogram regions to clip from the maze.</summary>
    public int ClippedAreaCount { get; init; } = 3;

    /// <summary>Maximum fraction of map tiles that clipping may open (up to 15%).</summary>
    public double MaxClippedAreaFraction { get; init; } = 0.10;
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
            Connect(map, rng, options.MinCorridorWidth, colX, rowY, colW, rowH, x, y, next.X, next.Y);
            stack.Push(next);
        }

        // Extra openings to create loops (right/down neighbours; already-open walls stay open).
        for (var cy = 0; cy < ny; cy++)
            for (var cx = 0; cx < nx; cx++)
            {
                if (cx + 1 < nx && rng.NextDouble() < options.LoopChance)
                    Connect(map, rng, options.MinCorridorWidth, colX, rowY, colW, rowH, cx, cy, cx + 1, cy);
                if (cy + 1 < ny && rng.NextDouble() < options.LoopChance)
                    Connect(map, rng, options.MinCorridorWidth, colX, rowY, colW, rowH, cx, cy, cx, cy + 1);
            }

        ClipParallelograms(map, rng, options.ClippedAreaCount, options.MaxClippedAreaFraction);
        return map;
    }

    private static readonly (int, int)[] Directions = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    private static void Validate(MazeOptions o)
    {
        if (o.CellsX < 1 || o.CellsY < 1)
            throw new ArgumentException("Maze must have at least one cell in each direction.");
        if (o.MinCorridorWidth < 1 || o.MaxCorridorWidth < o.MinCorridorWidth)
            throw new ArgumentException("Invalid corridor width range.");
        if (o.ClippedAreaCount < 0 || !(o.MaxClippedAreaFraction >= 0 && o.MaxClippedAreaFraction <= 0.15))
            throw new ArgumentException("Invalid maze clipping options.");
    }

    private static void ClipParallelograms(TileMap map, Random rng, int areaCount, double maxAreaFraction)
    {
        var maxRemoved = (int)(map.Width * map.Height * maxAreaFraction);
        if (areaCount == 0 || maxRemoved == 0 || map.Width < 3 || map.Height < 3)
            return;

        var removed = 0;
        for (var area = 0; area < areaCount && removed < maxRemoved; area++)
        {
            var remainingAreas = areaCount - area;
            var areaBudget = Math.Max(1, (maxRemoved - removed) / remainingAreas);
            var areaLimit = removed + areaBudget;
            var footprintArea = Math.Max(4, areaBudget * 2.5);
            var aspect = 0.8 + rng.NextDouble() * 0.8;
            var width = Math.Clamp((int)Math.Sqrt(footprintArea * aspect), 1, map.Width - 2);
            var height = Math.Clamp((int)(footprintArea / width), 1, map.Height - 2);
            var centerX = rng.Next(1, map.Width - 1);
            var centerY = rng.Next(1, map.Height - 1);
            var angle = rng.NextDouble() * Math.PI;
            var shear = rng.NextDouble() * 0.8 - 0.4;
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            var footprint = new bool[map.Width, map.Height];
            var minX = Math.Max(1, (int)(centerX - width - height));
            var maxX = Math.Min(map.Width - 2, (int)(centerX + width + height));
            var minY = Math.Max(1, (int)(centerY - width - height));
            var maxY = Math.Min(map.Height - 2, (int)(centerY + width + height));

            for (var y = minY; y <= maxY; y++)
                for (var x = minX; x <= maxX; x++)
                {
                    var dx = x - centerX;
                    var dy = y - centerY;
                    var localY = -sin * dx + cos * dy;
                    var localX = cos * dx + sin * dy - shear * localY;
                    footprint[x, y] = Math.Abs(localX) <= width / 2.0 && Math.Abs(localY) <= height / 2.0;
                }

            var queued = new bool[map.Width, map.Height];
            var queue = new Queue<(int X, int Y)>();
            for (var y = minY; y <= maxY; y++)
                for (var x = minX; x <= maxX; x++)
                    if (footprint[x, y] && !map.IsFloor(x, y) && HasFloorNeighbour(map, x, y))
                    {
                        queue.Enqueue((x, y));
                        queued[x, y] = true;
                    }

            while (queue.Count > 0 && removed < areaLimit)
            {
                var (x, y) = queue.Dequeue();
                if (map.IsFloor(x, y))
                    continue;
                map[x, y] = Tile.Floor;
                removed++;

                foreach (var (dx, dy) in Directions)
                {
                    var nx = x + dx;
                    var ny = y + dy;
                    if (nx >= minX && nx <= maxX && ny >= minY && ny <= maxY
                        && footprint[nx, ny] && !queued[nx, ny] && !map.IsFloor(nx, ny))
                    {
                        queue.Enqueue((nx, ny));
                        queued[nx, ny] = true;
                    }
                }
            }
        }
    }

    private static bool HasFloorNeighbour(TileMap map, int x, int y) =>
        Directions.Any(direction => map.IsFloor(x + direction.Item1, y + direction.Item2));

    public static int[] RandomSizes(Random rng, int count, MazeOptions o)
    {
        var sizes = new int[count];
        for (var i = 0; i < count; i++)
            sizes[i] = rng.Next(o.MinCorridorWidth, o.MaxCorridorWidth + 1);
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

    private static void Connect(TileMap map, Random rng, int minWidth, int[] colX, int[] rowY, int[] colW, int[] rowH,
        int ax, int ay, int bx, int by)
    {
        if (ax != bx)
        {
            // Horizontal neighbours: open a door of random thickness in the wall between them.
            var left = Math.Min(ax, bx);
            var span = rowH[ay];
            var width = rng.Next(minWidth, span + 1);
            var y = rowY[ay] + rng.Next(span - width + 1);
            Fill(map, colX[left] + colW[left], y, 1, width);
        }
        else
        {
            var top = Math.Min(ay, by);
            var span = colW[ax];
            var width = rng.Next(minWidth, span + 1);
            var x = colX[ax] + rng.Next(span - width + 1);
            Fill(map, x, rowY[top] + rowH[top], width, 1);
        }
    }
}
