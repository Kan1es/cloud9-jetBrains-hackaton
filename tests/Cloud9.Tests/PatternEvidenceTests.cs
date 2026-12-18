using System.Net;
using System.Net.Http.Json;
using Cloud9.Api.Endpoints.Replay;
using Cloud9.Grid;
using Cloud9.Infrastructure.Evidence;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class PatternEvidenceTests
{
    [Fact]
    public async Task CountsUniqueRoundsAndResolvesReplayLinksToExactSourceEvents()
    {
        using var fixture = new GridFixture();
        var game = Entity("game", "g");
        var round = Entity("round", "r");
        fixture.Write("events_42_grid.jsonl.zst",
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "start", game, round),
            Packet(3, 3, "player-used-ability", "cast"),
            Packet(4, 4, "player-used-ability", "undone", correlation: "undo"),
            Packet(5, 5, "player-!used-ability", "reverse", correlation: "undo"),
            Packet(6, 6, "game-ended-round", "end", game, round),
            Packet(7, 7, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(8, 8, "grid-ended-feed", "close")
        ]);
        var replay = new GridReplayReader(fixture.Extractor, fixture.Options);
        var service = new PatternEvidenceService(replay, fixture.Reconstructor);
        var eligible = new EvidenceRound("42", 1, "g", "r");
        var other = eligible with { RoundId = "r2" };
        var cast = new EvidenceEventId(eligible, "cast");
        var undone = new EvidenceEventId(eligible, "undone");
        var misattributed = new EvidenceEventId(other, "cast");
        var evidence = await service.BuildAsync([eligible, eligible, other],
            [cast, cast, new(eligible, "start"), undone, misattributed]);
        Assert.Equal(2, evidence.Events.Count);
        Assert.Equal(1, evidence.MatchedRounds);
        Assert.Equal(2, evidence.EligibleRounds);
        Assert.Equal(0.5, evidence.Frequency);
        Assert.Equal(new[] { undone, misattributed }, evidence.Unresolved);

        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(service);
        await using var app = builder.Build();
        app.MapPatternEvidenceEndpoints();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };
        foreach (var item in evidence.Events)
        {
            Assert.Equal(item, await http.GetFromJsonAsync<PatternEvidenceEvent>(item.ReplayUrl));
        }
        using var notFound = await http.GetAsync("/api/replay/42/1/g/r/events/undone");
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
    }
}
