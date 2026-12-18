using System.Text.Json;
using Cloud9.Analytics.Operator.Tracking;
using Cloud9.Grid;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Analytics.Operator.Positions;

internal sealed class OperatorPositionAnalyzer(OperatorWeaponTracker tracker, GridMatchReconstructor reconstructor)
{
    // Cells use GRID world units. Timing buckets are relative to the end of freeze time.
    public async Task<OperatorPositionAnalysis> AnalyzeAsync(string path, int cellSize = 500, int bucketMs = 5000,
        CancellationToken token = default, Func<OperatorPossession, bool>? include = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bucketMs);
        var scopes = new Dictionary<(string SeriesId, int Session, string GameId, string RoundId), RoundEvidence>();
        var intervals = new List<IntervalEvidence>();
        await foreach (var possession in tracker.ReadAsync(path, token))
        {
            if (include?.Invoke(possession) == false)
            {
                continue;
            }
            var key = (possession.SeriesId, possession.Session, possession.GameId, possession.RoundId);
            if (!scopes.TryGetValue(key, out var round))
            {
                scopes.Add(key, round = new());
            }

            var interval = new IntervalEvidence(possession, round);
            round.Intervals.Add(interval);
            intervals.Add(interval);
        }

        if (intervals.Count == 0)
        {
            return new([], [], []);
        }

        var reversed = new HashSet<(int Session, string EventId)>();
        await foreach (var item in reconstructor.ReadEventsAsync(path, token))
        {
            var state = item.State;
            if (state.ReversedEventId is { } eventId)
            {
                reversed.Add((state.Cursor.Session, eventId));
            }
            if (state.EventType.Contains("-!", StringComparison.Ordinal) || state.Game is not { } game
                || state.Round is not { } currentRound
                || !scopes.TryGetValue((state.SeriesId, state.Cursor.Session, game.Id, currentRound.Id), out var round))
            {
                continue;
            }

            var source = new GridEventReference(state.EventId, state.Cursor);
            if (state.EventType == "round-ended-freezetime" && state.ActorId == currentRound.Id)
            {
                round.LiveStarts.Add(source);
            }

            foreach (var interval in round.Intervals)
            {
                var possession = interval.Possession;
                if (Compare(source.Cursor, possession.Start.Cursor) < 0
                    || (possession.End is { } end && Compare(source.Cursor, end.Cursor) >= 0))
                {
                    continue;
                }

                if (FindPosition(item, game, possession.PlayerId) is { } position)
                {
                    interval.Points.Add((source, position.X, position.Y));
                }
            }
        }

        var coverage = new List<OperatorPositionCoverage>(intervals.Count);
        var cells = new Dictionary<(string? Map, string? UnmappedGameId, long X, long Y), int>();
        var timings = new SortedDictionary<long, int>();
        foreach (var interval in intervals)
        {
            token.ThrowIfCancellationRequested();
            var possession = interval.Possession;
            var live = interval.Round.LiveStarts
                .Where(start => !reversed.Contains((possession.Session, start.Id)))
                .Select(start => (DateTimeOffset?)start.Cursor.OccurredAt).FirstOrDefault();
            var samples = new List<OperatorPositionSample>();
            foreach (var (source, x, y) in interval.Points)
            {
                if (reversed.Contains((possession.Session, source.Id)))
                {
                    continue;
                }

                long? time = live is { } anchor ? (long)(source.Cursor.OccurredAt - anchor).TotalMilliseconds : null;
                samples.Add(new(source, x, y, time));
                var cell = (possession.Map, possession.Map is null ? possession.GameId : null,
                    (long)Math.Floor(x / cellSize), (long)Math.Floor(y / cellSize));
                cells[cell] = cells.GetValueOrDefault(cell) + 1;
                if (time is { } elapsed)
                {
                    var bucket = (long)Math.Floor((double)elapsed / bucketMs) * bucketMs;
                    timings[bucket] = timings.GetValueOrDefault(bucket) + 1;
                }
            }
            coverage.Add(new(possession, samples, live is not null));
        }

        return new(coverage,
            [.. cells.OrderBy(entry => entry.Key.Map, StringComparer.Ordinal).ThenBy(entry => entry.Key.UnmappedGameId, StringComparer.Ordinal)
                .ThenBy(entry => entry.Key.X).ThenBy(entry => entry.Key.Y)
                .Select(entry => new OperatorPositionCell(entry.Key.Map, entry.Key.UnmappedGameId, entry.Key.X, entry.Key.Y, entry.Value))],
            [.. timings.Select(entry => new OperatorTimingBucket(entry.Key, entry.Value))]);
    }

    private static (double X, double Y)? FindPosition(GridMatchEvent item, GridGameState game, string playerId)
    {
        var explicitPosition = PlayerPosition(item.Actor, playerId) ?? PlayerPosition(item.Target, playerId);
        if (explicitPosition is not null)
        {
            return explicitPosition;
        }

        var lastPosition = game.Players.GetValueOrDefault(playerId)?.LastKnownPosition;
        return lastPosition is { } position && position.LastChangedAt == item.State.Cursor
            ? (position.X, position.Y) : null;
    }

    private static (double X, double Y)? PlayerPosition(JsonElement entity, string playerId)
    {
        if (Text(entity, "type") != "player" || Text(entity, "id") != playerId)
        {
            return null;
        }

        var state = Property(entity, "state");
        return Position(Property(state, "round")) ?? Position(Property(state, "game"));
    }

    private static int Compare(GridEventCursor first, GridEventCursor second) =>
        (first.SequenceNumber, first.EventIndex).CompareTo((second.SequenceNumber, second.EventIndex));

    private sealed class RoundEvidence
    {
        public List<IntervalEvidence> Intervals { get; } = [];
        public List<GridEventReference> LiveStarts { get; } = [];
    }

    private sealed record IntervalEvidence(OperatorPossession Possession, RoundEvidence Round)
    {
        public List<(GridEventReference Source, double X, double Y)> Points { get; } = [];
    }
}
