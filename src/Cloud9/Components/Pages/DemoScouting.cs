using Cloud9.Scouting;

namespace Cloud9.Components.Pages;

internal static class DemoScouting
{
    private static readonly OpponentScoutingReport Opponent = MockOpponentScoutingReport.Report;
    private static readonly OpponentScoutingReport Own = Opponent with
    {
        Opponent = "Meridian Core",
        Side = "Our defense",
        Findings =
        [
            Opponent.Findings[0] with
            {
                Frequency = new(25, 50),
                Observation = "We use B Main utility within 15 seconds in half our reviewed rounds.",
                SuggestedResponse = "Vary the timing and hold the second charge for contact.",
                Evidence = [Opponent.Findings[0].Evidence[0]]
            },
            Opponent.Findings[1] with
            {
                Frequency = new(8, 26),
                Observation = "Our opening Operator holds repeatedly expose Mid.",
                SuggestedResponse = "Alternate the initial sightline and arrange a retreat flash.",
                Evidence = [Opponent.Findings[1].Evidence[0]]
            }
        ]
    };

    public static OpponentScoutingReport Get(bool self) => self ? Own : Opponent;
}
