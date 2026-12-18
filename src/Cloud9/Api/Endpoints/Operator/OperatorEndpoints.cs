using Cloud9.Analytics.Operator.Positions;
using Cloud9.Analytics.Operator.Statistics;
using Cloud9.Analytics.Operator.Tracking;
using Cloud9.Grid;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cloud9.Api.Endpoints.Operator;

internal static class OperatorEndpoints
{
    public static IServiceCollection AddOperatorAnalytics(this IServiceCollection services)
    {
        services.TryAddSingleton<OperatorWeaponTracker>();
        return services.AddSingleton<OperatorPositionAnalyzer>().AddSingleton<OperatorStatisticsService>();
    }

    public static void MapOperatorEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/operator/{seriesId}").AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync);
        group.MapGet("/profile", ProfileAsync);
        group.MapGet("/positions", PositionsAsync);
        group.MapGet("/timings", TimingsAsync);
        group.MapGet("/statistics", StatisticsAsync);
        group.MapGet("/compare", CompareAsync);
    }

    private static Task<IResult> ProfileAsync(string seriesId, string playerId, [AsParameters] OperatorFilter filter,
        GridReplayReader replay, OperatorStatisticsService statistics, CancellationToken token) =>
        WithFeed(seriesId, filter, replay, async path =>
        {
            var profiles = await ReadStatisticsAsync(seriesId, path, filter, statistics, token);
            var player = profiles.FirstOrDefault(entry => entry.PlayerId == playerId);
            return Results.Ok(new { playerId, profile = player is null ? null : ToProfile(player) });
        });

    private static Task<IResult> StatisticsAsync(string seriesId, string? playerId, [AsParameters] OperatorFilter filter,
        GridReplayReader replay, OperatorStatisticsService statistics, CancellationToken token) =>
        WithFeed(seriesId, filter, replay, async path =>
        {
            var profiles = await ReadStatisticsAsync(seriesId, path, filter, statistics, token);
            return Results.Ok(profiles.Where(entry => playerId is null || entry.PlayerId == playerId));
        });

    private static Task<IResult> CompareAsync(string seriesId, string leftPlayerId, string rightPlayerId,
        [AsParameters] OperatorFilter filter, GridReplayReader replay, OperatorStatisticsService statistics, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(leftPlayerId) || string.IsNullOrWhiteSpace(rightPlayerId) || leftPlayerId == rightPlayerId)
        {
            return Task.FromResult(Invalid("Provide two distinct player IDs."));
        }

        return WithFeed(seriesId, filter, replay, async path =>
        {
            var profiles = await ReadStatisticsAsync(seriesId, path, filter, statistics, token);
            object Entry(string id)
            {
                var match = profiles.FirstOrDefault(profile => profile.PlayerId == id);
                return new { playerId = id, profile = match is null ? null : ToProfile(match) };
            }
            return Results.Ok(new { left = Entry(leftPlayerId), right = Entry(rightPlayerId) });
        });
    }

    private static Task<IResult> PositionsAsync(string seriesId, string? playerId, int? cellSize, [AsParameters] OperatorFilter filter,
        GridReplayReader replay, OperatorPositionAnalyzer analyzer, CancellationToken token)
    {
        var size = cellSize ?? 500;
        if (size is < 1 or > 10000)
        {
            return Task.FromResult(Invalid("Use cellSize between 1 and 10000 GRID units."));
        }
        return WithFeed(seriesId, filter, replay, async path =>
        {
            var result = await analyzer.AnalyzeAsync(path, cellSize: size, token: token,
                include: possession => Matches(possession, seriesId, playerId, filter));
            return Results.Ok(new { cellSize = size, result.Intervals, result.SpatialDistribution });
        });
    }

    private static Task<IResult> TimingsAsync(string seriesId, string? playerId, int? bucketMs, [AsParameters] OperatorFilter filter,
        GridReplayReader replay, OperatorPositionAnalyzer analyzer, CancellationToken token)
    {
        var size = bucketMs ?? 5000;
        if (size is < 100 or > 60000)
        {
            return Task.FromResult(Invalid("Use bucketMs between 100 and 60000."));
        }
        return WithFeed(seriesId, filter, replay, async path =>
        {
            var result = await analyzer.AnalyzeAsync(path, bucketMs: size, token: token,
                include: possession => Matches(possession, seriesId, playerId, filter));
            return Results.Ok(new { bucketMs = size, items = result.TimingDistribution, result.SamplesWithoutRoundTime });
        });
    }

    private static Task<IReadOnlyList<OperatorPlayerStatistics>> ReadStatisticsAsync(string seriesId, string path,
        OperatorFilter filter, OperatorStatisticsService statistics, CancellationToken token) =>
        statistics.AnalyzeAsync(path, token, round =>
        {
            CheckSeries(seriesId, round.SeriesId);
            return filter.Matches(round.Session, round.GameId, round.Map);
        });

    private static bool Matches(OperatorPossession possession, string seriesId, string? playerId, OperatorFilter filter)
    {
        CheckSeries(seriesId, possession.SeriesId);
        return (playerId is null || possession.PlayerId == playerId)
            && filter.Matches(possession.Session, possession.GameId, possession.Map);
    }

    private static void CheckSeries(string expected, string actual)
    {
        if (expected != actual)
        {
            throw new InvalidDataException("The event file belongs to a different GRID series.");
        }
    }

    private static Task<IResult> WithFeed(string seriesId, OperatorFilter filter, GridReplayReader replay,
        Func<string, Task<IResult>> read)
    {
        if (filter.Session is < 1)
        {
            return Task.FromResult(Invalid("Use a positive session number."));
        }
        return replay.FindFeed(seriesId) is { } path ? read(path) : Task.FromResult(
            Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "GRID event file not found"));
    }

    private static IResult Invalid(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid operator parameters", detail: detail);

    private static object ToProfile(OperatorPlayerStatistics player) => new
    {
        player.ObservedRounds,
        player.RoundsWithPossession,
        player.RoundsWithInventorySnapshot,
        player.OpeningSampleRounds,
        player.OpeningKills,
        player.OpeningDeaths,
        player.OpeningKillsWhileHolding,
        player.OpeningDeathsWhileHolding,
        confirmedKills = player.ConfirmedKills.Count,
        confirmedDeaths = player.ConfirmedDeaths.Count,
        player.KillsWithKnownWeapon,
        player.DeathsWithKnownWeapon,
        player.BuyEndMoney,
        player.BuyEndLoadout,
        player.BuyEndNetWorth
    };

    internal sealed class OperatorFilter
    {
        public int? Session { get; init; }
        public string? GameId { get; init; }
        public string? Map { get; init; }

        internal bool Matches(int session, string gameId, string? map) =>
            (Session is null || session == Session) && (GameId is null || gameId == GameId)
            && (Map is null || string.Equals(Map, map, StringComparison.OrdinalIgnoreCase));
    }
}
