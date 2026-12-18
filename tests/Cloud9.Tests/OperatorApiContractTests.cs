using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cloud9.Api.Endpoints.Operator;
using Cloud9.Grid;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class OperatorApiContractTests
{
    [Fact]
    public async Task ExposesFilteredProfilesPositionsTimingsStatisticsAndComparison()
    {
        using var fixture = new GridFixture();
        var game = Entity("game", "g", new { map = new { name = "ascent" } });
        var round = Entity("round", "r");
        var player = Entity("player", "a", new { game = new { position = new { x = 25, y = 50 } } });
        fixture.Write("events_42_grid.jsonl.zst",
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "start", game, round),
            Packet(3, 3, "round-ended-freezetime", "live", round),
            Packet(4, 4, "player-pickedUp-item", "pickup", player, Entity("item", "operator")),
            Packet(5, 5, "game-ended-round", "end", game, round),
            Packet(6, 6, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(7, 7, "grid-ended-feed", "close")
        ]);
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(fixture.Reader).AddSingleton(fixture.Reconstructor).AddSingleton(fixture.Extractor)
            .AddSingleton(new GridReplayReader(fixture.Extractor, fixture.Options)).AddOperatorAnalytics();
        await using var app = builder.Build();
        app.MapOperatorEndpoints();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        Task<JsonElement> Read(string path) => http.GetFromJsonAsync<JsonElement>("/api/operator/42/" + path);
        var profile = await Read("profile?playerId=a&map=ASCENT");
        Assert.Equal(1, profile.GetProperty("profile").GetProperty("roundsWithPossession").GetInt32());
        var positions = await Read("positions?playerId=a&gameId=g");
        var interval = Assert.Single(positions.GetProperty("intervals").EnumerateArray());
        Assert.Equal(25, Assert.Single(interval.GetProperty("samples").EnumerateArray()).GetProperty("x").GetDouble());
        var timings = await Read("timings?playerId=a&bucketMs=1000");
        Assert.Equal(1000, Assert.Single(timings.GetProperty("items").EnumerateArray()).GetProperty("startMs").GetInt32());
        Assert.Equal(1, (await Read("statistics?session=1")).GetArrayLength());
        Assert.Equal(0, (await Read("statistics?map=haven")).GetArrayLength());
        Assert.Equal(0, (await Read("positions?playerId=missing")).GetProperty("intervals").GetArrayLength());
        var compare = await Read("compare?leftPlayerId=a&rightPlayerId=missing");
        Assert.Equal(JsonValueKind.Object, compare.GetProperty("left").GetProperty("profile").ValueKind);
        Assert.Equal(JsonValueKind.Null, compare.GetProperty("right").GetProperty("profile").ValueKind);

        foreach (var path in new[] { "timings?bucketMs=1", "positions?cellSize=0", "statistics?session=0", "compare?leftPlayerId=a&rightPlayerId=a" })
        {
            using var invalid = await http.GetAsync("/api/operator/42/" + path);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        using var missing = await http.GetAsync("/api/operator/404/statistics");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
