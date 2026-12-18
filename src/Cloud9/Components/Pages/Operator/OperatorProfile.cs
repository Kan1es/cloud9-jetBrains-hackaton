namespace Cloud9.Components.Pages.Operator;

// Page-local projection of GET /api/operator/{seriesId}/profile.
internal sealed record ProfileResponse(string PlayerId, OperatorProfile? Profile);

internal sealed record EconomyMetric(int SampleCount, double? Average);

internal sealed record OperatorProfile(
    int ObservedRounds, int RoundsWithPossession, int RoundsWithInventorySnapshot,
    int OpeningSampleRounds, int OpeningKills, int OpeningDeaths,
    int OpeningKillsWhileHolding, int OpeningDeathsWhileHolding,
    int ConfirmedKills, int ConfirmedDeaths, int KillsWithKnownWeapon, int DeathsWithKnownWeapon,
    EconomyMetric BuyEndMoney, EconomyMetric BuyEndLoadout, EconomyMetric BuyEndNetWorth);

internal static class DemoProfiles
{
    public static readonly string[] Players = ["Kestrel", "Echo", "Vale"];
    public static readonly string[] Maps = ["Ascent", "Haven", "Pearl"];

    public static ProfileResponse Get(string player, string map) => new(player, (player, map) switch
    {
        ("Kestrel", "Ascent") => new(24, 9, 22, 23, 6, 3, 4, 1, 11, 2, 19, 13,
            new(22, 1360), new(22, 4110), new(22, 5470)),
        ("Kestrel", "Haven") => new(19, 5, 17, 18, 3, 4, 2, 1, 6, 1, 14, 12,
            new(17, 900), new(17, 3800), new(17, 4700)),
        ("Echo", "Ascent") => new(24, 3, 21, 22, 2, 3, 1, 0, 3, 4, 13, 16,
            new(21, 780), new(21, 3600), new(21, 4380)),
        ("Echo", "Pearl") => new(21, 8, 20, 21, 5, 2, 3, 1, 9, 2, 16, 11,
            new(20, 1240), new(20, 4100), new(20, 5340)),
        ("Vale", "Ascent") => new(24, 0, 24, 24, 2, 5, 0, 0, 0, 3, 14, 15,
            new(0, null), new(0, null), new(0, null)),
        ("Vale", "Haven") => new(19, 4, 18, 18, 4, 3, 1, 1, 5, 1, 15, 11,
            new(18, 1110), new(18, 3650), new(18, 4760)),
        _ => null
    });
}
