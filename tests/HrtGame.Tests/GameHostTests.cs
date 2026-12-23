using HrtGame.Maps;
using HrtGame.Sim;
using Xunit;

namespace HrtGame.Tests;

public class GameHostTests
{
    private static (GameHost Host, GameClient A, GameClient B) Setup()
    {
        var sim = new GameSimulation(new GameConfig(7, new MazeOptions(), GameMode.Range, Difficulty.Normal, 1, 0, 0, 8f));
        var host = new GameHost(sim);
        GameClient? a = null, b = null;
        var idA = host.Connect(bytes => a!.Receive(bytes));
        a = new GameClient(bytes => host.Receive(idA, bytes));
        var idB = host.Connect(bytes => b!.Receive(bytes));
        b = new GameClient(bytes => host.Receive(idB, bytes));
        return (host, a, b);
    }

    [Fact]
    public void Snapshots_survive_the_wire_and_both_clients_see_both_players()
    {
        var (host, a, b) = Setup();
        host.Update(GameSimulation.TickSeconds * 3);
        Assert.NotNull(a.Latest);
        Assert.Equal(2, a.Latest!.Players.Count);
        Assert.Equal(a.Latest.Tick, b.Latest!.Tick);
        Assert.Equal(7, a.Latest.Level.Seed);
        Assert.Equal(0, a.PlayerId);
        Assert.Equal(1, b.PlayerId);
    }

    [Fact]
    public void Sequenced_inputs_are_applied_one_per_tick_and_acknowledged()
    {
        var (host, a, _) = Setup();
        host.Update(GameSimulation.TickSeconds);
        var start = a.Latest!.Players[0].X;
        var move = new PlayerInput(1, 0, start + 1, a.Latest.Players[0].Y, false, InputCommands.None);
        for (uint seq = 1; seq <= 5; seq++)
            a.SendInput(move, seq);

        host.Update(GameSimulation.TickSeconds * 2);
        Assert.Equal(2u, a.Latest!.Players[0].InputSeq);

        host.Update(GameSimulation.TickSeconds * 3);
        Assert.Equal(5u, a.Latest!.Players[0].InputSeq);
    }

    [Fact]
    public void Disconnecting_removes_the_player_and_announces_it()
    {
        var (host, a, b) = Setup();
        host.Update(GameSimulation.TickSeconds * 2);
        host.Disconnect(a.PlayerId!.Value);
        host.Update(GameSimulation.TickSeconds * 2);

        var players = b.Latest!.Players;
        Assert.Single(players);
        Assert.Equal(b.PlayerId, players[0].Id);
        Assert.Contains(b.TakeEvents(), e => e is PlayerLeft { PlayerId: 0 });
    }

    [Fact]
    public void Input_over_the_wire_moves_only_that_players_body()
    {
        var (host, a, b) = Setup();
        host.Update(GameSimulation.TickSeconds);
        var start = b.Latest!.Players[1];
        var moved = false;
        foreach (var (dx, dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
        {
            for (var i = 0; i < 10; i++)
            {
                b.SendInput(new PlayerInput(dx, dy, 0, 0, false, InputCommands.None));
                host.Update(GameSimulation.TickSeconds);
            }
            var now = b.Latest!.Players[1];
            moved = now.X != start.X || now.Y != start.Y;
            if (moved) break;
        }
        Assert.True(moved);
        Assert.Equal(a.Latest!.Players[0].X, a.Latest.Players[0].PrevX);
    }

    [Fact]
    public void Fire_command_is_not_lost_when_a_later_input_overwrites_it()
    {
        var (host, a, _) = Setup();
        host.Update(GameSimulation.TickSeconds);
        a.SendInput(new PlayerInput(0, 0, 3, 3, false, InputCommands.Fire));
        a.SendInput(new PlayerInput(0, 0, 3, 3, false, InputCommands.None));
        host.Update(GameSimulation.TickSeconds);
        Assert.Contains(a.TakeEvents(), e => e is PlayerFired);
    }
}
