using Cloud9.Analytics.Classification.Rules;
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

    private static async Task<IResult> GetStrategiesAsync(string? seriesId, string? teamId, string? map, string? side, string? kind,
        GridReplayReader replay, StrategyAggregationService aggregation, ZoneMappingService zones, CancellationToken token)
    {
        if (!GridReplayReader.IsSeriesId(seriesId) || string.IsNullOrWhiteSpace(teamId) || kind is not (null or "tactical" or "observed")
            || (side is not null && !side.Equals("attacker", StringComparison.OrdinalIgnoreCase)
                && !side.Equals("defender", StringComparison.OrdinalIgnoreCase)))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid strategy filters",
                detail: "Provide a numeric seriesId and a teamId. Use attacker or defender for side and tactical or observed for kind.");
        }
        if (replay.FindFeed(seriesId) is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "GRID event file not found");
        }

        var observed = kind == "observed";
        var groups = await aggregation.AnalyzeAsync(seriesId, teamId, observed ? zones : TacticalStrategyClassifier.Zones,
            observed ? ObservedStrategyClassifier.Classify : TacticalStrategyClassifier.Classify, token, includeStrategyPositions: !observed);
        return Results.Ok(groups.Where(group => (map is null || string.Equals(group.Map, map, StringComparison.OrdinalIgnoreCase))
            && (side is null || string.Equals(group.Side, side, StringComparison.OrdinalIgnoreCase))));
    }

}
