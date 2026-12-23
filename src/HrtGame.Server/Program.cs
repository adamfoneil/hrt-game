using System.Diagnostics;
using HrtGame.Maps;
using HrtGame.Net;
using HrtGame.Sim;

// Usage: HrtGame.Server [port] [csar|firefight|range]
// Everything is logged to stdout with timestamps, so `journalctl -u hrt-server` (systemd) or the console shows the full history.
var port = args.Length > 0 && int.TryParse(args[0], out var p) ? p : NetProtocol.DefaultPort;
var mode = args.Length > 1 && Enum.TryParse<GameMode>(args[1], true, out var m) ? m : GameMode.Csar;

static void Log(string message) => Console.WriteLine($"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z {message}");

AppDomain.CurrentDomain.UnhandledException += (_, e) => Log($"FATAL unhandled exception: {e.ExceptionObject}");

var sim = new GameSimulation(new GameConfig(Random.Shared.Next(), new MazeOptions(), mode, Difficulty.Normal, 1, 0, 0, 8f));
using var server = new NetServer(new GameHost(sim), port) { Log = Log };
Log($"HRT server listening on UDP {server.Port} ({mode}). Ctrl+C to stop.");
if (await AddressFinder.FindPublicAsync() is { } publicAddress)
    Log($"Join code: {JoinCode.Encode(publicAddress, server.Port)}  (paste into Join game)");
else
    Log("Could not determine the public address; generate a code from it manually.");

var running = true;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; running = false; };

const double StatusEverySeconds = 10;
const double SlowFrameSeconds = 0.1;
var clock = Stopwatch.StartNew();
var last = clock.Elapsed.TotalSeconds;
var nextStatus = last + StatusEverySeconds;
var lastStatusAt = last;
long lastSent = 0, lastReceived = 0;
var lastCount = 0;
var errors = 0;
var worstFrame = 0.0;

while (running)
{
    var now = clock.Elapsed.TotalSeconds;
    var frame = now - last;
    worstFrame = Math.Max(worstFrame, frame);
    if (frame > SlowFrameSeconds)
        Log($"WARN slow server frame: {frame * 1000:F0} ms (host machine overloaded or paused?)");
    last = now;

    try
    {
        server.Poll((float)frame);
    }
    catch (Exception ex)
    {
        // One bad tick must not take the whole server down; log it and keep serving.
        errors++;
        Log($"ERROR in server loop #{errors}: {ex}");
    }

    if (server.Host.ConnectionCount != lastCount)
    {
        lastCount = server.Host.ConnectionCount;
        Log($"Players connected: {lastCount}");
    }

    if (now >= nextStatus)
    {
        var span = now - lastStatusAt;
        var sent = server.BytesSent;
        var received = server.BytesReceived;
        Log($"STATUS players={lastCount} phase={sim.Phase} tick={sim.Tick} up={TimeSpan.FromSeconds(now):hh\\:mm\\:ss} " +
            $"out={(sent - lastSent) / span / 1024:F1}KB/s in={(received - lastReceived) / span / 1024:F1}KB/s " +
            $"worstFrame={worstFrame * 1000:F0}ms errors={errors}");
        foreach (var peer in server.DescribePeers())
            Log($"  peer {peer}");
        lastSent = sent;
        lastReceived = received;
        lastStatusAt = now;
        worstFrame = 0;
        nextStatus = now + StatusEverySeconds;
    }
    Thread.Sleep(2);
}

Log("Stopping.");
