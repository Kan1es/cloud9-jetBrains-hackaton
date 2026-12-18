using System.Net.Http.Json;
using Cloud9.Analytics.Reports;
using Cloud9.Analytics.DataQuality;
using Cloud9.Analytics.Utility.Queries;
using Cloud9.Api;
using Cloud9.Api.Endpoints.Utility;
using Cloud9.Grid;
using Cloud9.Infrastructure.DuckDB;
using Cloud9.Ingestion.Abilities;
using Cloud9.Ingestion.Jobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests.Integration;

public sealed class UtilityImportIntegrationTests
{
    [Fact]
    public async Task ReimportPreservesHttpAggregatesAndMissingPositions()
    {
        using var fixture = new GridFixture();
        PlayerReportApiTests.WriteSeries(fixture, includeInvalidSession: true);
        const string supplementDirectory = "val-ability-supplements";
        Directory.CreateDirectory(Path.Combine(fixture.Options.Value.DataPath, supplementDirectory));
        fixture.Write(Path.Combine(supplementDirectory, "42.jsonl.zst"),
        [
            new
            {
                series_id = "42", game_id = "g", grid_event_id = "cast-1", in_grid = true,
                occurred_at = At(4), player_id = "p", ability = "flash", slot = "ABILITY_1", charges_consumed = 1, quality = "ok",
                interpolated = new { position = new { x = 1, y = 2, z = 3 }, view = new { x = 1, y = 0, z = 0 } }
            }
        ]);
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(fixture.Options);
        builder.Services.AddSingleton(fixture.Reader);
        builder.Services.AddSingleton(fixture.Reconstructor);
        builder.Services.AddSingleton(fixture.Extractor);
        builder.Services.AddSingleton<GridReplayReader>();
        builder.Services.AddSingleton<GridMatchQueries>();
        builder.Services.AddSingleton<GridAbilitySupplementImporter>();
        builder.Services.AddSingleton<GridAbilityNormalizer>();
        builder.Services.AddSingleton<UtilityStorage>();
        builder.Services.AddSingleton<UtilityQueryService>();
        builder.Services.AddPlayerReportAnalytics();
        builder.Services.AddLocalImports();
        await using var app = builder.Build();
        app.MapUtilityEndpoints();
        app.MapPlayerReportAnalytics();
        app.MapLocalImports();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };

        Assert.Equal(0, await GridUtilityImportCommand.RunAsync(app.Services, "42"));
        var initial = await ReadUsageAsync();
        Assert.Equal(new UtilityUsage(3, 2, 2), initial);
        Assert.Equal(0, await GridUtilityImportCommand.RunAsync(app.Services, "42"));
        Assert.Equal(initial, await ReadUsageAsync());

        fixture.Write(Path.Combine(supplementDirectory, "42.jsonl.zst"),
        [
            new
            {
                series_id = "42", game_id = "g", grid_event_id = "cast-1", in_grid = true,
                occurred_at = At(4), player_id = "p", ability = "flash", slot = "ABILITY_1", charges_consumed = 1, quality = "ok",
                interpolated = new { position = new { x = 25, y = 2, z = 3 }, view = new { x = 1, y = 0, z = 0 } }
            }
        ]);
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.Services.GetRequiredService<IUtilityImportRunner>().RunAsync("42", stage =>
            {
                if (stage == ImportStage.Writing) cancellation.Cancel();
            }, cancellation.Token));
        var storedSupplement = Assert.Single(app.Services.GetRequiredService<GridMatchQueries>().ListSupplementCasts("42", "g", default));
        Assert.Equal(1, storedSupplement.Interpolated!.Value.GetProperty("position").GetProperty("x").GetInt32());

        var casts = await http.GetFromJsonAsync<UtilityPage<UtilityCast>>("/api/utility/casts?seriesId=42");
        Assert.Equal(new[] { "cast-2", "cast-1" }, casts!.Items.Select(cast => cast.GridEventId));
        var missing = await http.GetFromJsonAsync<UtilityPage<UtilityCast>>("/api/utility/casts?seriesId=42&hasPosition=false");
        Assert.Null(Assert.Single(missing!.Items).Position);
        Assert.Equal("cast-2", missing.Items[0].GridEventId);
        Assert.Equal(new CastPosition(1, 2, 3), casts.Items[1].Position);

        var report = await http.GetFromJsonAsync<AntiStratReport>("/api/reports/scouting?seriesId=42&teamId=a");
        var insight = Assert.Single(report!.Insights, item => item.Section == ReportSection.Utility);
        Assert.Equal(initial!.RoundsWithCasts, insight.ObservedRounds);
        Assert.Equal(initial.EligibleRounds, insight.EligibleRounds);
        var quality = await http.GetFromJsonAsync<DatasetQualityReport>("/api/datasets/42/quality");
        Assert.Equal((2, 1, 1, 0), (quality!.Sessions, quality.ValidSessions, quality.InvalidSessions, quality.UnknownSessions));
        Assert.Equal((3L, 2L, 1L, 1L), (quality.ImportedRounds, quality.ImportedCasts, quality.CastsWithoutPosition, quality.CastsWithoutDirection));
        Assert.Equal(1, quality.CastQuality["grid_only"]);
        Assert.Equal(1, quality.CastQuality["ok"]);

        using var enqueue = await http.PostAsJsonAsync("/api/import/jobs", new { seriesId = "42" });
        Assert.Equal(System.Net.HttpStatusCode.Accepted, enqueue.StatusCode);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        ImportJobStatus? job;
        do
        {
            job = await http.GetFromJsonAsync<ImportJobStatus>(enqueue.Headers.Location, timeout.Token);
            if (job?.State is "queued" or "running") await Task.Delay(20, timeout.Token);
        } while (job?.State is "queued" or "running");
        Assert.Equal(new UtilityImportResult(2, 3), job!.Result);
        Assert.Equal(initial, await ReadUsageAsync());

        Task<UtilityUsage?> ReadUsageAsync() => http.GetFromJsonAsync<UtilityUsage>(
            "/api/utility/usage?seriesId=42&teamId=a&abilityId=flash");
    }
}
