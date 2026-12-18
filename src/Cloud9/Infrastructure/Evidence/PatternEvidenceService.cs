using Cloud9.Grid;

namespace Cloud9.Infrastructure.Evidence;

internal readonly record struct EvidenceRound(string SeriesId, int Session, string GameId, string RoundId);
internal readonly record struct EvidenceEventId(EvidenceRound Round, string EventId);
internal sealed record PatternEvidenceEvent(EvidenceEventId Id, GridEventCursor Cursor, string Type,
    string? ActorId, string? TargetId, string ReplayUrl);

internal sealed record PatternEvidence(IReadOnlyList<PatternEvidenceEvent> Events, int MatchedRounds, int EligibleRounds,
    IReadOnlyList<EvidenceEventId> Unresolved)
{
    public double? Frequency => EligibleRounds == 0 ? null : (double)MatchedRounds / EligibleRounds;
}

internal sealed class PatternEvidenceService(GridReplayReader replay, GridMatchReconstructor reconstructor)
{
    public async Task<PatternEvidence> BuildAsync(IEnumerable<EvidenceRound> eligibleRounds,
        IEnumerable<EvidenceEventId> occurrences, CancellationToken token = default)
    {
        var eligible = eligibleRounds.ToHashSet();
        var requested = occurrences.Distinct().ToArray();
        var resolved = new Dictionary<EvidenceEventId, PatternEvidenceEvent>();
        foreach (var group in requested.Where(id => eligible.Contains(id.Round)).GroupBy(id => id.Round.SeriesId))
        {
            token.ThrowIfCancellationRequested();
            if (replay.FindFeed(group.Key) is not { } path)
            {
                continue;
            }

            var ids = group.ToHashSet();
            var reverted = new HashSet<(int Session, string EventId)>();
            var invalidSessions = new HashSet<int>();
            var matches = new List<PatternEvidenceEvent>();
            await foreach (var state in reconstructor.ReadAsync(path, token))
            {
                if (state.SeriesId != group.Key)
                {
                    throw new InvalidDataException("The event file belongs to a different GRID series.");
                }

                var session = state.Cursor.Session;
                if (state.ReversedEventId is { } reversed) reverted.Add((session, reversed));
                if (state.SessionResult?.Valid == false) invalidSessions.Add(session);
                if (state.EventType == "series-!started-game" && state.TargetId is { } game)
                    matches.RemoveAll(match => match.Id.Round.Session == session && match.Id.Round.GameId == game);
                if (state.EventType == "game-!started-round" && state.ActorId is { } gameId && state.TargetId is { } roundId)
                    matches.RemoveAll(match => match.Id.Round == new EvidenceRound(group.Key, session, gameId, roundId));

                if (state.Game is not { } currentGame || state.Round is not { } round
                    || state.EventType.Contains("-!", StringComparison.Ordinal))
                {
                    continue;
                }
                var id = new EvidenceEventId(new(group.Key, session, currentGame.Id, round.Id), state.EventId);
                if (ids.Contains(id))
                {
                    matches.Add(new(id, state.Cursor, state.EventType, state.ActorId, state.TargetId, ReplayUrl(id)));
                }
            }

            foreach (var match in matches)
            {
                var round = match.Id.Round;
                if (!invalidSessions.Contains(round.Session) && !reverted.Contains((round.Session, match.Id.EventId)))
                {
                    resolved.TryAdd(match.Id, match);
                }
            }
        }

        var events = requested.Where(resolved.ContainsKey).Select(id => resolved[id]).ToArray();
        return new(events, events.Select(item => item.Id.Round).Distinct().Count(), eligible.Count,
            [.. requested.Where(id => !resolved.ContainsKey(id))]);
    }

    private static string ReplayUrl(EvidenceEventId id)
    {
        var round = id.Round;
        return $"/api/replay/{Uri.EscapeDataString(round.SeriesId)}/{round.Session}/{Uri.EscapeDataString(round.GameId)}"
            + $"/{Uri.EscapeDataString(round.RoundId)}/events/{Uri.EscapeDataString(id.EventId)}";
    }
}
