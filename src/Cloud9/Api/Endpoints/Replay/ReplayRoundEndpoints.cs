using Cloud9.Analytics.Replay.Cache;
using Cloud9.Analytics.Replay.Frames;
using Cloud9.Grid;
using Contract = Cloud9.Contracts.Replay;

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
            GetRoundAsync(new(seriesId, session, gameId, roundId), generator, round => round.Keyframes.Select(ToContract).ToArray(), token));
        round.MapGet("/timeline", (string seriesId, int session, string gameId, string roundId,
            ReplayFrameCache generator, CancellationToken token) =>
            GetRoundAsync(new(seriesId, session, gameId, roundId), generator, round => round.Timeline.Select(ToContract).ToArray(), token));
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

        var rounds = new List<Contract.ReplayRoundSummary>();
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
            : Results.Ok(new Contract.ReplayRoundResponse<T>(new(key.SeriesId, key.Session, key.GameId, key.RoundId),
                replay.Map, replay.RoundNumber, replay.LiveStartsAtMs, items(replay)));
    }

    private static IResult InvalidKey() => Results.Problem(statusCode: StatusCodes.Status400BadRequest,
        title: "Invalid replay key", detail: "Use a numeric seriesId, a gameId, and a positive session when provided.");

    private static Contract.ReplayKeyframe ToContract(ReplayKeyframe frame) =>
        new(ToContract(frame.Source), frame.TimeMs, (Contract.ReplayPhase)frame.Phase, (Contract.ReplaySpike)frame.Spike,
            frame.Segment, frame.Players.Select(player => new Contract.ReplayPlayer(player.Id, player.TeamId, player.Agent,
                player.Alive, player.Health, player.Position is { } position
                    ? new(position.X, position.Y, ToContract(position.LastChangedAt)) : null)).ToArray());

    private static Contract.ReplayTimelineEvent ToContract(ReplayTimelineEvent item) =>
        new(ToContract(item.Source), item.TimeMs, item.Type, item.ActorId, item.TargetId);

    private static Contract.ReplaySource ToContract(GridEventReference source) => new(source.Id, ToContract(source.Cursor));

    private static Contract.ReplayCursor ToContract(GridEventCursor cursor) =>
        new(cursor.SequenceNumber, cursor.EventIndex, cursor.OccurredAt, cursor.Session);
}
