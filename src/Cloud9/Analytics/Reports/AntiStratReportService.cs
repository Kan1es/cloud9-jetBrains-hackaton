using Cloud9.Analytics.Operator.Tracking;
using Cloud9.Analytics.Strategies.Features;
using Cloud9.Grid;
using Cloud9.Infrastructure.Evidence;

namespace Cloud9.Analytics.Reports;

internal sealed class AntiStratReportService(GridReplayReader replay, RoundFeatureExtractor extractor,
    OperatorWeaponTracker tracker, PatternEvidenceService evidence, IReportInsightRanker? ranker,
    IReportCounterRules? rules)
{
    public AntiStratReportService(GridReplayReader replay, RoundFeatureExtractor extractor,
        OperatorWeaponTracker tracker, PatternEvidenceService evidence)
        : this(replay, extractor, tracker, evidence, new DefaultReportInsightRanker(), new DefaultReportCounterRules())
    {
    }

    public async Task<AntiStratReport> BuildAsync(string seriesId, string teamId, string? map = null,
        CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(seriesId);
        ArgumentException.ThrowIfNullOrWhiteSpace(teamId);
        var rounds = new Dictionary<EvidenceRound, ReportRound>();
        var observations = new List<Observation>();
        if (replay.FindFeed(seriesId) is { } path)
        {
            await foreach (var features in extractor.ReadAsync(path, token))
            {
                var round = features.Round;
                if (round.SeriesId != seriesId)
                {
                    throw new InvalidDataException("The event file belongs to a different GRID series.");
                }
                if (round.SessionValid != true || round.Ended is null
                    || (map is not null && !string.Equals(map, round.Map, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var scope = new EvidenceRound(seriesId, round.Session, round.GameId, round.RoundId);
                var players = (features.AtLiveStart?.Players ?? []).Concat(features.AtStart?.Players ?? [])
                    .Concat(features.AtEnd?.Players ?? []).Where(player => player.TeamId is not null)
                    .GroupBy(player => player.PlayerId, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.First().TeamId!, StringComparer.Ordinal);
                var teamObserved = players.ContainsValue(teamId)
                    || (features.AtLiveStart?.Teams ?? []).Concat(features.AtStart?.Teams ?? [])
                        .Concat(features.AtEnd?.Teams ?? []).Any(team => team.TeamId == teamId);
                if (!teamObserved || !rounds.TryAdd(scope, new(round.Map?.ToLowerInvariant(), players)))
                {
                    continue;
                }

                foreach (var cast in features.Casts)
                {
                    if (cast.Event.AbilityId is { } ability && OnTeam(cast.Event.Caster, players, teamId))
                    {
                        observations.Add(new(ReportSection.Utility, ability, new(scope, cast.Event.Source.Id)));
                    }
                }
                if (features.FirstEnemyKill?.Event is { } opening && OnTeam(opening.Killer, players, teamId))
                {
                    observations.Add(new(ReportSection.Strategy, "first-enemy-kill", new(scope, opening.Source.Id)));
                }
                if (features.FirstPlant is { } plant && (plant.TeamId == teamId
                    || (plant.TeamId is null && plant.PlayerId is { } player && players.GetValueOrDefault(player) == teamId)))
                {
                    observations.Add(new(ReportSection.Strategy, "spike-plant", new(scope, plant.Source.Id)));
                }
            }

            if (rounds.Count > 0)
            {
                await foreach (var interval in tracker.ReadAsync(path, token))
                {
                    var scope = new EvidenceRound(interval.SeriesId, interval.Session, interval.GameId, interval.RoundId);
                    if (rounds.TryGetValue(scope, out var round) && round.Players.GetValueOrDefault(interval.PlayerId) == teamId)
                    {
                        observations.Add(new(ReportSection.Operator, "operator-possession", new(scope, interval.Start.Id)));
                    }
                }
            }
        }

        var resolved = await evidence.BuildAsync(rounds.Keys, observations.Select(observation => observation.Id), token);
        var indexed = resolved.Events.ToDictionary(item => item.Id);
        var verified = observations.Where(observation => indexed.ContainsKey(observation.Id)).Distinct().ToArray();
        var mapCounts = rounds.Values.ToLookup(round => round.Map);
        var insights = verified.GroupBy(item => (item.Section, item.Pattern, rounds[item.Id.Round].Map))
            .Select(group => new ReportInsight(group.Key.Section, group.Key.Pattern, group.Key.Map,
                group.Select(item => item.Id.Round).Distinct().Count(), mapCounts[group.Key.Map].Count(),
                [.. group.Select(item => indexed[item.Id]).OrderBy(item => item.Id.Round.Session)
                    .ThenBy(item => item.Cursor.SequenceNumber).ThenBy(item => item.Cursor.EventIndex)]))
            .Select(insight => (Insight: insight, Score: ranker?.Score(insight)))
            .OrderByDescending(entry => entry.Score is { } score && double.IsFinite(score) ? entry.Score : null)
            .ThenByDescending(entry => entry.Insight.Frequency).ThenByDescending(entry => entry.Insight.ObservedRounds)
            .ThenBy(entry => entry.Insight.Section).ThenBy(entry => entry.Insight.Map, StringComparer.Ordinal)
            .ThenBy(entry => entry.Insight.Pattern, StringComparer.Ordinal).Select(entry => entry.Insight).ToArray();
        var coverage = Enum.GetValues<ReportSection>().Select(section => new ReportCoverage(section, rounds.Count,
            verified.Where(item => item.Section == section).Select(item => item.Id.Round).Distinct().Count())).ToArray();
        var recommendations = insights.Length == 0 ? [] : rules?.Recommend(insights)
            .Where(item => !string.IsNullOrWhiteSpace(item.Text) && item.Evidence.Count > 0 && item.Evidence.All(indexed.ContainsKey))
            .ToArray() ?? [];
        return new(seriesId, teamId, map, coverage, insights, recommendations, ranker is not null, rules is not null);
    }

    private static bool OnTeam(GridEventPlayer? player, Dictionary<string, string> players, string teamId) =>
        player is not null && (player.TeamId ?? players.GetValueOrDefault(player.Id)) == teamId;

    private sealed record Observation(ReportSection Section, string Pattern, EvidenceEventId Id);
    private sealed record ReportRound(string? Map, Dictionary<string, string> Players);
}
