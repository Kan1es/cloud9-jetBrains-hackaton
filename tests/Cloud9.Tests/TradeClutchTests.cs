using Cloud9.Analytics.Players.Advanced;
using Cloud9.Analytics.Strategies.Features;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class TradeClutchTests
{
    [Theory]
    [InlineData(5000, true)]
    [InlineData(4999, false)]
    public async Task FindsTradesAtInclusiveWindowAndClutchOutcomes(int window, bool expectTrade)
    {
        using var fixture = new GridFixture();
        const string file = "advanced.jsonl.zst";
        var game = Entity("game", "g");
        var round = Entity("round", "r");
        var second = Entity("round", "unknown");
        var a1 = Player("a1", "a");
        var a2 = Player("a2", "a");
        var b1 = Player("b1", "b");
        var b2 = Player("b2", "b");
        fixture.Write(file,
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "start", game, round),
            Packet(3, 3, "round-ended-freezetime", "live", round, state: Roster()),
            Packet(4, 4, "player-killed-player", "first-death", b1, a1),
            Packet(5, 9, "player-killed-player", "retaliation", a2, b1),
            Packet(6, 10, "player-killed-player", "last-kill", a2, b2),
            Packet(7, 11, "team-won-round", "winner", Entity("team", "a"), round),
            Packet(8, 12, "game-ended-round", "end", game, round),
            Packet(9, 13, "game-started-round", "new", game, second),
            Packet(10, 14, "round-ended-freezetime", "live-new", second),
            Packet(11, 15, "game-ended-round", "end-new", game, second),
            Packet(12, 16, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(13, 17, "grid-ended-feed", "close")
        ]);
        var service = new TradeClutchService(new RoundFeatureExtractor(fixture.Extractor, fixture.Reconstructor),
            fixture.Reconstructor);
        var results = await service.ReadAsync(file, window).ToArrayAsync();
        Assert.Collection(results, first =>
        {
            Assert.Equal(3, first.TradeEligibleDeaths);
            Assert.True(first.HasClutchBaseline);
            if (expectTrade)
            {
                var trade = Assert.Single(first.Trades);
                Assert.Equal(("first-death", "retaliation", "a1", "a2", 5000L),
                    (trade.Death.Id, trade.Retaliation.Id, trade.TradedPlayerId, trade.TraderId, trade.LatencyMs));
            }
            else
            {
                Assert.Empty(first.Trades);
            }
            Assert.Collection(first.Clutches,
                clutch => { Assert.Equal("a2", clutch.PlayerId); Assert.Equal(2, clutch.OpponentsAlive); Assert.True(clutch.Success); },
                clutch => { Assert.Equal("b2", clutch.PlayerId); Assert.Equal(1, clutch.OpponentsAlive); Assert.False(clutch.Success); });
        }, unknown =>
        {
            Assert.False(unknown.HasClutchBaseline);
            Assert.Empty(unknown.Clutches);
        });
    }

    private static object Player(string id, string team) => Entity("player", id, new { teamId = team });

    private static object Roster() => new
    {
        games = new[] { new { id = "g", teams = new[]
        {
            new { id = "a", players = new[] { new { id = "a1", alive = true }, new { id = "a2", alive = true } } },
            new { id = "b", players = new[] { new { id = "b1", alive = true }, new { id = "b2", alive = true } } }
        } } }
    };
}
