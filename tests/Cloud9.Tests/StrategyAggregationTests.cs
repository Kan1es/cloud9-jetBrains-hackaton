using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Strategies.Features;
using Cloud9.Analytics.Strategies.Zones;
using Cloud9.Grid;
using Cloud9.Infrastructure.Evidence;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class StrategyAggregationTests
{
    [Fact]
    public async Task UsesUniqueScopedRoundsAndSeparateDenominators()
    {
        using var fixture = new GridFixture();
        var game = Entity("game", "g", new { map = new { name = "ascent" } });
        var player = Entity("player", "p", new { teamId = "a", game = new { position = new { x = 1, y = 1 } } });
        var packets = new List<object>();
        var sequence = 0;
        StartSession();
        AddRound("r1", "attacker", "a", plant: true);
        AddRound("r2", "attacker", null, plant: true);
        AddRound("r3", "attacker", "b", plant: false);
        AddRound("r4", "defender", "b", plant: false);
        CloseSession();
        StartSession();
        AddRound("r1", "attacker", "b", plant: true);
        CloseSession();
        fixture.Write("events_42_grid.jsonl.zst", packets);

        var replay = new GridReplayReader(fixture.Extractor, fixture.Options);
        var service = new StrategyAggregationService(replay, new(fixture.Extractor, fixture.Reconstructor),
            new PatternEvidenceService(replay, fixture.Reconstructor));
        var zones = new ZoneMappingService([new("ascent", "A", [new(0, 0), new(2, 0), new(2, 2), new(0, 2)])]);
        var analysis = await service.AnalyzeAsync("42", "a", zones, context =>
        {
            if (context.Features.FirstPlant is not { } plant || context.PlantZone is not { } zone)
            {
                return null;
            }
            return new($"plant-{zone}", context.Features.Round.RoundId == "r2" ? null : plant.RoundTimeMs,
                [plant.Source.Id, plant.Source.Id, "unresolved"]);
        });

        Assert.Collection(analysis, attacker =>
        {
            Assert.Equal(("ascent", "attacker", 4, 3), (attacker.Map, attacker.Side, attacker.EligibleRounds, attacker.ClassifiedRounds));
            var strategy = Assert.Single(attacker.Strategies);
            Assert.Equal("plant-A", strategy.StrategyId);
            Assert.Equal(0.75, strategy.Frequency);
            Assert.Equal(2, strategy.KnownOutcomes);
            Assert.Equal(1, strategy.Wins);
            Assert.Equal(0.5, strategy.WinRate);
            Assert.Equal(2, strategy.TimingSamples);
            Assert.Equal(1000, strategy.AverageTimingMs);
            Assert.Equal(new[] { (1, "r1"), (1, "r2"), (2, "r1") },
                strategy.Rounds.Select(round => (round.Session, round.RoundId)));
            Assert.Equal(new[] { "/api/replay/42/1/g/r1/events/plant-r1", "/api/replay/42/1/g/r2/events/plant-r2",
                "/api/replay/42/2/g/r1/events/plant-r1" }, strategy.Evidence.Select(item => item.ReplayUrl));
        }, defender =>
        {
            Assert.Equal(("defender", 1, 0), (defender.Side, defender.EligibleRounds, defender.ClassifiedRounds));
            Assert.Empty(defender.Strategies);
        });
        Assert.Empty(await service.AnalyzeAsync("42", "unknown", zones, _ => throw new InvalidOperationException()));
        Assert.Empty(await service.AnalyzeAsync("404", "a", zones, _ => throw new InvalidOperationException()));

        void StartSession()
        {
            sequence = 0;
            Add("grid-started-feed", "open");
            Add("tournament-started-series", "title", state: Title, full: true);
        }

        void CloseSession()
        {
            Add("tournament-ended-series", "final", state: Result("g", true), full: true);
            Add("grid-ended-feed", "close");
        }

        void AddRound(string id, string side, string? winner, bool plant)
        {
            var round = Entity("round", id);
            var state = new { games = new[] { new { id = "g", teams = new[]
            {
                new { id = "a", side, players = new[] { new { id = "p" } } },
                new { id = "b", side = side == "attacker" ? "defender" : "attacker", players = new[] { new { id = "q" } } }
            } } } };
            Add("game-started-round", $"start-{id}", game, round);
            Add("round-ended-freezetime", $"live-{id}", round, state: state);
            if (plant) Add("player-completed-plantBomb", $"plant-{id}", player);
            if (winner is not null) Add("team-won-round", $"win-{id}", Entity("team", winner), round);
            Add("game-ended-round", $"end-{id}", game, round);
        }

        void Add(string type, string id, object? actor = null, object? target = null, object? state = null, bool full = false)
        {
            packets.Add(Packet(++sequence, packets.Count + 1, type, id, actor, target, state, full));
        }
    }
}
