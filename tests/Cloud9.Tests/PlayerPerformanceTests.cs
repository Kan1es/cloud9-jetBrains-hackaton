using Cloud9.Analytics.Players.Performance;
using Cloud9.Analytics.Strategies.Features;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class PlayerPerformanceTests
{
    [Fact]
    public async Task UsesSeparateDenominatorsAndPreservesUnknownSurvivalAndZeroDeaths()
    {
        using var fixture = new GridFixture();
        var game = Entity("game", "g", new { map = new { name = "ascent" } });
        var first = Entity("round", "r1");
        var second = Entity("round", "r2");
        var a = Entity("player", "a", new { teamId = "t1" });
        var b = Entity("player", "b", new { teamId = "t2" });
        var c = Entity("player", "c");
        fixture.Write("players.jsonl.zst",
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "start-1", game, first),
            Packet(3, 3, "round-ended-freezetime", "live", first, state: Snapshot(null)),
            Packet(4, 4, "player-killed-player", "opening", a, b),
            Packet(5, 5, "player-teamkilled-player", "teamkill", b, c),
            Packet(6, 6, "game-ended-round", "end-1", game, first, Snapshot(true)),
            Packet(7, 7, "game-started-round", "start-2", game, second, Snapshot(null)),
            Packet(8, 8, "game-ended-round", "end-2", game, second),
            Packet(9, 9, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(10, 10, "grid-ended-feed", "close")
        ]);
        var service = new PlayerPerformanceService(new RoundFeatureExtractor(fixture.Extractor, fixture.Reconstructor));
        var players = await service.AnalyzeAsync("players.jsonl.zst");
        var attacker = Assert.Single(players, player => player.PlayerId == "a");
        var defender = Assert.Single(players, player => player.PlayerId == "b");
        Assert.Equal(new PlayerPerformanceTotals(2, 1, 0, 1, 1, 0, 1, 1), attacker.Total);
        Assert.Null(attacker.Total.KillDeathRatio);
        Assert.Equal(1d, attacker.Total.SurvivalRate);
        var split = Assert.Single(attacker.Splits);
        Assert.Equal(("ascent", "attacker", "sova"), (split.Map, split.Side, split.Agent));
        Assert.Equal(1, defender.Total.Deaths);
        Assert.Equal(1, defender.Total.OpeningDeaths);
        Assert.Equal(0d, defender.Total.KillDeathRatio);
        Assert.Equal(1, defender.Total.RoundsWithKnownSurvival);
    }

    private static object Snapshot(bool? alive) => new
    {
        games = new[] { new { id = "g", teams = new object[]
        {
            new { id = "t1", side = "attacker", players = new[] { new { id = "a", alive, character = new { name = "sova" } } } },
            new { id = "t2", side = "defender", players = new[] { new { id = "b" } } }
        } } }
    };
}
