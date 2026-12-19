namespace Cloud9.Analytics.AntiStrat;

internal enum Threat { Utility, Operator }
internal sealed record Counter(Threat Threat, string Response, string Limitation, IReadOnlyList<string> Evidence);

internal static class CounterRules
{
    public static Counter? Suggest(Threat threat, Insight insight, IEnumerable<string> evidence)
    {
        if (insight.Score is not > 0 || insight.Occurrences < 2 || insight.Frequency < .4) return null;
        var links = evidence.Where(link => !string.IsNullOrWhiteSpace(link)).Distinct().ToArray();
        if (links.Length == 0) return null;
        return threat switch
        {
            Threat.Utility => new(threat, "Bait the first cast before committing through the choke.",
                "Cast evidence alone cannot establish the landing point.", links),
            Threat.Operator => new(threat, "Smoke the sightline and flash before crossing.",
                "A player can hold the Operator without firing it.", links),
            _ => null
        };
    }
}
