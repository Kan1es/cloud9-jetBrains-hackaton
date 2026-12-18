using System.Net.Http.Json;
using Cloud9.Analytics.Replay.Cache;
using Cloud9.Analytics.Replay.Frames;
using Cloud9.Analytics.Reports.HistoricalCounters;
using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Strategies.Drift;
using Cloud9.Grid;
using Cloud9.Infrastructure.DuckDB;
using Cloud9.Ingestion.Jobs;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cloud9.Tests;

public sealed class ReserveAnalyticsTests
{
    [Fact]
    public async Task ReusesReplayAndInvalidatesItWhenSourceContentChanges()
    {
        using var fixture = new GridFixture();
        PlayerReportApiTests.WriteSeries(fixture);
        var source = Path.Combine(fixture.Options.Value.DataPath, "events_42_grid.jsonl.zst");
        var modified = File.GetLastWriteTimeUtc(source);
        var reader = new GridReplayReader(fixture.Extractor, fixture.Options);
        using var cache = new ReplayFrameCache(reader, new ReplayFrameGenerator(reader, fixture.Reconstructor));
        var key = new ReplayRoundKey("42", 1, "g", "r1");
        var first = await cache.ReadAsync(key);
        Assert.NotNull(first);
        Assert.Same(first, await cache.ReadAsync(key));

        PlayerReportApiTests.WriteSeries(fixture, openingEventId: "replacement");
        File.SetLastWriteTimeUtc(source, modified);
        var next = await cache.ReadAsync(key);
        Assert.NotNull(next);
        Assert.NotSame(first, next);
        Assert.Contains(next.Timeline, item => item.Source.Id == "replacement");
        Assert.Null(await cache.ReadAsync(key with { Session = 2 }));
    }

    [Fact]
    public void ComparesOnlyMatchingStrataAndExposesSampleSize()
    {
        var drift = StrategyDriftService.CompareSamples(
            [Sample("ascent", "attacker", 10, 4), Sample("bind", "defender", 12, 3)],
            [Sample("ascent", "attacker", 2, 1), Sample("bind", "attacker", 9, 3)]);
        var paired = Assert.Single(drift, group => group.Map == "ascent");
        Assert.Equal((10, 2), (paired.BaselineRounds, paired.ComparisonRounds));
        Assert.Contains("small-sample", paired.Warnings);
        Assert.Contains("unclassified-rounds", paired.Warnings);
        Assert.Equal(0.1, Assert.Single(paired.Patterns).Difference!.Value, precision: 8);
        Assert.All(drift.Where(group => group.Map == "bind"), group =>
        {
            Assert.Contains("incomparable-samples", group.Warnings);
            Assert.Null(Assert.Single(group.Patterns).Difference);
        });

        static StrategySample Sample(string map, string side, int eligible, int observed) =>
            new(map, side, eligible, observed, [new("spike-plant", observed, eligible, 0, 0, 0, null, [], [])]);
    }

    [Fact]
    public async Task FindsOnlyEarlierResponsesWithTwoResolvableLinks()
    {
        using var fixture = new GridFixture();
        PlayerReportApiTests.WriteSeries(fixture);
        await using var app = await PlayerReportApiTests.StartAsync(fixture);
        using var http = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)) };
        const string query = "/api/reports/historical-counters?seriesIds=42,42&opponentId=b&map=ascent&side=defender&strategyId=opening-kill";
        var result = await http.GetFromJsonAsync<HistoricalCounterResult>(query + "&before=2026-01-02T00:00:00Z");
        var example = Assert.Single(result!.Examples);
        Assert.Equal("a", example.WinningTeamId);
        Assert.Equal(1000, example.ResponseLatencyMs);
        foreach (var link in new[] { example.Pattern.ReplayUrl, example.Response.ReplayUrl })
        {
            using var response = await http.GetAsync(link);
            Assert.True(response.IsSuccessStatusCode);
        }
        var empty = await http.GetFromJsonAsync<HistoricalCounterResult>(query + "&before=2025-01-01T00:00:00Z");
        Assert.Empty(empty!.Examples);
    }

    [Fact]
    public void RejectsDuplicateAndDanglingRecordsBeforeReplacingTheSeries()
    {
        using var fixture = new GridFixture();
        var storage = new UtilityStorage(fixture.Options);
        var sample = UtilityFixtures.Series();
        storage.ReplaceSeries(sample, default);
        Assert.Throws<InvalidDataException>(() => storage.ReplaceSeries(sample with { Casts = [sample.Casts[0], sample.Casts[0]] }, default));
        Assert.Throws<InvalidDataException>(() => storage.ReplaceSeries(sample with
        {
            Casts = [sample.Casts[0] with { RoundId = "missing" }]
        }, default));
        using var connection = storage.OpenReadConnection(default);
        Assert.NotNull(connection);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM utility_casts";
        Assert.Equal(2L, command.ExecuteScalar());
    }

    [Fact]
    public async Task CancelsRunningJobAndAllowsTheSeriesToBeRequeued()
    {
        var runner = new ControlledRunner();
        using var queue = new LocalImportQueue(runner, NullLogger<LocalImportQueue>.Instance);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await queue.StartAsync(timeout.Token);
        try
        {
            var job = queue.Enqueue("42")!;
            await runner.Started.Task.WaitAsync(timeout.Token);
            Assert.Equal(job.Id, queue.Enqueue("42")!.Id);
            Assert.Equal("canceling", queue.Cancel(job.Id)!.State);
            await WaitFor(job.Id, "canceled");
            var retry = queue.Enqueue("42")!;
            Assert.NotEqual(job.Id, retry.Id);
            await WaitFor(retry.Id, "completed");
        }
        finally
        {
            await queue.StopAsync(CancellationToken.None);
        }

        async Task WaitFor(Guid id, string state)
        {
            while (queue.Get(id)?.State != state) await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class ControlledRunner : IUtilityImportRunner
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<UtilityImportResult> RunAsync(string seriesId, Action<ImportStage> progress, CancellationToken token)
        {
            progress(ImportStage.Normalizing);
            if (Started.TrySetResult()) await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new(1, 1);
        }
    }
}
