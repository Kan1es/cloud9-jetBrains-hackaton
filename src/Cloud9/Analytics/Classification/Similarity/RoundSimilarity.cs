namespace Cloud9.Analytics.Classification;

internal record SimilarRound(string Id, double Score, int ComparedFeatures);

internal static class RoundSimilarity
{
    // One categorical site, one normalized plant clock and one set of observed approach lanes.
    // Missing candidate features earn no similarity credit. Missing query features are omitted.
    public static IEnumerable<SimilarRound> Search(string queryId, RoundFeature query,
        IReadOnlyDictionary<string, RoundFeature> rounds)
    {
        var lanes = Lanes(query);
        var available = (query.Site is "A" or "B" ? 1 : 0) + (query.AttackPlantMs >= 0 ? 1 : 0)
            + (lanes.Count > 0 ? 1 : 0);
        if (available == 0) return [];

        var results = new List<SimilarRound>();
        foreach (var (id, candidate) in rounds)
        {
            if (id == queryId) continue;
            var compared = 0;
            double score = 0;
            if (query.Site is "A" or "B" && candidate.Site is "A" or "B")
            {
                compared++;
                if (query.Site == candidate.Site) score++;
            }
            if (query.AttackPlantMs is >= 0 && candidate.AttackPlantMs is >= 0)
            {
                compared++;
                score += Math.Max(0, 1 - Math.Abs(query.AttackPlantMs.Value - candidate.AttackPlantMs.Value) / 100000d);
            }
            var other = Lanes(candidate);
            if (lanes.Count > 0 && other.Count > 0)
            {
                compared++;
                score += (double)lanes.Intersect(other).Count() / lanes.Union(other).Count();
            }
            if (compared > 0) results.Add(new(id, score / available, compared));
        }
        return results.OrderByDescending(item => item.Score).ThenByDescending(item => item.ComparedFeatures)
            .ThenBy(item => item.Id, StringComparer.Ordinal);
    }

    private static HashSet<string> Lanes(RoundFeature feature) => feature.Approaches
        .Select(item => item.Lane).Where(lane => !string.IsNullOrWhiteSpace(lane)).ToHashSet();
}
