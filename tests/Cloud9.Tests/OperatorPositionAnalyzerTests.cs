using Cloud9.Analytics.Operator.Positions;
using Cloud9.Analytics.Operator.Tracking;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class OperatorPositionAnalyzerTests
{
    [Fact]
    public async Task JoinsOnlyTheHolderAndUsesStartInclusiveEndExclusiveEventOrder()
    {
        var result = await AnalyzeAsync(
            Packet(3, 3, "player-moved-player", "before", Player("a", 900, 0)),
            Packet(4, 3, "player-pickedUp-item", "pickup", Player("a", -10, 10), Operator),
            Packet(5, 4, "player-moved-player", "other-player", Player("b", 900, 0)),
            Packet(6, 5, "round-ended-freezetime", "live", Round),
            Packet(7, 6, "player-moved-player", "retained", Player("a", 10, 20)),
            Packet(8, 7, "player-moved-player", "rollback", Player("a", 900, 0), correlation: "undo"),
            Packet(9, 8, "player-!moved-player", "undo", Player("a", 10, 20), correlation: "undo"),
            Packet(10, 8, "player-dropped-item", "drop", Player("a", 900, 0), Operator),
            Packet(11, 8, "player-moved-player", "after", Player("a", 900, 0)));

        var interval = Assert.Single(result.Intervals);
        Assert.True(interval.HasPositions);
        Assert.True(interval.HasRoundClock);
        Assert.Collection(interval.Samples,
            sample => { Assert.Equal("pickup", sample.Source.Id); Assert.Equal(-2000, sample.RoundTimeMs); },
            sample => { Assert.Equal("retained", sample.Source.Id); Assert.Equal(1000, sample.RoundTimeMs); });
        Assert.Equal(new[] { new OperatorTimingBucket(-5000, 1), new OperatorTimingBucket(0, 1) },
            result.TimingDistribution);
        Assert.Equal(new[] { new OperatorPositionCell("ascent", null, -1, 0, 1), new OperatorPositionCell("ascent", null, 0, 0, 1) },
            result.SpatialDistribution);
    }

    [Fact]
    public async Task PreservesIntervalsWithoutCoordinatesAndCountsSamplesWithoutRoundClock()
    {
        var result = await AnalyzeAsync(
            Packet(3, 3, "player-moved-player", "stale", Player("a", 10, 20)),
            Packet(4, 4, "player-pickedUp-item", "pickup-a", Entity("player", "a"), Operator),
            Packet(5, 5, "player-dropped-item", "drop-a", Entity("player", "a"), Operator),
            Packet(6, 6, "player-pickedUp-item", "pickup-b", Player("b", 0, 0), Operator));

        Assert.Collection(result.Intervals,
            first => { Assert.False(first.HasPositions); Assert.False(first.HasRoundClock); },
            second => { Assert.True(second.HasPositions); Assert.Null(Assert.Single(second.Samples).RoundTimeMs); });
        Assert.Equal(1, result.SamplesWithoutRoundTime);
        Assert.Empty(result.TimingDistribution);
        Assert.Equal(1, Assert.Single(result.SpatialDistribution).SampleCount);
    }

    private static async Task<OperatorPositionAnalysis> AnalyzeAsync(params object[] entries)
    {
        using var fixture = new GridFixture();
        const string file = "positions.jsonl.zst";
        var game = Entity("game", "g", new { map = new { name = "ascent" } });
        fixture.Write(file,
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "round", game, Round),
            .. entries,
            Packet(90, 90, "game-ended-round", "end", game, Round),
            Packet(91, 91, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(92, 92, "grid-ended-feed", "close")
        ]);
        var service = new OperatorPositionAnalyzer(new OperatorWeaponTracker(fixture.Reader), fixture.Reconstructor);
        return await service.AnalyzeAsync(file);
    }

    private static object Player(string id, int x, int y) => Entity("player", id, new { game = new { position = new { x, y } } });
    private static object Round => Entity("round", "r");
    private static object Operator => Entity("item", "operator");
}
