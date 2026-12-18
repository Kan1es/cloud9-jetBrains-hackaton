using Cloud9.Analytics.Replay.Frames;
using Cloud9.Grid;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class ReplayFrameGeneratorTests
{
    [Fact]
    public async Task ReplaysOnlyTheRetainedRoundAndInterpolatesBetweenCloseLivingSamples()
    {
        using var fixture = new GridFixture();
        var game = Entity("game", "g");
        var round = Entity("round", "r");
        var enemy = Entity("player", "q", new { teamId = "b" });
        var flash = Entity("ability", "flash");
        fixture.Write("events_42_grid.jsonl.zst",
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "abandoned", game, round),
            Packet(3, 3, "player-used-ability", "old-cast", Player(80), flash),
            Packet(4, 4, "game-!started-round", "restart", game, round),
            Packet(5, 5, "game-started-round", "retained", game, round),
            Packet(6, 6, "round-ended-freezetime", "live", round),
            Packet(7, 7, "player-moved-player", "move-1", Player(1)),
            Packet(8, 8, "player-moved-player", "move-2", Player(3)),
            Packet(9, 10, "player-moved-player", "move-3", Player(9)),
            Packet(10, 11, "player-killed-player", "death", enemy, Player(10)),
            Packet(11, 12, "player-moved-player", "next-life", Player(12)),
            Packet(12, 13, "player-used-ability", "cast", Player(13), flash),
            Packet(13, 14, "game-ended-round", "finish", game, round),
            Packet(14, 15, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(15, 16, "grid-ended-feed", "close")
        ]);
        var service = new ReplayFrameGenerator(new(fixture.Extractor, fixture.Options), fixture.Reconstructor);

        var replay = await service.ReadAsync(new("42", 1, "g", "r"));
        Assert.NotNull(replay);
        Assert.Equal(1000, replay.LiveStartsAtMs);
        Assert.Equal(new[] { "retained", "live", "death", "cast", "finish" },
            replay.Timeline.Select(item => item.Source.Id));
        Assert.Equal(new GridEventPosition(2, 0), ReplayFrameGenerator.PositionAt(replay, "p", 2500));
        Assert.Null(ReplayFrameGenerator.PositionAt(replay, "p", 4000));
        Assert.Null(ReplayFrameGenerator.PositionAt(replay, "p", 5500));
        Assert.Null(ReplayFrameGenerator.PositionAt(replay, "p", 6500));
        Assert.Null(ReplayFrameGenerator.PositionAt(replay, "p", -500));
        var dead = Assert.Single(replay.Keyframes.Single(frame => frame.Source.Id == "death").Players, player => player.Id == "p");
        Assert.False(dead.Alive);
        Assert.Null(dead.Position);
        Assert.Null(await service.ReadAsync(new("42", 2, "g", "r")));
    }

    private static object Player(int x) => Entity("player", "p",
        new { teamId = "a", game = new { alive = true, position = new { x, y = 0 } } });
}
