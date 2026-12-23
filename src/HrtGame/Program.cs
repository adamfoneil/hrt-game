using HrtGame;
using HrtGame.Maps;

// Usage: HrtGame [seed] [cellsX] [cellsY] [visionRadius]
// seed: integer for a reproducible first map; cellsX/cellsY: maze size in cells (default 20x14);
// visionRadius: fog-of-war sight radius in tiles (default 5).
int? seed = args.Length > 0 && int.TryParse(args[0], out var s) ? s : null;
var options = new MazeOptions
{
    CellsX = args.Length > 1 && int.TryParse(args[1], out var cx) && cx > 0 ? cx : 20,
    CellsY = args.Length > 2 && int.TryParse(args[2], out var cy) && cy > 0 ? cy : 14,
};
var vision = args.Length > 3 && float.TryParse(args[3], System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : 5f;

using var game = new GameCore(seed, options, vision);
game.Run();
game.Shutdown();
