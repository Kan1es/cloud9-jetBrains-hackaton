using System.Text.Json;
using Cloud9.Grid;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Ingestion.Abilities;

internal sealed class GridAbilityNormalizer(GridRoundExtractor extractor, GridMatchQueries queries)
{
    public Task<UtilitySeries> NormalizeAsync(string seriesId, string feedPath, CancellationToken token) =>
        NormalizeAsync(seriesId, feedPath, gameId => queries.ListSupplementCasts(seriesId, gameId, token), token);

    internal async Task<UtilitySeries> NormalizeAsync(string seriesId, string feedPath,
        Func<string, IReadOnlyList<GridSupplementCast>> readSupplements, CancellationToken token)
    {
        var rounds = new List<UtilityRound>();
        var players = new List<UtilityRoundPlayer>();
        var casts = new List<UtilityCast>();
        var validRounds = new List<GridExtractedRound>();
        await foreach (var round in extractor.ReadAsync(feedPath, token, expectedSeriesId: seriesId))
        {
            if (round.SessionValid == true && round.SessionFinished && round.Ended is not null)
            {
                validRounds.Add(round);
            }
        }

        foreach (var game in validRounds.GroupBy(round => round.GameId))
        {
            token.ThrowIfCancellationRequested();
            var supplements = readSupplements(game.Key);
            var byEvent = supplements.Where(supplement => supplement.GridEventId is not null)
                .ToDictionary(supplement => supplement.GridEventId!, StringComparer.Ordinal);

            foreach (var round in game)
            {
                var context = ToRound(round);
                rounds.Add(context);
                players.AddRange(round.Players.Select(player => new UtilityRoundPlayer(seriesId, round.Session, round.GameId,
                    round.RoundId, player.Id, player.Name, player.TeamId, player.Side, player.Agent)));
                foreach (var cast in round.Casts)
                {
                    byEvent.TryGetValue(cast.Source.Id, out var supplement);
                    if (supplement is not null && ((cast.Caster is { } caster && caster.Id != supplement.PlayerId)
                        || Math.Abs((supplement.OccurredAt - cast.Source.Cursor.OccurredAt).TotalMilliseconds) > 1))
                    {
                        throw new InvalidDataException($"Conflicting GRID and Supplement identities for event '{cast.Source.Id}'.");
                    }

                    casts.Add(Normalize(context, cast, supplement));
                }
            }

            foreach (var supplement in supplements.Where(row => !row.InGrid))
            {
                var candidates = game.Where(round => supplement.OccurredAt >= round.Started.Cursor.OccurredAt
                    && supplement.OccurredAt < round.Ended!.Value.Cursor.OccurredAt).Take(2).ToArray();
                var round = candidates.Length == 1 ? candidates[0] : null;
                var context = round is null ? null : ToRound(round);
                var sessions = game.Select(entry => entry.Session).Distinct().Take(2).ToArray();
                if (context is null && sessions.Length != 1)
                {
                    continue;
                }
                var player = round?.Players.FirstOrDefault(entry => entry.Id == supplement.PlayerId);
                if (context is null)
                {
                    var identities = game.SelectMany(entry => entry.Players)
                        .Where(entry => entry.Id == supplement.PlayerId)
                        .Select(entry => entry with { Side = null }).Distinct().Take(2).ToArray();
                    player = identities.Length == 1 ? identities[0] : null;
                }
                casts.Add(Normalize(context ?? ToRound(game.First()), null, supplement, player, hasRound: context is not null));
            }
        }

        return new(seriesId, rounds, players, casts);
    }

    private static UtilityRound ToRound(GridExtractedRound round) => new(
        round.SeriesId, round.Session, round.GameId, round.RoundId, round.RoundNumber, round.Map,
        round.Started.Cursor.OccurredAt, round.LiveStarted?.Cursor.OccurredAt,
        round.Ended!.Value.Cursor.OccurredAt, round.WinnerTeamId);

    private static UtilityCast Normalize(UtilityRound context, GridAbilityCast? cast, GridSupplementCast? supplement,
        GridRoundPlayer? player = null, bool hasRound = true)
    {
        var source = cast?.Source;
        var occurredAt = source?.Cursor.OccurredAt ?? supplement!.OccurredAt;
        var sample = SelectSample(supplement);
        var point = Property(sample.State, "position");
        var view = Property(sample.State, "view");
        var position = Number(point, "x") is { } x && Number(point, "y") is { } y
            ? new CastPosition(x, y, Number(point, "z")) : null;
        var positionSource = position is null ? "missing" : sample.Source;
        if (position is null && cast?.Caster?.Position is { } grid)
        {
            position = new(grid.X, grid.Y, null);
            positionSource = "grid";
        }
        CastDirection? direction = null;
        if (Number(view, "x") is { } dx && Number(view, "y") is { } dy && Number(view, "z") is { } dz)
        {
            var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (double.IsFinite(length) && length > 0)
            {
                direction = new(dx / length, dy / length, dz / length);
            }
        }

        return new(source?.Id ?? $"supplement:{supplement!.SourceLine}", context.SeriesId, context.Session,
            context.GameId, hasRound ? context.RoundId : null, hasRound ? context.RoundNumber : null, context.Map,
            cast?.Caster?.TeamId ?? player?.TeamId, cast?.Caster?.Id ?? supplement?.PlayerId,
            cast?.Caster?.Name ?? player?.Name, cast?.Caster?.Agent ?? player?.Agent, cast?.Caster?.Side ?? player?.Side,
            cast?.AbilityId ?? supplement?.Ability, cast?.AbilityName, supplement?.Slot, supplement?.ChargesConsumed,
            occurredAt, hasRound && context.LiveStartedAt is { } live ? (long)(occurredAt - live).TotalMilliseconds : null,
            cast is not null ? cast.Phase == GridRoundPhase.FreezeTime
                : hasRound && context.LiveStartedAt is { } start ? occurredAt < start : null,
            supplement?.Quality ?? "grid_only", positionSource, positionSource is "interpolated" or "extrapolated" or "frame",
            position, direction, source?.Id, source?.Cursor.SequenceNumber, source?.Cursor.EventIndex, supplement?.SourceLine);
    }

    private static (JsonElement State, string Source) SelectSample(GridSupplementCast? supplement)
    {
        if (supplement is null)
        {
            return (default, "missing");
        }
        var interpolated = supplement.Interpolated.GetValueOrDefault();
        if (interpolated.ValueKind == JsonValueKind.Object)
        {
            if (supplement.Quality == "ok")
            {
                return (interpolated, "interpolated");
            }
            if (supplement.Quality == "missing_after" && Property(interpolated, "weight").ValueKind == JsonValueKind.Null)
            {
                return (interpolated, "extrapolated");
            }
        }

        var before = supplement.FrameBefore.GetValueOrDefault();
        var after = supplement.FrameAfter.GetValueOrDefault();
        var beforeOffset = Math.Abs(Number(before, "offset_ms") ?? double.PositiveInfinity);
        var afterOffset = Math.Abs(Number(after, "offset_ms") ?? double.PositiveInfinity);
        return (beforeOffset <= afterOffset ? before : after, "frame");
    }
}
