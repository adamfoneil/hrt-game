using System.Diagnostics;
using HrtGame.Maps;
using HrtGame.Net;
using HrtGame.Sim;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HrtGame.Server;

public sealed class GameServerService(IOptions<ServerOptions> options, ILogger<GameServerService> logger) : BackgroundService
{
    private readonly ServerOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        // Hand the thread back so host startup isn't blocked by the loop below.
        await Task.Yield();
        var sim = new GameSimulation(new GameConfig(Random.Shared.Next(), new MazeOptions { CellsX = _options.CellsX, CellsY = _options.CellsY }, _options.Mode, Difficulty.Normal, 1, 0, 0, 8f));
        using var server = new NetServer(new GameHost(sim), _options.Port)
        {
            Log = message => logger.LogInformation("{Message}", message)
        };
        logger.LogInformation("HRT server listening on UDP {Port} ({Mode}).", server.Port, _options.Mode);
        HrtGame.Sim.EventLog.Sink = message => logger.LogInformation("{Message}", message);

        if (await AddressFinder.FindPublicAsync() is { } publicAddress)
            logger.LogInformation("Join code: {Code}  (paste into Join game)", JoinCode.Encode(publicAddress, server.Port));
        else
            logger.LogWarning("Could not determine the public address; generate a code from it manually.");

        var clock = Stopwatch.StartNew();
        var last = clock.Elapsed.TotalSeconds;
        var nextStatus = last + _options.StatusEverySeconds;
        var lastStatusAt = last;
        long lastSent = 0, lastReceived = 0;
        var lastCount = 0;
        var errors = 0;
        var worstFrame = 0.0;

        while (!token.IsCancellationRequested)
        {
            var now = clock.Elapsed.TotalSeconds;
            var frame = now - last;
            worstFrame = Math.Max(worstFrame, frame);
            if (frame > _options.SlowFrameSeconds)
                logger.LogWarning("Slow server frame: {Ms:F0} ms (host machine overloaded or paused?)", frame * 1000);
            last = now;

            try
            {
                server.Poll((float)frame);
            }
            catch (Exception ex)
            {
                // One bad tick must not take the whole server down; log it and keep serving.
                errors++;
                logger.LogError(ex, "Error in server loop #{Count}", errors);
            }

            if (server.Host.ConnectionCount != lastCount)
            {
                lastCount = server.Host.ConnectionCount;
                logger.LogInformation("Players connected: {Count}", lastCount);
            }

            if (now >= nextStatus)
            {
                var span = now - lastStatusAt;
                var sent = server.BytesSent;
                var received = server.BytesReceived;
                logger.LogInformation(
                    "STATUS players={Players} phase={Phase} tick={Tick} up={Up:hh\\:mm\\:ss} out={Out:F1}KB/s in={In:F1}KB/s worstFrame={Worst:F0}ms errors={Errors}",
                    lastCount, sim.Phase, sim.Tick, TimeSpan.FromSeconds(now),
                    (sent - lastSent) / span / 1024, (received - lastReceived) / span / 1024, worstFrame * 1000, errors);
                foreach (var peer in server.DescribePeers())
                    logger.LogInformation("  peer {Peer}", peer);
                lastSent = sent;
                lastReceived = received;
                lastStatusAt = now;
                worstFrame = 0;
                nextStatus = now + _options.StatusEverySeconds;
            }

            Thread.Sleep(2);
        }

        logger.LogInformation("Stopping.");
    }
}
