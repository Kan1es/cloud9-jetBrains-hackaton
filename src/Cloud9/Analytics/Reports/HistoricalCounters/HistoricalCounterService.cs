using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Strategies.Features;
using Cloud9.Analytics.Strategies.Zones;
using Cloud9.Grid;
using Cloud9.Infrastructure.Evidence;

namespace Cloud9.Analytics.Reports.HistoricalCounters;

internal sealed record HistoricalCounterQuery(IReadOnlyList<string> SeriesIds, string OpponentId, string Map, string Side,
    string StrategyId, DateTimeOffset Before);
internal sealed record HistoricalCounterExample(string WinningTeamId, long ResponseLatencyMs,
    PatternEvidenceEvent Pattern, PatternEvidenceEvent Response);
internal sealed record HistoricalCounterResult(string Interpretation, IReadOnlyList<HistoricalCounterExample> Examples);

internal sealed class HistoricalCounterService(GridReplayReader replay, RoundFeatureExtractor extractor, ZoneMappingService zones,
    PatternEvidenceService evidence)
{
    public async Task<HistoricalCounterResult> FindAsync(HistoricalCounterQuery query, CancellationToken token)
    {
        var matches = new Dictionary<EvidenceRound, (string Winner, long Latency, EvidenceEventId Pattern, EvidenceEventId Response)>();
        foreach (var series in query.SeriesIds.Distinct(StringComparer.Ordinal))
        {
            if (replay.FindFeed(series) is not { } path) continue;
            await foreach (var item in extractor.ReadAsync(path, token))
            {
                var round = item.Round;
                if (round.SeriesId != series) throw new InvalidDataException("The event file belongs to a different GRID series.");
                if (round.SessionValid != true || round.Ended is not { } end || end.Cursor.OccurredAt >= query.Before
                    || round.WinnerTeamId is not { } winner || winner == query.OpponentId
                    || !string.Equals(query.Map, round.Map, StringComparison.OrdinalIgnoreCase))
                    continue;

                var states = new[] { item.AtLiveStart, item.AtStart, item.AtEnd }.OfType<RoundStateFeatures>().ToArray();
                var side = states.SelectMany(state => state.Teams)
                    .FirstOrDefault(team => team.TeamId == query.OpponentId && team.Side is not null)?.Side;
                if (!string.Equals(query.Side, side, StringComparison.OrdinalIgnoreCase)) continue;
                var zone = zones.FindZone(round.Map, item.FirstPlant?.Position);
                var pattern = ObservedStrategyClassifier.Classify(new(item, query.OpponentId, side, zone));
                if (pattern?.StrategyId != query.StrategyId) continue;
                var trigger = item.FirstPlant is { } plant && plant.Source.Id == pattern.EvidenceEventIds[0]
                    ? plant.Source : item.FirstEnemyKill!.Event.Source;

                var roster = states.SelectMany(state => state.Players).Where(player => player.TeamId is not null)
                    .ToLookup(player => player.PlayerId, StringComparer.Ordinal);
                var response = item.Kills.FirstOrDefault(kill => kill.AfterFreezeTime == true
                    && kill.Event.Type == "player-killed-player"
                    && (kill.Event.Source.Cursor.SequenceNumber, kill.Event.Source.Cursor.EventIndex)
                        .CompareTo((trigger.Cursor.SequenceNumber, trigger.Cursor.EventIndex)) > 0
                    && kill.Event.Source.Cursor.OccurredAt >= trigger.Cursor.OccurredAt
                    && Team(kill.Event.Killer) == winner && Team(kill.Event.Victim) == query.OpponentId);
                if (response is null) continue;

                var key = new EvidenceRound(series, round.Session, round.GameId, round.RoundId);
                var latency = (long)(response.Event.Source.Cursor.OccurredAt - trigger.Cursor.OccurredAt).TotalMilliseconds;
                matches.TryAdd(key, (winner, latency, new(key, trigger.Id), new(key, response.Event.Source.Id)));

                string? Team(GridEventPlayer? player) => player is null
                    ? null : player.TeamId ?? roster[player.Id].FirstOrDefault()?.TeamId;
            }
        }

        var resolved = (await evidence.BuildAsync(matches.Keys,
            matches.Values.SelectMany(item => new[] { item.Pattern, item.Response }), token)).Events.ToDictionary(item => item.Id);
        var examples = matches.Values.Where(item => resolved.ContainsKey(item.Pattern) && resolved.ContainsKey(item.Response))
            .Select(item => new HistoricalCounterExample(item.Winner, item.Latency, resolved[item.Pattern], resolved[item.Response]))
            .OrderByDescending(item => item.Response.Cursor.OccurredAt).ThenBy(item => item.Response.ReplayUrl, StringComparer.Ordinal)
            .Take(20).ToArray();
        return new("A response occurred after the pattern in a winning round. Other factors may explain the outcome.", examples);
    }
}
