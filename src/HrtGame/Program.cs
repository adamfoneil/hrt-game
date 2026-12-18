using HrtGame;
using HrtGame.Maps;

// Usage: HrtGame [seed] [cellsX] [cellsY]
// seed: integer for a reproducible first map; cellsX/cellsY: maze size in cells (default 12x8).
int? seed = args.Length > 0 && int.TryParse(args[0], out var s) ? s : null;
var options = new MazeOptions
{
    CellsX = args.Length > 1 && int.TryParse(args[1], out var cx) && cx > 0 ? cx : 12,
    CellsY = args.Length > 2 && int.TryParse(args[2], out var cy) && cy > 0 ? cy : 8,
};

using var game = new GameCore(seed, options);
game.Run();
