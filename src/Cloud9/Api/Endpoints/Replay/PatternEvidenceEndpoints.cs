using Cloud9.Infrastructure.Evidence;

namespace Cloud9.Api.Endpoints.Replay;

internal static class PatternEvidenceEndpoints
{
    public static void MapPatternEvidenceEndpoints(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/api/replay/{seriesId}/{session:int}/{gameId}/{roundId}/events/{eventId}", ResolveAsync)
            .AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync);

    private static async Task<IResult> ResolveAsync(string seriesId, int session, string gameId, string roundId, string eventId,
        PatternEvidenceService service, CancellationToken token)
    {
        var round = new EvidenceRound(seriesId, session, gameId, roundId);
        var result = await service.BuildAsync([round], [new(round, eventId)], token);
        return result.Events.Count == 1
            ? Results.Ok(result.Events[0])
            : Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Replay event not found");
    }
}
