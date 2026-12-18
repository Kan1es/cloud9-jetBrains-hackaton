using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Strategies.Drift;
using Cloud9.Analytics.Strategies.Zones;
using Cloud9.Grid;

namespace Cloud9.Api.Endpoints.Strategies;

internal static class StrategyEndpoints
{
    public static void MapStrategyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/strategies", GetStrategiesAsync).AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync);
        endpoints.MapGet("/api/strategies/drift", CompareAsync).AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync);
    }

    private static async Task<IResult> CompareAsync(string? baselineSeriesId, string? comparisonSeriesId, string? teamId,
        GridReplayReader replay, StrategyDriftService drift, CancellationToken token)
    {
        if (!GridReplayReader.IsSeriesId(baselineSeriesId) || !GridReplayReader.IsSeriesId(comparisonSeriesId)
            || baselineSeriesId == comparisonSeriesId || string.IsNullOrWhiteSpace(teamId))
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Use two different GRID series and a teamId");
        if (replay.FindFeed(baselineSeriesId) is null || replay.FindFeed(comparisonSeriesId) is null)
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "GRID event file not found");
        return Results.Ok(await drift.CompareAsync(baselineSeriesId, comparisonSeriesId, teamId, token));
    }

    private static async Task<IResult> GetStrategiesAsync(string? seriesId, string? teamId, string? map, string? side,
        GridReplayReader replay, StrategyAggregationService aggregation, ZoneMappingService zones, CancellationToken token)
    {
        if (!GridReplayReader.IsSeriesId(seriesId) || string.IsNullOrWhiteSpace(teamId)
            || (side is not null && !side.Equals("attacker", StringComparison.OrdinalIgnoreCase)
                && !side.Equals("defender", StringComparison.OrdinalIgnoreCase)))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid strategy filters",
                detail: "Provide a numeric seriesId and a teamId. Use attacker or defender for side.");
        }
        if (replay.FindFeed(seriesId) is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "GRID event file not found");
        }

        var groups = await aggregation.AnalyzeAsync(seriesId, teamId, zones, ObservedStrategyClassifier.Classify, token);
        return Results.Ok(groups.Where(group => (map is null || string.Equals(group.Map, map, StringComparison.OrdinalIgnoreCase))
            && (side is null || string.Equals(group.Side, side, StringComparison.OrdinalIgnoreCase))));
    }

}
