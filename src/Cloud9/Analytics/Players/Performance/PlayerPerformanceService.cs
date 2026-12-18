using Cloud9.Analytics.Strategies.Features;
using Cloud9.Grid;

namespace Cloud9.Analytics.Players.Performance;

internal sealed record PlayerPerformance(string PlayerId, PlayerPerformanceTotals Total, IReadOnlyList<PlayerPerformanceSplit> Splits);

internal sealed record PlayerPerformanceSplit(string? Map, string? Side, string? Agent, PlayerPerformanceTotals Total);

internal sealed record PlayerPerformanceTotals(int ObservedRounds, int Kills, int Deaths,
    int OpeningRounds, int OpeningKills, int OpeningDeaths, int RoundsWithKnownSurvival, int SurvivedRounds)
{
    public double? KillDeathRatio => Deaths == 0 ? null : (double)Kills / Deaths;
    public double? SurvivalRate => RoundsWithKnownSurvival == 0 ? null : (double)SurvivedRounds / RoundsWithKnownSurvival;
}

internal sealed class PlayerPerformanceService(RoundFeatureExtractor extractor)
{
    public Task<IReadOnlyList<PlayerPerformance>> AnalyzeAsync(string path, CancellationToken token = default) =>
        AnalyzeAsync(path, new(), token);

    public async Task<IReadOnlyList<PlayerPerformance>> AnalyzeAsync(string path, PlayerPerformanceFilter filter,
        CancellationToken token = default)
    {
        var players = new Dictionary<string, List<Contribution>>(StringComparer.Ordinal);
        await foreach (var features in extractor.ReadAsync(path, token))
        {
            var round = features.Round;
            if (filter.SeriesId is { } expected && round.SeriesId != expected)
            {
                throw new InvalidDataException("The event file belongs to a different GRID series.");
            }
            if (round.SessionValid != true || round.Ended is null
                || !Matches(filter.Map, round.Map))
            {
                continue;
            }

            var contributions = ReadRound(features);
            foreach (var contribution in contributions)
            {
                if ((filter.PlayerId is { } playerId && playerId != contribution.PlayerId)
                    || !Matches(filter.Side, contribution.Side) || !Matches(filter.Agent, contribution.Agent))
                {
                    continue;
                }
                if (!players.TryGetValue(contribution.PlayerId, out var rounds))
                {
                    players.Add(contribution.PlayerId, rounds = []);
                }
                rounds.Add(contribution);
            }
        }

        return [.. players.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry =>
            new PlayerPerformance(entry.Key, Sum(entry.Value),
                [.. entry.Value.GroupBy(round => (round.Map, round.Side, round.Agent))
                    .OrderBy(split => split.Key.Map, StringComparer.Ordinal)
                    .ThenBy(split => split.Key.Side, StringComparer.Ordinal)
                    .ThenBy(split => split.Key.Agent, StringComparer.Ordinal)
                    .Select(split => new PlayerPerformanceSplit(split.Key.Map, split.Key.Side, split.Key.Agent, Sum(split)))]))];
    }

    private static bool Matches(string? filter, string? value) =>
        filter is null || string.Equals(filter, value, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<Contribution> ReadRound(RoundFeatures features)
    {
        var start = Index(features.AtStart);
        var live = Index(features.AtLiveStart);
        var end = Index(features.AtEnd);
        var sides = (features.AtLiveStart?.Teams ?? []).Concat(features.AtStart?.Teams ?? [])
            .Concat(features.AtEnd?.Teams ?? []).Where(team => team.Side is not null)
            .ToLookup(team => team.TeamId, StringComparer.Ordinal);
        var kills = features.Kills.Select(kill => kill.Event)
            .Where(kill => kill.Type == "player-killed-player").ToArray();
        var participants = kills.SelectMany(kill => new[] { kill.Killer, kill.Victim })
            .OfType<GridEventPlayer>().ToLookup(player => player.Id, StringComparer.Ordinal);
        var ids = live.Keys.Concat(start.Keys).Concat(end.Keys).Concat(participants.Select(group => group.Key))
            .Distinct(StringComparer.Ordinal);
        var opening = features.FirstEnemyKill?.Event;
        var identifiableOpening = opening?.Killer is not null && opening.Victim is not null;
        foreach (var id in ids)
        {
            var before = start.GetValueOrDefault(id);
            var openingState = live.GetValueOrDefault(id);
            var finalState = end.GetValueOrDefault(id);
            var events = participants[id];
            var team = openingState?.TeamId ?? before?.TeamId ?? finalState?.TeamId ?? events.Select(player => player.TeamId).FirstOrDefault(value => value is not null);
            var agent = openingState?.Agent ?? before?.Agent ?? finalState?.Agent ?? events.Select(player => player.Agent).FirstOrDefault(value => value is not null);
            var side = team is null ? null : sides[team].FirstOrDefault()?.Side;
            yield return new(id, features.Round.Map, side, agent,
                kills.Count(kill => kill.Killer?.Id == id), kills.Count(kill => kill.Victim?.Id == id),
                identifiableOpening, identifiableOpening && opening!.Killer!.Id == id,
                identifiableOpening && opening!.Victim!.Id == id, finalState?.Alive);
        }
    }

    private static Dictionary<string, RoundPlayerFeatures> Index(RoundStateFeatures? state) =>
        (state?.Players ?? []).ToDictionary(player => player.PlayerId, StringComparer.Ordinal);

    private static PlayerPerformanceTotals Sum(IEnumerable<Contribution> rounds)
    {
        var totals = new PlayerPerformanceTotals(0, 0, 0, 0, 0, 0, 0, 0);
        foreach (var round in rounds)
        {
            totals = new(totals.ObservedRounds + 1, totals.Kills + round.Kills, totals.Deaths + round.Deaths,
                totals.OpeningRounds + (round.OpeningKnown ? 1 : 0), totals.OpeningKills + (round.OpeningKill ? 1 : 0),
                totals.OpeningDeaths + (round.OpeningDeath ? 1 : 0),
                totals.RoundsWithKnownSurvival + (round.Survived.HasValue ? 1 : 0),
                totals.SurvivedRounds + (round.Survived == true ? 1 : 0));
        }
        return totals;
    }

    private sealed record Contribution(string PlayerId, string? Map, string? Side, string? Agent, int Kills, int Deaths,
        bool OpeningKnown, bool OpeningKill, bool OpeningDeath, bool? Survived);
}

internal sealed record PlayerPerformanceFilter(string? SeriesId = null, string? Map = null,
    string? PlayerId = null, string? Side = null, string? Agent = null);
