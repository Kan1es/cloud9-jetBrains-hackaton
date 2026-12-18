using Cloud9.Analytics.Players.Advanced;
using Cloud9.Analytics.Players.Performance;
using Cloud9.Grid;

namespace Cloud9.Api.Endpoints.Players;

internal static class PlayerAnalyticsEndpoints
{
    public static void MapPlayerAnalyticsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var players = endpoints.MapGroup("/api/players").AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync);
        players.MapGet("", GetPerformanceAsync);
        players.MapGet("/trade-clutch", GetTradeClutchAsync);
    }

    private static async Task<IResult> GetPerformanceAsync(string? seriesId, string? map, string? playerId,
        string? side, string? agent, GridReplayReader replay, PlayerPerformanceService performance, CancellationToken token)
    {
        if (!GridReplayReader.IsSeriesId(seriesId))
        {
            return Invalid("Use a numeric GRID seriesId.");
        }
        if (side is not null && !side.Equals("attacker", StringComparison.OrdinalIgnoreCase)
            && !side.Equals("defender", StringComparison.OrdinalIgnoreCase))
        {
            return Invalid("Use attacker or defender for side.");
        }
        if (replay.FindFeed(seriesId) is not { } path)
        {
            return MissingFeed();
        }

        return Results.Ok(await performance.AnalyzeAsync(path, new(seriesId, map, playerId, side, agent), token));
    }

    private static async Task<IResult> GetTradeClutchAsync(string? seriesId, string? map, string? playerId,
        int? tradeWindowMs, GridReplayReader replay, TradeClutchService metrics, CancellationToken token)
    {
        if (!GridReplayReader.IsSeriesId(seriesId))
        {
            return Invalid("Use a numeric GRID seriesId.");
        }
        if (tradeWindowMs is < 1 or > 60_000)
        {
            return Invalid("Use tradeWindowMs between 1 and 60000.");
        }
        if (replay.FindFeed(seriesId) is not { } path)
        {
            return MissingFeed();
        }

        var rounds = new List<RoundTradeClutchMetrics>();
        await foreach (var round in metrics.ReadAsync(path, tradeWindowMs ?? TradeClutchService.DefaultTradeWindowMs, token))
        {
            if (round.SeriesId != seriesId)
            {
                throw new InvalidDataException("The event file belongs to a different GRID series.");
            }
            if (map is not null && !string.Equals(map, round.Map, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (playerId is null)
            {
                rounds.Add(round);
                continue;
            }

            var trades = round.Trades.Where(trade => trade.TradedPlayerId == playerId || trade.TraderId == playerId
                || trade.OpponentId == playerId).ToArray();
            var clutches = round.Clutches.Where(clutch => clutch.PlayerId == playerId).ToArray();
            if (trades.Length > 0 || clutches.Length > 0)
            {
                rounds.Add(round with { Trades = trades, Clutches = clutches });
            }
        }
        return Results.Ok(rounds);
    }

    private static IResult Invalid(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid player analytics parameters", detail: detail);

    private static IResult MissingFeed() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "GRID event file not found");
}
