namespace Cloud9.Analytics.Reports;

internal sealed class DefaultReportInsightRanker : IReportInsightRanker
{
    public double? Score(ReportInsight insight)
    {
        if (insight.EligibleRounds < 3 || insight.Evidence.Count == 0)
        {
            return null;
        }

        var significance = insight.Section switch
        {
            ReportSection.Operator => 1.15,
            ReportSection.Strategy => 1.10,
            _ => 1.0
        };
        // Shrink the verified frequency toward zero when there are few eligible rounds.
        return significance * insight.ObservedRounds / (insight.EligibleRounds + 3.0);
    }
}
