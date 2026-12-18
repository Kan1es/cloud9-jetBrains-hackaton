namespace Cloud9.Analytics.Classification;

internal enum Pattern { Unknown, FastA, FastB, LateExecute, Split }
internal record Approach(string Player, string Lane, long TimeMs);
internal record RoundFeature(string? Site, long? AttackPlantMs, IReadOnlyList<Approach> Approaches);

internal static class StrategyRules
{
    // Inputs describe the planting team only. A split needs simultaneous distinct lanes and players.
    public static Pattern Classify(RoundFeature feature)
    {
        if (feature.AttackPlantMs is not long plant || plant < 0) return Pattern.Unknown;
        if (feature.Site is "A" or "B")
        {
            var main = feature.Site == "A" ? "a-main" : "b-main";
            var alternate = feature.Site == "A" ? "a-short" : "b-market";
            var recent = feature.Approaches.Where(a => !string.IsNullOrWhiteSpace(a.Player)
                    && a.TimeMs >= 0 && plant - a.TimeMs is >= 0 and <= 10000)
                .OrderByDescending(a => a.TimeMs).DistinctBy(a => a.Player).ToArray();
            if (recent.Any(a => a.Lane == main && recent.Any(b =>
                b.Lane == alternate && Math.Abs(a.TimeMs - b.TimeMs) <= 4000))) return Pattern.Split;
            if (plant <= 25000) return feature.Site == "A" ? Pattern.FastA : Pattern.FastB;
        }
        return plant >= 55000 ? Pattern.LateExecute : Pattern.Unknown;
    }
}
