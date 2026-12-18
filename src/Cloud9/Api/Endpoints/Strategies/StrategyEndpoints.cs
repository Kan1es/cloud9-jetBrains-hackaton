using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Strategies.Zones;
using Cloud9.Grid;

namespace Cloud9.Api.Endpoints.Strategies;

internal static class StrategyEndpoints
{
    public static void MapStrategyEndpoints(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/api/strategies", GetStrategiesAsync).AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync);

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

        var groups = await aggregation.AnalyzeAsync(seriesId, teamId, zones, ClassifyObservedPattern, token);
        return Results.Ok(groups.Where(group => (map is null || string.Equals(group.Map, map, StringComparison.OrdinalIgnoreCase))
            && (side is null || string.Equals(group.Side, side, StringComparison.OrdinalIgnoreCase))));
    }

    // Keep comparisons available while the dedicated strategy classifier is being developed.
    private static StrategyObservation? ClassifyObservedPattern(StrategyRoundContext round)
    {
        if (round.Features.FirstPlant is { } plant && plant.TeamId == round.TeamId)
        {
            var strategy = round.PlantZone is { } zone ? $"spike-plant:{zone}" : "spike-plant";
            return new(strategy, plant.RoundTimeMs, [plant.Source.Id]);
        }
        if (round.Features.FirstEnemyKill is { Event.Killer.TeamId: { } team } opening && team == round.TeamId)
        {
            return new("opening-kill", opening.RoundTimeMs, [opening.Event.Source.Id]);
        }
        return null;
    }
}
