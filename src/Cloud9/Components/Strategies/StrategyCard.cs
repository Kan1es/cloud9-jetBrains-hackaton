namespace Cloud9.Components.Strategies;

internal record StrategyExample(string Type, string ReplayUrl);

internal record StrategyCard(string StrategyId, int ObservedRounds, int EligibleRounds,
    int KnownOutcomes, int Wins, int TimingSamples, double? AverageTimingMs, StrategyExample[] Evidence)
{
    public string Frequency => EligibleRounds > 0 ? $"{(double)ObservedRounds / EligibleRounds:P0}" : "—";
    public string Results => KnownOutcomes > 0 ? $"{Wins} / {KnownOutcomes}" : "Unknown";
    public string Timing => AverageTimingMs.HasValue && TimingSamples > 0
        ? $"{AverageTimingMs / 1000:0.#} s ({TimingSamples} samples)" : "Unknown";

    private static StrategyExample Example(int round, int ms) => new($"Round {round}",
        $"tactical-replay?series=demo-20261110&session=1&game=ascent-1&round={round}&ms={ms}");

    public static readonly StrategyCard[] Demo =
    [
        new("Fast A", 5, 12, 5, 3, 5, 18000, [Example(1, 18000), Example(4, 17000)]),
        new("Split B", 3, 12, 2, 1, 2, 34000, [Example(2, 34000)]),
        new("Late execute", 2, 12, 0, 0, 2, 64000, [Example(6, 64000)])
    ];
}
