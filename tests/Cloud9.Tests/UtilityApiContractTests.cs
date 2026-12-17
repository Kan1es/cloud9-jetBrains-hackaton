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
    public async Task UtilityRoutesExposeCastHistoryFilterValidationAndClusterProvider(bool useTestProvider)
    {
        using var fixture = new GridFixture();
        var storage = new UtilityStorage(fixture.Options);
        storage.ReplaceSeries(UtilityFixtures.Series(), default);
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(storage);
        builder.Services.AddSingleton<UtilityQueryService>();
        if (useTestProvider)
        {
            builder.Services.AddSingleton<IUtilityClusterProvider, TestClusterProvider>();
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
        using var clusters = await http.GetAsync("/api/utility/clusters");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(useTestProvider ? HttpStatusCode.OK : HttpStatusCode.NotImplemented, clusters.StatusCode);
        if (useTestProvider)
        {
            var page = await clusters.Content.ReadFromJsonAsync<UtilityPage<UtilityCluster>>();
            Assert.Equal("example", Assert.Single(page!.Items).Id);
            var examples = await http.GetFromJsonAsync<UtilityPage<UtilityHistoryExample>>("/api/utility/history?clusterId=example");
            Assert.Equal("cast-1", Assert.Single(examples!.Items).Cast.Id);
            using var unknown = await http.GetAsync("/api/utility/history?clusterId=unknown");
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }
    }

    private sealed class TestClusterProvider : IUtilityClusterProvider
    {
        public Task<UtilityPage<UtilityCluster>> ListAsync(UtilityFilter filter, int limit, int offset, CancellationToken token) =>
            Task.FromResult(new UtilityPage<UtilityCluster>(
                [new("example", "ascent", "sova", "shock-bolt", new(1, 2, 3), null, 2, 1)], limit, offset, false));

        public Task<UtilityPage<UtilityCast>?> ListExamplesAsync(string clusterId, UtilityFilter filter, int limit, int offset,
            CancellationToken token) =>
            Task.FromResult<UtilityPage<UtilityCast>?>(clusterId == "example"
                ? new([UtilityFixtures.Series().Casts[0]], limit, offset, false)
                : null);
    }
}
