using System.Net;
using System.Net.Http.Json;
using Cloud9.Analytics.Strategies.Aggregation;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class TacticalStrategyApiTests
{
    [Fact]
    public async Task ClassifiesAllTacticalCategoriesAndPreservesUnknownRounds()
    {
        using var fixture = new GridFixture();
        var game = Entity("game", "g", new { map = new { name = "ascent" } });
        var roster = new { games = new[] { new { id = "g", teams = new[]
        {
            new { id = "a", side = "attacker", players = new[] { new { id = "p" }, new { id = "q" } } },
            new { id = "b", side = "defender", players = new[] { new { id = "z" } } }
        } } } };
        var events = new List<object>();
        Add(1, "tournament-started-series", "title", state: Title, full: true);
        AddRound(1, 10, 25, Player("p", 6153, -6626));
        AddRound(2, 60, 75, Player("q", -2344, -7548));
        AddRound(3, 110, 175, Entity("player", "p", new { teamId = "a" }));
        AddRound(4, 200, 220, Player("p", 6153, -6626), split: true);
        AddRound(5, 250, 265, Player("p", -9000, 9000));
        AddRound(6, 300, 320, Player("p", 6153, -6626), split: true, onePlayer: true);
        Add(350, "tournament-ended-series", "finish", state: Result("g", true), full: true);
        Add(351, "grid-ended-feed", "close");
        fixture.Write("events_42_grid.jsonl.zst", events);

        await using var app = await PlayerReportApiTests.StartAsync(fixture);
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };
        var result = await http.GetFromJsonAsync<StrategySample[]>("/api/strategies?seriesId=42&teamId=a&side=attacker");
        var group = Assert.Single(result!);
        Assert.Equal(6, group.EligibleRounds);
        Assert.Equal(5, group.ClassifiedRounds);
        Assert.Equal(1, group.UnknownRounds);
        Assert.Equal(new[] { "fast-a", "fast-b", "late-execute", "split" }, group.Strategies.Select(item => item.StrategyId));
        Assert.Equal(2, group.Strategies[0].ObservedRounds);
        var split = group.Strategies.Single(item => item.StrategyId == "split");
        Assert.Equal(new[] { "plant-4", "main-4", "alternate-4" }, split.Evidence.Select(item => item.Id.EventId));
        foreach (var evidence in split.Evidence)
        {
            using var response = await http.GetAsync(evidence.ReplayUrl);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        void AddRound(int id, int start, int plantAt, object planter, bool split = false, bool onePlayer = false)
        {
            var round = Entity("round", $"r{id}");
            Add(start, "game-started-round", $"start-{id}", game, round);
            Add(start + 2, "round-ended-freezetime", $"live-{id}", round, state: roster);
            if (split)
            {
                Add(plantAt - 5, "player-moved-player", $"main-{id}", Player("p", 5321, -4710));
                Add(plantAt - 3, "player-moved-player", $"alternate-{id}", Player(onePlayer ? "p" : "q", 2315, -4127));
            }
            Add(plantAt, "player-completed-plantBomb", $"plant-{id}", planter);
            Add(plantAt + 5, "game-ended-round", $"end-{id}", game, round);
        }

        void Add(int time, string type, string id, object? actor = null, object? target = null, object? state = null, bool full = false) =>
            events.Add(Packet(events.Count + 1, time, type, id, actor, target, state, full));

        static object Player(string id, int x, int y) => Entity("player", id,
            new { teamId = "a", game = new { alive = true, position = new { x, y } } });
    }
}
