using Cloud9.Infrastructure.Evidence;

namespace Cloud9.Analytics.Reports;

internal enum ReportSection { Utility, Operator, Strategy }

internal sealed record ReportInsight(ReportSection Section, string Pattern, string? Map,
    int ObservedRounds, int EligibleRounds, IReadOnlyList<PatternEvidenceEvent> Evidence)
{
    public double Frequency => (double)ObservedRounds / EligibleRounds;
}

internal sealed record ReportCoverage(ReportSection Section, int EligibleRounds, int RoundsWithEvidence);

internal sealed record ReportRecommendation(string Text, IReadOnlyList<EvidenceEventId> Evidence);

internal sealed record AntiStratReport(string SeriesId, string TeamId, string? Map, IReadOnlyList<ReportCoverage> Coverage,
    IReadOnlyList<ReportInsight> Insights, IReadOnlyList<ReportRecommendation> Recommendations,
    bool UsesRankingEngine, bool UsesRulesEngine);

internal interface IReportInsightRanker
{
    double? Score(ReportInsight insight);
}

internal interface IReportCounterRules
{
    IEnumerable<ReportRecommendation> Recommend(IReadOnlyList<ReportInsight> rankedInsights);
}
