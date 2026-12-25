using HrtGame.Maps;
using HrtGame.Sim;
using Xunit;

namespace HrtGame.Tests;

public class MovementPredictorTests
{
    private static (GameSimulation Sim, MovementPredictor Predictor, PlayerState Me) Setup()
    {
        var sim = new GameSimulation(new GameConfig(7, new MazeOptions(), GameMode.Range, Difficulty.Normal, 1, 0, 0, 8f));
        var me = sim.Players[0];
        var predictor = new MovementPredictor(new PlayerStealthOptions());
        predictor.Reset(sim.Map, me.X, me.Y);
        return (sim, predictor, me);
    }

    [Fact]
    public void Reconciling_with_a_lagging_host_keeps_the_predicted_position()
    {
        var (sim, predictor, me) = Setup();
        var input = new PlayerInput(1, 0, me.X + 1, me.Y, false, InputCommands.None);
        var applied = new List<uint>();
        for (var i = 0; i < 10; i++)
            applied.Add(predictor.Record(input));
        var predicted = (predictor.X, predictor.Y);

        // The host has only processed the first 4 of the 10 inputs when the snapshot is taken.
        for (var i = 0; i < 4; i++)
            sim.Step(GameSimulation.TickSeconds, input);
        predictor.Reconcile(me.X, me.Y, applied[3]);

        Assert.Equal(predicted.Item1, predictor.X, 3);
        Assert.Equal(predicted.Item2, predictor.Y, 3);
        Assert.Equal(6, predictor.PendingCount);
    }

    [Fact]
    public void A_host_correction_is_blended_not_snapped()
    {
        var (_, predictor, me) = Setup();
        var before = predictor.View(1f);
        predictor.Reconcile(me.X + 0.5f, me.Y, 0);

        Assert.Equal(before.X, predictor.View(1f).X, 3);
        predictor.Decay(1f);
        Assert.Equal(me.X + 0.5f, predictor.View(1f).X, 2);
    }

    [Fact]
    public void Prediction_and_replay_respect_hostage_spacing()
    {
        var map = new TileMap(10, 10);
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                map[x, y] = Tile.Floor;
        var predictor = new MovementPredictor(new PlayerStealthOptions());
        predictor.Reset(map, 2, 2);
        var hostages = new[] { (X: 3f, Y: 2f) };
        var input = new PlayerInput(1, 0, 4, 2, false, InputCommands.None);
        for (var i = 0; i < 30; i++)
            predictor.Record(input, hostages);

        Assert.Equal(3f - Hostage.MinimumPlayerDistance, predictor.X, 5);
        predictor.Reconcile(2, 2, 0, hostages);
        Assert.Equal(3f - Hostage.MinimumPlayerDistance, predictor.X, 5);
    }
}
