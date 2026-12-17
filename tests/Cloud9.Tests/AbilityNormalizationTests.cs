using Cloud9.Grid;
using Cloud9.Ingestion.Abilities;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class AbilityNormalizationTests
{
    [Fact]
    public async Task JoinsByEventIdAndPreservesSupplementOnlyAndMissingPositionCasts()
    {
        using var fixture = new GridFixture();
        var game = Entity("game", "g", new { map = new { name = "ascent" } });
        var round = Entity("round", "r");
        var player = Entity("player", "p", new { name = "Player", teamId = "a", side = "attacker", game = new
            { character = new { name = "sova" } } });
        var ability = Entity("ability", "shock-bolt");
        fixture.Write("feed.jsonl.zst",
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "series-started-game", "game", target: game),
            Packet(3, 3, "game-started-round", "round", game, round),
            Packet(4, 5, "player-used-ability", "joined", player, ability),
            Packet(5, 6, "round-ended-freezetime", "live", round),
            Packet(6, 8, "player-used-ability", "grid-only", player, ability),
            Packet(7, 9, "game-ended-round", "end", game, round),
            Packet(8, 10, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(9, 11, "grid-ended-feed", "close")
        ]);
        fixture.Write("supplement.jsonl.zst", [Supplement("joined", 5), Supplement(null, 7), Supplement(null, 7)]);
        await new GridAbilitySupplementImporter(fixture.Reader, fixture.Options).ImportAsync("supplement.jsonl.zst");
        var service = new GridAbilityNormalizer(fixture.Extractor, new GridMatchQueries(fixture.Options));
        var series = await service.NormalizeAsync("42", "feed.jsonl.zst", default);
        Assert.Equal(4, series.Casts.Select(cast => cast.Id).Distinct().Count());
        var joined = Assert.Single(series.Casts, cast => cast.GridEventId == "joined");
        Assert.Equal(-1000, joined.RoundTimeMs);
        Assert.True(joined.BuyPhase);
        Assert.Equal("frame", joined.PositionSource);
        Assert.Equal(new CastPosition(1, 2, 3), joined.Position);
        Assert.Equal(new CastDirection(1, 0, 0), joined.View);
        var gridOnly = Assert.Single(series.Casts, cast => cast.GridEventId == "grid-only");
        Assert.False(gridOnly.BuyPhase);
        Assert.Equal("missing", gridOnly.PositionSource);
        Assert.Null(gridOnly.Position);
        Assert.Equal(2, series.Casts.Count(cast => cast.GridEventId is null && cast.RoundId == "r"));
    }

    private static object Supplement(string? eventId, int time) => new
    {
        series_id = "42", game_id = "g", grid_event_id = eventId, in_grid = eventId is not null,
        occurred_at = At(time), player_id = "p", ability = "shock-bolt", slot = "ABILITY_1", charges_consumed = 1,
        quality = "gap_exceeded",
        frame_before = new { offset_ms = -100, position = new { x = 1, y = 2, z = 3 }, view = new { x = 2, y = 0, z = 0 } },
        frame_after = new { offset_ms = 900, position = new { x = 8, y = 9, z = 10 } }
    };
}
