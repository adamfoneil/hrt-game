using System.Diagnostics;
using HrtGame.Maps;
using HrtGame.Net;
using HrtGame.Sim;

// Usage: HrtGame.Server [port] [csar|firefight|range]
var port = args.Length > 0 && int.TryParse(args[0], out var p) ? p : NetProtocol.DefaultPort;
var mode = args.Length > 1 && Enum.TryParse<GameMode>(args[1], true, out var m) ? m : GameMode.Csar;

var sim = new GameSimulation(new GameConfig(Random.Shared.Next(), new MazeOptions(), mode, Difficulty.Normal, 1, 0, 0, 8f));
using var server = new NetServer(new GameHost(sim), port);
Console.WriteLine($"HRT server listening on UDP {server.Port} ({mode}). Ctrl+C to stop.");
if (await AddressFinder.FindPublicAsync() is { } publicAddress)
    Console.WriteLine($"Join code: {JoinCode.Encode(publicAddress, server.Port)}  (paste into Join game)");
else
    Console.WriteLine("Could not determine the public address; generate a code from it manually.");

var running = true;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; running = false; };

var clock = Stopwatch.StartNew();
var last = clock.Elapsed.TotalSeconds;
var lastCount = 0;
while (running)
{
    var now = clock.Elapsed.TotalSeconds;
    server.Poll((float)(now - last));
    last = now;
    if (server.Host.ConnectionCount != lastCount)
    {
        lastCount = server.Host.ConnectionCount;
        Console.WriteLine($"Players connected: {lastCount}");
    }
    Thread.Sleep(2);
}
