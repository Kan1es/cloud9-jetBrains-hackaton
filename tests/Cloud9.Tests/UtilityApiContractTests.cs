using System.Net;
using System.Net.Http.Json;
using Cloud9.Analytics.Utility.Queries;
using Cloud9.Api.Endpoints.Utility;
using Cloud9.Infrastructure.DuckDB;
using Cloud9.Ingestion.Abilities;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Cloud9.Tests;

public sealed class UtilityApiContractTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UtilityRoutesExposeCastHistoryFilterValidationAndClusters(bool useClusterProvider)
    {
        using var fixture = new GridFixture();
        var storage = new UtilityStorage(fixture.Options);
        var series = UtilityFixtures.Series();
        var sample = series.Casts[0] with { GridEventId = null, OccurredAt = series.Casts[0].OccurredAt.AddSeconds(-1) };
        storage.ReplaceSeries(series with
        {
            Casts =
            [
                ..series.Casts,
                sample with { Id = "round-two", RoundId = "r2", RoundNumber = 2 },
                sample with { Id = "no-round", RoundId = null, RoundNumber = null },
                sample with { Id = "opposite", View = new(-1, 0, 0) },
                sample with { Id = "distant-a", Position = new(500, 500, null) },
                sample with { Id = "distant-b", Position = new(500, 510, null) },
                sample with { Id = "distant-c", Position = new(510, 500, null) }
            ]
        }, default);
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(storage);
        builder.Services.AddSingleton<UtilityQueryService>();
        if (useClusterProvider)
        {
            builder.Services.AddSingleton<IUtilityClusterProvider, SpatialUtilityClusterProvider>();
        }
        await using var app = builder.Build();
        app.MapUtilityEndpoints();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        var casts = await http.GetFromJsonAsync<UtilityPage<UtilityCast>>("/api/utility/casts?map=ascent&limit=1");
        Assert.True(casts!.HasMore);
        Assert.Equal("cast-2", Assert.Single(casts.Items).GridEventId);
        var history = await http.GetFromJsonAsync<UtilityPage<UtilityHistoryExample>>("/api/utility/history?limit=1");
        Assert.Equal("/api/matches/42/games/g/rounds/r1", Assert.Single(history!.Items).SourceRoundUrl);
        var abilities = await http.GetFromJsonAsync<UtilityPage<UtilityAbility>>("/api/utility/abilities");
        Assert.Equal("shock-bolt", Assert.Single(abilities!.Items).AbilityId);
        using var invalid = await http.GetAsync("/api/utility/casts?fromMs=5&toMs=0");
        using var clusters = await http.GetAsync("/api/utility/clusters?map=Ascent&limit=1");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(useClusterProvider ? HttpStatusCode.OK : HttpStatusCode.NotImplemented, clusters.StatusCode);
        if (useClusterProvider)
        {
            var page = await clusters.Content.ReadFromJsonAsync<UtilityPage<UtilityCluster>>();
            Assert.True(page!.HasMore);
            var cluster = Assert.Single(page.Items);
            Assert.Equal(4, cluster.CastCount);
            Assert.Equal(2, cluster.RoundCount);
            Assert.Equal(new CastPosition(1, 2, 3), cluster.Centroid);
            var secondPage = await http.GetFromJsonAsync<UtilityPage<UtilityCluster>>("/api/utility/clusters?limit=1&offset=1");
            Assert.False(secondPage!.HasMore);
            Assert.Null(Assert.Single(secondPage.Items).Centroid.Z);
            var examples = await http.GetFromJsonAsync<UtilityPage<UtilityHistoryExample>>(
                $"/api/utility/history?map=ascent&clusterId={cluster.Id}&limit=2");
            Assert.True(examples!.HasMore);
            Assert.Equal(new[] { "cast-2", "cast-1" }, examples.Items.Select(example => example.Cast.Id));
            var lastPage = await http.GetFromJsonAsync<UtilityPage<UtilityHistoryExample>>(
                $"/api/utility/history?map=ascent&clusterId={cluster.Id}&limit=2&offset=2");
            Assert.False(lastPage!.HasMore);
            Assert.Equal("/api/matches/42/games/g/rounds/r2", Assert.Single(lastPage.Items).SourceRoundUrl);
            var empty = await http.GetFromJsonAsync<UtilityPage<UtilityCluster>>("/api/utility/clusters?map=bind");
            Assert.Empty(empty!.Items);
            using var unknown = await http.GetAsync("/api/utility/history?clusterId=unknown");
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }
    }
}
