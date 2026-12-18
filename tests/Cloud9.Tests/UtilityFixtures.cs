using Cloud9.Ingestion.Abilities;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

internal static class UtilityFixtures
{
    public static UtilitySeries Series() => new("42",
        [
            new("42", 1, "g", "r1", 1, "ascent", At(1), At(4), At(10), "a"),
            new("42", 1, "g", "r2", 2, "ascent", At(11), At(14), At(20), "a")
        ],
        [
            new("42", 1, "g", "r1", "p", "Player", "a", "attacker", "sova"),
            new("42", 1, "g", "r2", "p", "Player", "a", "attacker", "sova")
        ],
        [Cast("cast-1", -500), Cast("cast-2", 500)]);

    private static UtilityCast Cast(string id, int time) => new(id, "42", 1, "g", "r1", 1, "ascent", "a", "p",
        "Player", "sova", "attacker", "shock-bolt", "Shock Bolt", null, 1, At(4).AddMilliseconds(time), time,
        time < 0, "ok", "interpolated", true, new(1, 2, 3), new(1, 0, 0), id, 4, 0, null);
}
