namespace Cloud9.Analytics.Reports;

internal sealed class DefaultReportCounterRules : IReportCounterRules
{
    public IEnumerable<ReportRecommendation> Recommend(IReadOnlyList<ReportInsight> rankedInsights)
    {
        foreach (var insight in rankedInsights)
        {
            if (insight.Map is null || insight.EligibleRounds < 3
                || insight.ObservedRounds < 2 || insight.Frequency < 0.4)
            {
                continue;
            }

            var text = insight.Section switch
            {
                ReportSection.Utility => $"Review the repeated {insight.Pattern} casts on {insight.Map} and practice a response to the observed use.",
                ReportSection.Operator => $"Review the Operator possession examples on {insight.Map} before choosing routes and utility.",
                _ => null
            };
            if (text is null)
            {
                continue;
            }

            var examples = insight.Evidence.Select(item => item.Id).DistinctBy(id => id.Round).Take(3).ToArray();
            if (examples.Length >= 2)
            {
                yield return new(text, examples);
            }
        }
    }
}
