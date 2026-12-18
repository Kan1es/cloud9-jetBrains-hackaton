using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Strategies.Zones;

namespace Cloud9.Analytics.Strategies.Drift;

internal sealed record StrategyDrift(string? Map, string? Side, int BaselineRounds, int ComparisonRounds,
    int BaselineClassified, int ComparisonClassified, IReadOnlyList<string> Warnings, IReadOnlyList<StrategyFrequencyChange> Patterns);
internal sealed record StrategyFrequencyChange(string StrategyId, int? BaselineCount, int? ComparisonCount,
    double? BaselineFrequency, double? ComparisonFrequency, double? Difference);

internal sealed class StrategyDriftService(StrategyAggregationService aggregation, ZoneMappingService zones)
{
    private const int MinimumSample = 5;

    public async Task<IReadOnlyList<StrategyDrift>> CompareAsync(string baselineSeriesId, string comparisonSeriesId,
        string teamId, CancellationToken token)
    {
        var baseline = await aggregation.AnalyzeAsync(baselineSeriesId, teamId, zones, ObservedStrategyClassifier.Classify, token);
        var comparison = await aggregation.AnalyzeAsync(comparisonSeriesId, teamId, zones, ObservedStrategyClassifier.Classify, token);
        return CompareSamples(baseline, comparison);
    }

    internal static IReadOnlyList<StrategyDrift> CompareSamples(IReadOnlyList<StrategySample> baseline,
        IReadOnlyList<StrategySample> comparison)
    {
        var first = baseline.ToDictionary(sample => (sample.Map, sample.Side));
        var second = comparison.ToDictionary(sample => (sample.Map, sample.Side));
        return [.. first.Keys.Union(second.Keys).OrderBy(key => key.Map, StringComparer.Ordinal)
            .ThenBy(key => key.Side, StringComparer.Ordinal).Select(key =>
        {
            var before = first.GetValueOrDefault(key);
            var after = second.GetValueOrDefault(key);
            var warnings = new List<string>();
            var comparable = before is not null && after is not null && key.Map is not null && key.Side is not null;
            if (!comparable) warnings.Add("incomparable-samples");
            else if (before!.EligibleRounds < MinimumSample || after!.EligibleRounds < MinimumSample) warnings.Add("small-sample");
            if (before?.ClassifiedRounds < before?.EligibleRounds || after?.ClassifiedRounds < after?.EligibleRounds)
                warnings.Add("unclassified-rounds");
            var beforePatterns = Patterns(before);
            var afterPatterns = Patterns(after);
            var changes = beforePatterns.Keys.Union(afterPatterns.Keys).Order(StringComparer.Ordinal).Select(id =>
            {
                var previous = Frequency(before, beforePatterns, id);
                var current = Frequency(after, afterPatterns, id);
                return new StrategyFrequencyChange(id,
                    before is null ? null : beforePatterns.GetValueOrDefault(id),
                    after is null ? null : afterPatterns.GetValueOrDefault(id), previous, current,
                    comparable ? current - previous : null);
            }).ToArray();
            return new StrategyDrift(key.Map, key.Side, before?.EligibleRounds ?? 0, after?.EligibleRounds ?? 0,
                before?.ClassifiedRounds ?? 0, after?.ClassifiedRounds ?? 0, warnings, changes);
        })];
    }

    private static Dictionary<string, int> Patterns(StrategySample? sample) =>
        sample?.Strategies.ToDictionary(item => item.StrategyId, item => item.ObservedRounds, StringComparer.Ordinal)
            ?? new(StringComparer.Ordinal);

    private static double? Frequency(StrategySample? sample, Dictionary<string, int> patterns, string id) =>
        sample is { EligibleRounds: > 0 } ? (double)patterns.GetValueOrDefault(id) / sample.EligibleRounds : null;
}
