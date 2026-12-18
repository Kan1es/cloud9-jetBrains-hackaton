using Cloud9.Grid;

namespace Cloud9.Analytics.Operator.Statistics;

internal sealed record OperatorEconomy(double? Money, double? LoadoutValue, double? NetWorth);

internal sealed record OperatorEconomyMetric(int SampleCount, double? Average)
{
    public static OperatorEconomyMetric Summarize(IEnumerable<double?> values)
    {
        var known = values.OfType<double>().ToArray();
        return new(known.Length, known.Length == 0 ? null : known.Average());
    }
}

internal sealed record OperatorRoundStatistics(
    string SeriesId, int Session, string GameId, string RoundId, string? Map,
    bool ObservedPossession, bool HasInventorySnapshot,
    bool? OpeningKill, bool? OpeningDeath, bool? OpeningKillWhileHolding, bool? OpeningDeathWhileHolding,
    OperatorEconomy? BuyEndEconomy);

internal sealed record OperatorWeaponEvent(string SeriesId, int Session, string GameId, string RoundId, GridKill Kill);

internal sealed record OperatorPlayerStatistics(string PlayerId, IReadOnlyList<OperatorRoundStatistics> Rounds,
    IReadOnlyList<OperatorWeaponEvent> ConfirmedKills, IReadOnlyList<OperatorWeaponEvent> ConfirmedDeaths,
    int EnemyKills, int EnemyDeaths, int KillsWithKnownWeapon, int DeathsWithKnownWeapon)
{
    public int ObservedRounds => Rounds.Count;
    public int RoundsWithPossession => Rounds.Count(round => round.ObservedPossession);
    public int RoundsWithInventorySnapshot => Rounds.Count(round => round.HasInventorySnapshot);
    public int OpeningSampleRounds => Rounds.Count(round => round.OpeningKill.HasValue);
    public int OpeningKills => Rounds.Count(round => round.OpeningKill == true);
    public int OpeningDeaths => Rounds.Count(round => round.OpeningDeath == true);
    public int OpeningKillsWhileHolding => Rounds.Count(round => round.OpeningKillWhileHolding == true);
    public int OpeningDeathsWhileHolding => Rounds.Count(round => round.OpeningDeathWhileHolding == true);
    public OperatorEconomyMetric BuyEndMoney => OperatorEconomyMetric.Summarize(Rounds.Select(round => round.BuyEndEconomy?.Money));
    public OperatorEconomyMetric BuyEndLoadout => OperatorEconomyMetric.Summarize(Rounds.Select(round => round.BuyEndEconomy?.LoadoutValue));
    public OperatorEconomyMetric BuyEndNetWorth => OperatorEconomyMetric.Summarize(Rounds.Select(round => round.BuyEndEconomy?.NetWorth));
}
