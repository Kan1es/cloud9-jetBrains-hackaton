using System.Text.Json;
using Cloud9.Analytics.Strategies.Features;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class RoundFeatureExtractorTests
{
    [Fact]
    public async Task ExtractsRepeatableFeaturesAndKeepsMissingTimesAndPositions()
    {
        using var fixture = new GridFixture();
        const string file = "features.jsonl.zst";
        var game = Entity("game", "g", new { map = new { name = "ascent" } });
        var round = Entity("round", "r1");
        var next = Entity("round", "r2");
        var player = Entity("player", "p", new { teamId = "a", game = new { position = new { x = 25, y = 50 } } });
        var enemy = Entity("player", "q");
        var ability = Entity("ability", "flash");
        var spike = Entity("bomb", "spike");
        fixture.Write(file,
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "start", game, round),
            Packet(3, 3, "player-used-ability", "buy-cast", player, ability),
            Packet(4, 4, "round-ended-freezetime", "live", round),
            Packet(5, 6, "player-killed-player", "opening", player, enemy),
            Packet(6, 8, "player-completed-plantBomb", "undone", player, spike, correlation: "undo"),
            Packet(7, 9, "player-!completed-plantBomb", "reverse", player, spike, correlation: "undo"),
            Packet(8, 10, "team-completed-plantBomb", "plant", Entity("team", "a"), spike),
            Packet(9, 15, "game-ended-round", "end", game, round),
            Packet(10, 16, "game-started-round", "start-next", game, next),
            Packet(11, 17, "player-used-ability", "cast-no-clock", enemy, ability),
            Packet(12, 18, "game-ended-round", "end-next", game, next),
            Packet(13, 19, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(14, 20, "grid-ended-feed", "close")
        ]);
        var extractor = new RoundFeatureExtractor(fixture.Extractor, fixture.Reconstructor);
        async Task<RoundFeatures[]> Read() => await extractor.ReadAsync(file).ToArrayAsync();
        var results = await Read();
        Assert.Equal(JsonSerializer.Serialize(results), JsonSerializer.Serialize(await Read()));
        Assert.Collection(results, first =>
        {
            Assert.Equal(11000, first.LiveDurationMs);
            Assert.Equal(2000, first.FirstEnemyKill?.RoundTimeMs);
            Assert.Equal(25, first.FirstEnemyKill?.Event.Killer?.Position?.X);
            Assert.Null(first.FirstEnemyKill?.Event.Victim?.Position);
            Assert.Equal(-1000, Assert.Single(first.Casts).RoundTimeMs);
            Assert.Equal("plant", first.FirstPlant?.Source.Id);
            Assert.Equal(6000, first.FirstPlant!.RoundTimeMs);
            Assert.Null(first.FirstPlant.Position);
            Assert.Equal("live", first.AtLiveStart?.Source.Id);
            Assert.Equal("end", first.AtEnd?.Source.Id);
        }, second =>
        {
            Assert.Null(second.AtLiveStart);
            Assert.Null(second.LiveDurationMs);
            Assert.Null(second.FirstPlant);
            Assert.Null(Assert.Single(second.Casts).RoundTimeMs);
        });
    }
}
