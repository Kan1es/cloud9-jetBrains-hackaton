using System.Globalization;
using System.Text.Json;
using Cloud9.Grid;
using DuckDB.NET.Data;

namespace Cloud9.Api;

internal static class ValorantEndpoints
{
    public static void MapValorantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var matches = endpoints.MapGroup("/api/matches").AddEndpointFilter(HandleDataErrorsAsync);
        matches.MapGet("", ListMatches);
        matches.MapGet("/{seriesId}", GetMatch);

        var games = matches.MapGroup("/{seriesId}/games/{gameId}").AddEndpointFilter(RequireGameAsync);
        games.MapGet("/rounds", ListRoundsAsync);
        games.MapGet("/rounds/{roundId}", GetRoundAsync);
        games.MapGet("/ability-casts", (string seriesId, string gameId, GridMatchQueries queries, CancellationToken token) =>
            Results.Ok(queries.ListSupplementCasts(seriesId, gameId, token)));
    }

    private static IResult ListMatches(string? limit, string? offset, GridMatchQueries queries, CancellationToken token)
    {
        if (!int.TryParse(limit ?? "50", NumberStyles.None, CultureInfo.InvariantCulture, out var pageSize)
            || pageSize is < 1 or > 100
            || !int.TryParse(offset ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out var start))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid pagination",
                detail: "Use a limit from 1 to 100 and a non-negative integer offset.");
        }

        return Results.Ok(new { items = queries.ListMatches(pageSize, start, token), limit = pageSize, offset = start });
    }

    private static IResult GetMatch(string seriesId, GridMatchQueries queries, GridReplayReader replay, CancellationToken token)
    {
        var games = queries.ListGames(seriesId, token);
        return games.Count > 0
            ? Results.Ok(new { seriesId, hasReplay = replay.FindFeed(seriesId) is not null, games })
            : NotFound("Match not found");
    }

    private static async Task<IResult> ListRoundsAsync(string seriesId, string gameId, GridReplayReader replay,
        CancellationToken token)
    {
        if (replay.FindFeed(seriesId) is not { } path)
        {
            return NotFound("GRID event file not found");
        }

        var rounds = new List<RoundSummary>();
        await foreach (var round in replay.ReadGameRoundsAsync(path, seriesId, gameId, token))
        {
            rounds.Add(new(round.RoundId, round.RoundNumber, round.Started.Cursor.OccurredAt,
                round.LiveStarted?.Cursor.OccurredAt, round.Ended?.Cursor.OccurredAt,
                round.WinnerTeamId, round.Kills.Length, round.Casts.Length));
        }
        return Results.Ok(rounds);
    }

    private static async Task<IResult> GetRoundAsync(string seriesId, string gameId, string roundId, GridReplayReader replay,
        CancellationToken token)
    {
        if (replay.FindFeed(seriesId) is not { } path)
        {
            return NotFound("GRID event file not found");
        }

        await foreach (var round in replay.ReadGameRoundsAsync(path, seriesId, gameId, token))
        {
            if (round.RoundId == roundId)
            {
                return Results.Ok(round);
            }
        }
        return NotFound("Round not found");
    }

    private static ValueTask<object?> RequireGameAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        var seriesId = (string)request.RouteValues["seriesId"]!;
        var gameId = (string)request.RouteValues["gameId"]!;
        var queries = context.HttpContext.RequestServices.GetRequiredService<GridMatchQueries>();
        return queries.GameExists(seriesId, gameId, context.HttpContext.RequestAborted)
            ? next(context)
            : ValueTask.FromResult<object?>(NotFound("Game not found in this match"));
    }

    internal static async ValueTask<object?> HandleDataErrorsAsync(EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (Exception exception) when (exception is DuckDBException or IOException or InvalidDataException
            or UnauthorizedAccessException or JsonException)
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger(nameof(ValorantEndpoints));
            logger.LogError(exception, "Could not read local GRID data");
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "GRID data is unavailable");
        }
    }

    private static IResult NotFound(string title) =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, title: title);

    private sealed record RoundSummary(
        string RoundId, int? RoundNumber, DateTimeOffset StartedAt, DateTimeOffset? LiveStartedAt,
        DateTimeOffset? EndedAt, string? WinnerTeamId, int KillCount, int CastCount);
}
