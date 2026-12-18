using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cloud9.Analytics.Players.Advanced;
using Cloud9.Analytics.Players.Performance;
using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Reports;
using Cloud9.Api;
using Cloud9.Contracts.Replay;
using Cloud9.Grid;
using Cloud9.Web.Services.ApiClients;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class PlayerReportApiTests
{
    [Fact]
    public async Task ServesStrategyGroupsAndReplayByFullRoundKey()
    {
        using var fixture = new GridFixture();
        WriteSeries(fixture);
        await using var app = await StartAsync(fixture);
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        var strategies = await http.GetFromJsonAsync<StrategySample[]>(
            "/api/strategies?seriesId=42&teamId=b&map=ASCENT&side=DEFENDER&kind=observed");
        var group = Assert.Single(strategies!);
        Assert.Equal(3, group.EligibleRounds);
        var opening = Assert.Single(group.Strategies);
        Assert.Equal("opening-kill", opening.StrategyId);
        Assert.Equal("/api/replay/42/1/g/r1/events/death", Assert.Single(opening.Evidence).ReplayUrl);

        using var transport = new Cloud9ApiTransport(new ReplayHttpFactory(), new ReplayNavigation(Assert.Single(app.Urls)));
        var client = new ReplayApiClient(transport);
        var rounds = await client.GetRoundsAsync("42", "g", session: 1);
        Assert.Equal(3, rounds.Count);
        var key = rounds[0].Key;
        Assert.Equal(new ReplayRoundKey("42", 1, "g", "r1"), key);

        var timeline = await client.GetTimelineAsync(key);
        var frames = await client.GetKeyframesAsync(key);
        Assert.Equal(key, timeline.Key);
        Assert.Equal(key, frames.Key);
        Assert.Contains(timeline.Items, item => item.Source.Id == "cast-1");
        Assert.Equal(0, frames.Items[0].TimeMs);
        var liveEvent = Assert.Single(timeline.Items, item => item.Type == "round-ended-freezetime");
        var liveFrame = Assert.Single(frames.Items, item => item.Source == liveEvent.Source);
        Assert.Equal(ReplayPhase.Live, liveFrame.Phase);
        Assert.Equal(liveEvent.TimeMs, frames.LiveStartsAtMs);

        using var missing = await http.GetAsync("/api/replay/42/2/g/r1/timeline");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var invalid = await http.GetAsync("/api/replay/42/0/g/r1/keyframes");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task ReadsDocumentedFixturesUsingTheSharedReplayContracts()
    {
        await using var frameFile = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "fixtures", "replay-keyframes.v1.json"));
        await using var timelineFile = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "fixtures", "replay-timeline.v1.json"));
        var frames = await JsonSerializer.DeserializeAsync<ReplayRoundResponse<ReplayKeyframe>>(frameFile, JsonSerializerOptions.Web);
        var timeline = await JsonSerializer.DeserializeAsync<ReplayRoundResponse<ReplayTimelineEvent>>(timelineFile, JsonSerializerOptions.Web);
        Assert.NotNull(frames);
        Assert.NotNull(timeline);
        Assert.Equal(new ReplayRoundKey("42", 1, "g1", "r1"), frames.Key);
        Assert.Equal(frames.Key, timeline.Key);
        var frame = Assert.Single(frames.Items);
        var entry = Assert.Single(timeline.Items);
        Assert.Equal(entry.Source, frame.Source);
        Assert.Equal(entry.TimeMs, frames.LiveStartsAtMs);
        Assert.Equal(ReplayPhase.Live, frame.Phase);
        Assert.Equal(ReplaySpike.NotPlanted, frame.Spike);
        Assert.Equal(new ReplayPosition(120, -400, frame.Source.Cursor), Assert.Single(frame.Players).Position);
    }

    private sealed class ReplayHttpFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class ReplayNavigation : NavigationManager
    {
        public ReplayNavigation(string baseUrl)
        {
            var url = baseUrl.TrimEnd('/') + "/";
            Initialize(url, url);
        }
    }

    [Fact]
    public async Task FiltersPlayerTotalsAndTradeEvents()
    {
        using var fixture = new GridFixture();
        WriteSeries(fixture);
        await using var app = await StartAsync(fixture);
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        var players = await http.GetFromJsonAsync<PlayerPerformance[]>(
            "/api/players?seriesId=42&map=ASCENT&side=ATTACKER&agent=Sova&playerId=p");
        var player = Assert.Single(players!);
        Assert.Equal("p", player.PlayerId);
        Assert.Equal(3, player.Total.ObservedRounds);
        Assert.Equal(1, player.Total.Kills);
        Assert.Null(player.Total.KillDeathRatio);
        Assert.Equal("attacker", Assert.Single(player.Splits).Side);

        var rounds = await http.GetFromJsonAsync<RoundTradeClutchMetrics[]>(
            "/api/players/trade-clutch?seriesId=42&map=ascent&playerId=p&tradeWindowMs=1000");
        var trade = Assert.Single(rounds!.SelectMany(round => round.Trades));
        Assert.Equal(("p", "q", 1000), (trade.TraderId, trade.OpponentId, trade.LatencyMs));
        var noTrades = await http.GetFromJsonAsync<RoundTradeClutchMetrics[]>(
            "/api/players/trade-clutch?seriesId=42&playerId=p&tradeWindowMs=999");
        Assert.Empty(noTrades!.SelectMany(round => round.Trades));
    }

    [Fact]
    public async Task ServesScoutingAndRecommendationsWithResolvableEvidence()
    {
        using var fixture = new GridFixture();
        WriteSeries(fixture);
        await using var app = await StartAsync(fixture);
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        const string query = "?seriesId=42&teamId=a&map=ASCENT";
        var report = await http.GetFromJsonAsync<AntiStratReport>("/api/reports/scouting" + query);
        var cast = Assert.Single(report!.Insights, item => item.Section == ReportSection.Utility);
        Assert.Equal(2, cast.ObservedRounds);
        Assert.Equal(3, cast.EligibleRounds);
        var recommendation = Assert.Single(report.Recommendations);
        Assert.Equal(new[] { "cast-1", "cast-2" }, recommendation.Evidence.Select(id => id.EventId));

        var payload = await http.GetFromJsonAsync<JsonElement>("/api/reports/recommendations" + query);
        var listed = Assert.Single(payload.EnumerateArray());
        var evidence = listed.GetProperty("evidence").EnumerateArray().ToArray();
        Assert.Equal(2, evidence.Length);
        foreach (var item in evidence)
        {
            var url = item.GetProperty("replayUrl").GetString();
            var source = await http.GetFromJsonAsync<JsonElement>(url);
            Assert.Equal(item.GetProperty("id").GetProperty("eventId").GetString(),
                source.GetProperty("id").GetProperty("eventId").GetString());
        }
    }

    [Fact]
    public async Task DistinguishesInvalidRequestsMissingDataAndEmptyFilters()
    {
        using var fixture = new GridFixture();
        WriteSeries(fixture);
        File.Copy(Path.Combine(fixture.Options.Value.DataPath, "events_42_grid.jsonl.zst"),
            Path.Combine(fixture.Options.Value.DataPath, "events_43_grid.jsonl.zst"));
        await using var app = await StartAsync(fixture);
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        foreach (var url in new[]
        {
            "/api/players?seriesId=abc",
            "/api/players?seriesId=42&side=observer",
            "/api/players/trade-clutch?seriesId=42&tradeWindowMs=0",
            "/api/reports/recommendations?seriesId=42"
        })
        {
            using var invalid = await http.GetAsync(url);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        foreach (var url in new[] { "/api/players?seriesId=999", "/api/reports/scouting?seriesId=999&teamId=a" })
        {
            using var missing = await http.GetAsync(url);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }
        foreach (var url in new[] { "/api/players?seriesId=43", "/api/players/trade-clutch?seriesId=43",
            "/api/reports/scouting?seriesId=43&teamId=a" })
        {
            using var invalidData = await http.GetAsync(url);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, invalidData.StatusCode);
        }

        Assert.Empty((await http.GetFromJsonAsync<PlayerPerformance[]>("/api/players?seriesId=42&map=bind"))!);
        Assert.Empty((await http.GetFromJsonAsync<RoundTradeClutchMetrics[]>(
            "/api/players/trade-clutch?seriesId=42&playerId=unknown"))!);
        var empty = await http.GetFromJsonAsync<AntiStratReport>("/api/reports/scouting?seriesId=42&teamId=unknown");
        Assert.Empty(empty!.Insights);
        Assert.All(empty.Coverage, item => Assert.Equal(0, item.EligibleRounds));
        var recommendations = await http.GetFromJsonAsync<JsonElement>("/api/reports/recommendations?seriesId=42&teamId=a&map=bind");
        Assert.Equal(0, recommendations.GetArrayLength());
    }

    internal static async Task<WebApplication> StartAsync(GridFixture fixture)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(fixture.Options);
        builder.Services.AddSingleton(fixture.Reader);
        builder.Services.AddSingleton(fixture.Reconstructor);
        builder.Services.AddSingleton(fixture.Extractor);
        builder.Services.AddSingleton<GridReplayReader>();
        builder.Services.AddPlayerReportAnalytics();
        var app = builder.Build();
        app.MapPlayerReportAnalytics();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        return app;
    }

    internal static void WriteSeries(GridFixture fixture, bool includeInvalidSession = false, string openingEventId = "death")
    {
        var game = Entity("game", "g", new { map = new { name = "ascent" } });
        var player = Entity("player", "p", new { teamId = "a" });
        var teammate = Entity("player", "r", new { teamId = "a" });
        var enemy = Entity("player", "q", new { teamId = "b" });
        var flash = Entity("ability", "flash");
        var roster = new { games = new[] { new { id = "g", teams = new[]
        {
            new { id = "a", side = "attacker", players = new[] { Player("p", "sova"), Player("r", "jett") } },
            new { id = "b", side = "defender", players = new[] { Player("q", "omen"), Player("s", "viper") } }
        } } } };
        var packets = new List<object>();
        Add("tournament-started-series", "title", state: Title, full: true);
        for (var index = 1; index <= 3; index++)
        {
            var round = Entity("round", $"r{index}");
            Add("game-started-round", $"start-{index}", game, round);
            Add("round-ended-freezetime", $"live-{index}", round, state: roster);
            if (index <= 2)
            {
                Add("player-used-ability", $"cast-{index}", player, flash);
            }
            if (index == 1)
            {
                Add("player-killed-player", openingEventId, enemy, teammate);
                Add("player-killed-player", "retaliation", player, enemy);
                Add("team-won-round", "winner", Entity("team", "a"), round);
            }
            Add("game-ended-round", $"end-{index}", game, round);
        }
        Add("tournament-ended-series", "final", state: Result("g", true), full: true);
        Add("grid-ended-feed", "close");
        if (includeInvalidSession)
        {
            packets.Add(Packet(1, 50, "grid-started-feed", "open-invalid"));
            packets.Add(Packet(2, 51, "tournament-ended-series", "invalid", state: Result("g", false), full: true));
            packets.Add(Packet(3, 52, "grid-ended-feed", "close-invalid"));
        }
        fixture.Write("events_42_grid.jsonl.zst", packets);

        void Add(string type, string id, object? actor = null, object? target = null, object? state = null, bool full = false)
        {
            var sequence = packets.Count + 1;
            packets.Add(Packet(sequence, sequence, type, id, actor, target, state, full));
        }
    }

    private static object Player(string id, string agent) => new { id, alive = true, character = new { name = agent } };
}
