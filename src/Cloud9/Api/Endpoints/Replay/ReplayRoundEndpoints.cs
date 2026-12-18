using Cloud9.Analytics.Replay.Cache;
using Cloud9.Analytics.Replay.Frames;
using Cloud9.Grid;

namespace Cloud9.Api.Endpoints.Replay;

internal static class ReplayRoundEndpoints
{
    public static void MapReplayRoundEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var replay = endpoints.MapGroup("/api/replay/{seriesId}").AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync);
        replay.MapGet("/rounds", GetRoundsAsync);
        var round = replay.MapGroup("/{session:int}/{gameId}/{roundId}");
        round.MapGet("/keyframes", (string seriesId, int session, string gameId, string roundId,
            ReplayFrameCache generator, CancellationToken token) =>
            GetRoundAsync(new(seriesId, session, gameId, roundId), generator, round => round.Keyframes, token));
        round.MapGet("/timeline", (string seriesId, int session, string gameId, string roundId,
            ReplayFrameCache generator, CancellationToken token) =>
            GetRoundAsync(new(seriesId, session, gameId, roundId), generator, round => round.Timeline, token));
    }

    private static async Task<IResult> GetRoundsAsync(string seriesId, string? gameId, int? session,
        GridReplayReader replay, CancellationToken token)
    {
        if (!GridReplayReader.IsSeriesId(seriesId) || string.IsNullOrWhiteSpace(gameId) || session is < 1)
        {
            return InvalidKey();
        }
        if (replay.FindFeed(seriesId) is not { } path)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "GRID event file not found");
        }

        var rounds = new List<ReplayRoundSummary>();
        await foreach (var round in replay.ReadGameRoundsAsync(path, seriesId, gameId, token))
        {
            if (round.SessionValid != false && round.Ended is { } end && (session is null || session == round.Session))
            {
                var start = round.Started.Cursor.OccurredAt;
                rounds.Add(new(new(seriesId, round.Session, gameId, round.RoundId), round.Map, round.RoundNumber, start,
                    (long)(end.Cursor.OccurredAt - start).TotalMilliseconds, round.WinnerTeamId));
            }
        }
        return Results.Ok(rounds);
    }

    private static async Task<IResult> GetRoundAsync<T>(ReplayRoundKey key, ReplayFrameCache generator,
        Func<RoundReplay, IReadOnlyList<T>> items, CancellationToken token)
    {
        if (!GridReplayReader.IsSeriesId(key.SeriesId) || key.Session < 1
            || string.IsNullOrWhiteSpace(key.GameId) || string.IsNullOrWhiteSpace(key.RoundId))
        {
            return InvalidKey();
        }
        var replay = await generator.ReadAsync(key, token);
        return replay is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Replay round not found")
            : Results.Ok(new { replay.Key, replay.Map, replay.RoundNumber, replay.LiveStartsAtMs, Items = items(replay) });
    }

    private static IResult InvalidKey() => Results.Problem(statusCode: StatusCodes.Status400BadRequest,
        title: "Invalid replay key", detail: "Use a numeric seriesId, a gameId, and a positive session when provided.");

    private sealed record ReplayRoundSummary(ReplayRoundKey Key, string? Map, int? RoundNumber, DateTimeOffset StartsAt,
        long DurationMs, string? WinnerTeamId);
}
