namespace Cloud9.Analytics.AntiStrat;

internal sealed record Insight(string Id, int Occurrences, int Eligible, double Quality, double Impact)
{
    public double Frequency => Eligible > 0 ? (double)Occurrences / Eligible : 0;

    // Require three opportunities and 50% reliable evidence. Support saturates at 20 rounds.
    public double? Score => Eligible >= 3 && Occurrences > 0 && Occurrences <= Eligible
        && Quality is >= .5 and <= 1 && Impact is >= 0 and <= 1
        ? Frequency * Quality * Impact * Math.Min(1, Eligible / 20d)
        : null;

    public static IEnumerable<Insight> Rank(IEnumerable<Insight> items) =>
        items.Where(item => item.Score.HasValue).OrderByDescending(item => item.Score)
            .ThenBy(item => item.Id, StringComparer.Ordinal);
}
