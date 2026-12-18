using Cloud9.AI;
using Cloud9.Analytics.Reports;
using Cloud9.Analytics.Reports.HistoricalCounters;
using Cloud9.Grid;

namespace Cloud9.Api.Endpoints.Reports;

internal static class ScoutingReportEndpoints
{
    public static void MapScoutingReportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var reports = endpoints.MapGroup("/api/reports").AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync);
        reports.MapGet("/scouting", (string? seriesId, string? teamId, string? map, GridReplayReader replay,
            AntiStratReportService reports, EvidenceRecommendationService recommendations, CancellationToken token) =>
            GetReportAsync(seriesId, teamId, map, replay, reports, recommendations, recommendationsOnly: false, token));
        reports.MapGet("/recommendations", (string? seriesId, string? teamId, string? map, GridReplayReader replay,
            AntiStratReportService reports, EvidenceRecommendationService recommendations, CancellationToken token) =>
            GetReportAsync(seriesId, teamId, map, replay, reports, recommendations, recommendationsOnly: true, token));
        reports.MapGet("/historical-counters", GetHistoricalCountersAsync);
    }

    private static async Task<IResult> GetHistoricalCountersAsync(string? seriesIds, string? opponentId, string? map,
        string? side, string? strategyId, DateTimeOffset? before, GridReplayReader replay, HistoricalCounterService service,
        CancellationToken token)
    {
        var candidates = seriesIds?.Split(',', StringSplitOptions.TrimEntries) ?? [];
        if (candidates.Length is < 1 or > 4 || candidates.Any(id => !GridReplayReader.IsSeriesId(id))
            || string.IsNullOrWhiteSpace(opponentId) || string.IsNullOrWhiteSpace(map) || string.IsNullOrWhiteSpace(strategyId)
            || (!string.Equals(side, "attacker", StringComparison.OrdinalIgnoreCase) && !string.Equals(side, "defender", StringComparison.OrdinalIgnoreCase))
            || before is null)
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Use one to four comma-separated seriesIds, an opponentId, map, side, strategyId and before timestamp");

        if (candidates.Any(id => replay.FindFeed(id) is null))
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "GRID event file not found");
        return Results.Ok(await service.FindAsync(new(candidates, opponentId, map, side!, strategyId, before.Value), token));
    }

    private static async Task<IResult> GetReportAsync(string? seriesId, string? teamId, string? map,
        GridReplayReader replay, AntiStratReportService reports, EvidenceRecommendationService recommendations,
        bool recommendationsOnly, CancellationToken token)
    {
        if (!GridReplayReader.IsSeriesId(seriesId) || string.IsNullOrWhiteSpace(teamId))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid report parameters",
                detail: "Provide a numeric GRID seriesId and a teamId.");
        }
        if (replay.FindFeed(seriesId) is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "GRID event file not found");
        }

        var report = await recommendations.PrioritizeAsync(await reports.BuildAsync(seriesId, teamId, map, token), token);
        if (!recommendationsOnly)
        {
            return Results.Ok(report);
        }

        var evidence = report.Insights.SelectMany(insight => insight.Evidence).DistinctBy(item => item.Id)
            .ToDictionary(item => item.Id);
        return Results.Ok(report.Recommendations.Select(item => new
        {
            item.Text,
            Evidence = item.Evidence.Select(id => evidence[id])
        }));
    }
}
