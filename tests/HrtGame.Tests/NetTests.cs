using HrtGame.Maps;
using HrtGame.Net;
using HrtGame.Sim;
using Xunit;

namespace HrtGame.Tests;

public class NetTests
{
    [Fact]
    public void Two_udp_clients_join_a_server_and_receive_snapshots_and_move()
    {
        var sim = new GameSimulation(new GameConfig(7, new MazeOptions(), GameMode.Range, Difficulty.Normal, 1, 0, 0, 8f));
        using var server = new NetServer(new GameHost(sim), port: 0);
        using var a = new NetClient("127.0.0.1", server.Port);
        using var b = new NetClient("127.0.0.1", server.Port);

        bool Pump(Func<bool> done)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                server.Poll(0.01f);
                a.Poll();
                b.Poll();
                if (done())
                    return true;
                Thread.Sleep(5);
            }
            return false;
        }

        Assert.True(Pump(() => a.Client.Latest?.Players.Count == 2 && b.Client.Latest is not null));
        Assert.NotEqual(a.Client.PlayerId, b.Client.PlayerId);

        var startX = b.Client.Latest!.Players[1].X;
        var startY = b.Client.Latest.Players[1].Y;
        var moved = false;
        foreach (var (dx, dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
        {
            b.Client.SendInput(new PlayerInput(dx, dy, 0, 0, false, InputCommands.None));
            moved = Pump(() => b.Client.Latest!.Players[1].X != startX || b.Client.Latest.Players[1].Y != startY);
            if (moved) break;
        }
        Assert.True(moved);
    }
}
