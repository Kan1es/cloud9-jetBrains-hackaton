using System.Globalization;

namespace Cloud9.Scouting;

internal sealed record OpponentScoutingReport(
    string Opponent,
    string Map,
    string Side,
    IReadOnlyList<ScoutingMatch> Matches,
    IReadOnlyList<ScoutingFinding> Findings)
{
    public DateOnly PeriodStart => Matches.Min(match => match.Date);

    public DateOnly PeriodEnd => Matches.Max(match => match.Date);

    public RoundSample Coverage => new(Matches.Sum(match => match.RoundsReviewed), Matches.Sum(match => match.RoundsInScope));

    public int HighPriorityCount => Findings.Count(finding => finding.Priority == ScoutingPriority.High);
}

internal sealed record ScoutingMatch(string Name, DateOnly Date, int RoundsReviewed, int RoundsInScope);

internal sealed record ScoutingFinding(
    string Title,
    ScoutingPriority Priority,
    RoundSample Frequency,
    ScoutingConfidence Confidence,
    string ConfidenceReason,
    string Observation,
    string SuggestedResponse,
    IReadOnlyList<ScoutingEvidence> Evidence,
    string? PrimaryMapEventId = null);

internal sealed record ScoutingEvidence(
    ScoutingMatch Match,
    int Round,
    TimeSpan Elapsed,
    string Note,
    string? MapEventId = null);

internal readonly record struct RoundSample(int Count, int Total)
{
    public string Percentage => Total == 0
        ? "—"
        : string.Create(CultureInfo.InvariantCulture, $"{100m * Count / Total:0}%");
}

internal enum ScoutingPriority
{
    High,
    Medium
}

internal enum ScoutingConfidence
{
    High,
    Medium,
    Low
}
