using Cloud9.Components.Maps;

namespace Cloud9.Components.SetupLibrary;

internal sealed record SetupCast(int Round, int Seconds, string Agent, string Ability, string Zone,
    double X, double Y)
{
    public TacticalMapPosition Position => ValorantMapCatalog.Ascent.WorldToNormalized(X, Y);
}

internal sealed record SetupPattern(string Side, int EligibleRounds, SetupCast[] Casts)
{
    public SetupCast First => Casts[0];
    public int RoundCount => Casts.Select(cast => cast.Round).Distinct().Count();
    public double MedianSeconds
    {
        get
        {
            var times = Casts.Select(cast => cast.Seconds).Order().ToArray();
            return (times[(times.Length - 1) / 2] + times[times.Length / 2]) / 2d;
        }
    }
}

internal static class DemoSetups
{
    // One Ascent game with a fixed lineup and complete coverage, including rounds without casts.
    private static readonly (string Side, int[] Rounds)[] Coverage =
    [
        ("Defense", Enumerable.Range(1, 12).ToArray()),
        ("Attack", Enumerable.Range(13, 10).ToArray())
    ];

    private static readonly SetupCast[] Casts =
    [
        new(1, 8, "Killjoy", "Nanoswarm", "B Main", -1820, -5820),
        new(1, 13, "Killjoy", "Nanoswarm", "B Main", -2070, -5970),
        new(3, 10, "Killjoy", "Nanoswarm", "B Main", -1960, -5690),
        new(5, 6, "Killjoy", "Nanoswarm", "B Main", -1700, -5620),
        new(8, 9, "Killjoy", "Nanoswarm", "B Main", -2140, -5750),
        new(11, 12, "Killjoy", "Nanoswarm", "B Main", -1850, -5990),
        new(2, 15, "Omen", "Dark Cover", "Market", 1090, -7290),
        new(4, 17, "Omen", "Dark Cover", "Market", 1310, -7450),
        new(8, 11, "Omen", "Dark Cover", "Market", 890, -7380),
        new(10, 14, "Omen", "Dark Cover", "Market", 1110, -7610),
        new(13, 3, "Sova", "Recon Bolt", "A Main", 5260, -4600),
        new(15, 5, "Sova", "Recon Bolt", "A Main", 5420, -4730),
        new(17, 4, "Sova", "Recon Bolt", "A Main", 5110, -4810),
        new(19, 8, "Sova", "Recon Bolt", "A Main", 5520, -4530),
        new(22, 6, "Sova", "Recon Bolt", "A Main", 5330, -4920),
        new(14, 25, "Omen", "Dark Cover", "Catwalk", 2330, -4020),
        new(16, 29, "Omen", "Dark Cover", "Catwalk", 2160, -4150),
        new(21, 21, "Omen", "Dark Cover", "Catwalk", 2470, -4290)
    ];

    public static readonly SetupPattern[] Patterns = Coverage.SelectMany(scope => Casts
        .Where(cast => scope.Rounds.Contains(cast.Round))
        .GroupBy(cast => (cast.Agent, cast.Ability, cast.Zone))
        .Select(group => new SetupPattern(scope.Side, scope.Rounds.Length, group.ToArray())))
        .Where(pattern => pattern.RoundCount >= 2)
        .OrderByDescending(pattern => pattern.Casts.Length)
        .ToArray();
}
