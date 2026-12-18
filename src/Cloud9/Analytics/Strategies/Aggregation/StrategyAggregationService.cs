using Cloud9.Analytics.Strategies.Features;
using Cloud9.Analytics.Strategies.Zones;
using Cloud9.Grid;
using Cloud9.Infrastructure.Evidence;

namespace Cloud9.Analytics.Strategies.Aggregation;

internal sealed record StrategyRoundContext(RoundFeatures Features, string TeamId, string? Side, string? PlantZone);
internal sealed record StrategyObservation(string StrategyId, long? TimingMs, IReadOnlyList<string> EvidenceEventIds);

internal sealed record StrategySample(string? Map, string? Side, int EligibleRounds, int ClassifiedRounds,
    IReadOnlyList<StrategyAggregate> Strategies)
{
    public int UnknownRounds => EligibleRounds - ClassifiedRounds;
}

internal sealed record StrategyAggregate(string StrategyId, int ObservedRounds, int EligibleRounds,
    int KnownOutcomes, int Wins, int TimingSamples, double? AverageTimingMs,
    IReadOnlyList<EvidenceRound> Rounds, IReadOnlyList<PatternEvidenceEvent> Evidence)
{
    public double Frequency => (double)ObservedRounds / EligibleRounds;
    public double? WinRate => KnownOutcomes == 0 ? null : (double)Wins / KnownOutcomes;
}

internal sealed class StrategyAggregationService(GridReplayReader replay, RoundFeatureExtractor extractor,
    PatternEvidenceService evidence)
{
    public async Task<IReadOnlyList<StrategySample>> AnalyzeAsync(string seriesId, string teamId,
        ZoneMappingService zones, Func<StrategyRoundContext, StrategyObservation?> classify,
        CancellationToken token = default, bool includeStrategyPositions = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(seriesId);
        ArgumentException.ThrowIfNullOrWhiteSpace(teamId);
        ArgumentNullException.ThrowIfNull(classify);
        if (replay.FindFeed(seriesId) is not { } path)
        {
            return [];
        }

        var rounds = new Dictionary<EvidenceRound, ClassifiedRound>();
        await foreach (var features in extractor.ReadAsync(path, token, includeStrategyPositions))
        {
            var round = features.Round;
            if (round.SeriesId != seriesId)
            {
                throw new InvalidDataException("The event file belongs to a different GRID series.");
            }
            if (round.SessionValid != true || round.Ended is null)
            {
                continue;
            }

            var snapshots = new[] { features.AtLiveStart, features.AtStart, features.AtEnd }.OfType<RoundStateFeatures>().ToArray();
            var teams = snapshots.SelectMany(snapshot => snapshot.Teams).Where(team => team.TeamId == teamId).ToArray();
            if (teams.Length == 0 && !snapshots.SelectMany(snapshot => snapshot.Players).Any(player => player.TeamId == teamId))
            {
                continue;
            }

            var id = new EvidenceRound(seriesId, round.Session, round.GameId, round.RoundId);
            if (rounds.ContainsKey(id))
            {
                continue;
            }
            var side = teams.Select(team => team.Side).FirstOrDefault(value => value is not null)?.ToLowerInvariant();
            var plantZone = zones.FindZone(round.Map, features.FirstPlant?.Position);
            var observation = classify(new(features, teamId, side, plantZone));
            rounds.Add(id, new(id, round.Map?.ToLowerInvariant(), side, round.WinnerTeamId, observation));
        }

        var evidenceById = (await evidence.BuildAsync(rounds.Keys, rounds.Values.SelectMany(EvidenceIds), token))
            .Events.ToDictionary(item => item.Id);
        return [.. rounds.Values.GroupBy(round => (round.Map, round.Side))
            .OrderBy(sample => sample.Key.Map, StringComparer.Ordinal).ThenBy(sample => sample.Key.Side, StringComparer.Ordinal)
            .Select(sample =>
            {
                var eligible = sample.Count();
                var classified = sample.Where(round => !string.IsNullOrWhiteSpace(round.Observation?.StrategyId)).ToArray();
                var strategies = classified.GroupBy(round => round.Observation!.StrategyId, StringComparer.Ordinal)
                    .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => Aggregate(group, teamId, eligible, evidenceById)).ToArray();
                return new StrategySample(sample.Key.Map, sample.Key.Side, eligible, classified.Length, strategies);
            })];
    }

    private static StrategyAggregate Aggregate(IGrouping<string, ClassifiedRound> group, string teamId, int eligible,
        IReadOnlyDictionary<EvidenceEventId, PatternEvidenceEvent> evidenceById)
    {
        var timings = group.Select(round => round.Observation!.TimingMs).OfType<long>().ToArray();
        var verified = group.SelectMany(EvidenceIds).Distinct().Where(evidenceById.ContainsKey)
            .Select(id => evidenceById[id]).ToArray();
        return new(group.Key, group.Count(), eligible, group.Count(round => round.WinnerTeamId is not null),
            group.Count(round => round.WinnerTeamId == teamId), timings.Length,
            timings.Length == 0 ? null : timings.Average(), [.. group.Select(round => round.Id)], verified);
    }

    private static IEnumerable<EvidenceEventId> EvidenceIds(ClassifiedRound round) =>
        round.Observation is { } observation && !string.IsNullOrWhiteSpace(observation.StrategyId)
            ? observation.EvidenceEventIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => new EvidenceEventId(round.Id, id))
            : [];

    private sealed record ClassifiedRound(EvidenceRound Id, string? Map, string? Side, string? WinnerTeamId,
        StrategyObservation? Observation);
}
