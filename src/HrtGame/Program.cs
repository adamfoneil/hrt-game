using HrtGame;
using HrtGame.Maps;

// Usage: HrtGame [seed] [cellsX] [cellsY] [visionRadius]
// seed: integer for a reproducible first map; cellsX/cellsY: maze size in cells (default 20x14);
// visionRadius: fog-of-war sight radius in tiles (default 5).
// --smoke (anywhere in args): render a few frames, print "SMOKE OK" and exit; used by CI.
var smoke = args.Contains("--smoke");
args = args.Where(a => a != "--smoke").ToArray();
int? seed = args.Length > 0 && int.TryParse(args[0], out var s) ? s : null;
var defaults = new MazeOptions();
var options = new MazeOptions
{
    CellsX = args.Length > 1 && int.TryParse(args[1], out var cx) && cx > 0 ? cx : defaults.CellsX,
    CellsY = args.Length > 2 && int.TryParse(args[2], out var cy) && cy > 0 ? cy : defaults.CellsY,
};
var vision = args.Length > 3 && float.TryParse(args[3], System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : 5f;

try
{
    RunGame(seed, options, vision, smoke);
}
catch (Exception ex)
{
    // Startup failures (e.g. missing native libs) otherwise abort with no message; leave a readable trace.
    var report = $"{DateTime.Now:O}\n{ex}\n";
    Console.Error.WriteLine(report);
    try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "hrtgame-crash.txt"), report); } catch { }
    try { File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "hrtgame-crash.txt"), report); } catch { }
    Environment.Exit(1);
}

static void RunGame(int? seed, MazeOptions options, float vision, bool smoke)
{
    using var game = new GameCore(seed, options, vision) { SmokeTest = smoke };
    game.Run();
    game.Shutdown();
}
