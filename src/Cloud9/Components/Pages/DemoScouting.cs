using Cloud9.Scouting;

namespace Cloud9.Components.Pages;

internal static class DemoScouting
{
    private static readonly OpponentScoutingReport Opponent = MockOpponentScoutingReport.Report;
    private static readonly ScoutingMatch[] OwnMatches = Opponent.Matches.Select((match, index) =>
        match with { Name = $"Meridian Core vs Rival {index + 1}", Date = match.Date.AddDays(-31) }).ToArray();

    private static readonly OpponentScoutingReport Own = Opponent with
    {
        Opponent = "Meridian Core",
        Side = "Our defense",
        Matches = OwnMatches,
        Findings =
        [
            Opponent.Findings[0] with
            {
                Frequency = new(25, 50),
                Observation = "We use B Main utility within 15 seconds in half our reviewed rounds.",
                SuggestedResponse = "Vary the timing and hold the second charge for contact.",
                Evidence = [new(OwnMatches[0], 2, TimeSpan.FromSeconds(9), "Meridian Core used B Main utility.", "b-cast-molly")]
            },
            Opponent.Findings[1] with
            {
                Frequency = new(8, 26),
                Observation = "Our opening Operator holds repeatedly expose Mid.",
                SuggestedResponse = "Alternate the initial sightline and arrange a retreat flash.",
                Evidence = [new(OwnMatches[1], 6, TimeSpan.FromSeconds(16), "Meridian Core held Mid with the Operator.", "mid-hold")]
            }
        ]
    };

    public static OpponentScoutingReport Get(bool self) => self ? Own : Opponent;
}
