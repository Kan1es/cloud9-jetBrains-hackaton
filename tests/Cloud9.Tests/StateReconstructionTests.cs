using Cloud9.Grid;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class StateReconstructionTests
{
    [Fact]
    public async Task PartialUpdatesMergePlayerPositionAndIdentityById()
    {
        using var fixture = new GridFixture();
        fixture.Write("partial.jsonl.zst",
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "series-started-game", "game", target: Entity("game", "g", new { map = new { name = "ascent" } })),
            Packet(3, 3, "game-started-round", "round", Entity("game", "g"), Entity("round", "r")),
            Packet(4, 4, "player-moved-player", "a", Entity("player", "p", new
                { teamId = "a", name = "Player", game = new { position = new { x = 10, y = 20 } } })),
            Packet(5, 5, "player-moved-player", "b", Entity("player", "p", new { game = new { position = new { x = 15 } } }))
        ]);
        var states = new List<GridMatchState>();
        await foreach (var state in fixture.Reconstructor.ReadAsync("partial.jsonl.zst"))
        {
            states.Add(state);
        }
        var player = states[^1].Game!.Players["p"];
        Assert.Equal("Player", player.Name);
        Assert.Equal("a", player.TeamId);
        Assert.Equal(15, player.LastKnownPosition!.X);
        Assert.Equal(20, player.LastKnownPosition.Y);
        Assert.Equal(5, player.LastKnownPosition.LastChangedAt.SequenceNumber);
    }

    [Fact]
    public async Task RestartsRollbacksAndInvalidSessionsKeepIndependentRoundHistory()
    {
        using var fixture = new GridFixture();
        var old = Entity("game", "old");
        var game = Entity("game", "g");
        var round = Entity("round", "r");
        var player = Entity("player", "p");
        var ability = Entity("ability", "flash");
        fixture.Write("sessions.jsonl.zst",
        [
            Packet(1, 1, "grid-started-feed", "open"),
            Packet(2, 2, "tournament-started-series", "title", state: Title, full: true),
            Packet(3, 3, "series-started-game", "old-game", target: old),
            Packet(4, 4, "game-started-round", "old-round", old, round),
            Packet(5, 5, "player-used-ability", "abandoned", player, ability),
            Packet(6, 6, "series-!started-game", "restart", target: old),
            Packet(7, 7, "series-started-game", "game", target: game),
            Packet(8, 8, "game-started-round", "round", game, round),
            Packet(9, 9, "player-used-ability", "reversed", player, ability, correlation: "undo-me"),
            Packet(10, 10, "player-used-ability", "keep", player, ability),
            Packet(11, 11, "player-!used-ability", "undo", player, ability, correlation: "undo-me"),
            Packet(12, 12, "game-ended-round", "ended", game, round),
            Packet(13, 13, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(14, 14, "grid-ended-feed", "close"),
            Packet(1, 21, "grid-started-feed", "open-2"),
            Packet(2, 22, "tournament-started-series", "title-2", state: Title, full: true),
            Packet(3, 23, "series-started-game", "game-2", target: game),
            Packet(4, 24, "game-started-round", "round-2", game, round),
            Packet(5, 25, "game-ended-round", "ended-2", game, round),
            Packet(6, 26, "tournament-ended-series", "final-2", state: Result("g", false, seriesScore: 2), full: true),
            Packet(7, 27, "grid-ended-feed", "close-2")
        ]);

        var rounds = new List<GridExtractedRound>();
        await foreach (var item in fixture.Extractor.ReadAsync("sessions.jsonl.zst"))
        {
            rounds.Add(item);
        }
        Assert.Collection(rounds,
            first => { Assert.True(first.SessionValid); Assert.Equal("g", first.GameId); Assert.Equal("keep", Assert.Single(first.Casts).Source.Id); },
            second => { Assert.False(second.SessionValid); Assert.Equal(2, second.Session); Assert.Empty(second.Casts); });

        var results = new List<GridSessionResult>();
        await foreach (var state in fixture.Reconstructor.ReadAsync("sessions.jsonl.zst"))
        {
            if (state.SessionResult is { } result) results.Add(result);
        }
        Assert.Empty(results[0].Warnings);
        Assert.Contains(results[1].Warnings, warning => warning.Contains("series score", StringComparison.Ordinal));
    }
}
