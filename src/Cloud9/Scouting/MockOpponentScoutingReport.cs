namespace Cloud9.Scouting;

internal static class MockOpponentScoutingReport
{
    private static readonly ScoutingMatch MeridianMatch = new("Northwind Five vs Meridian Core", new DateOnly(2026, 11, 10), 11, 12);
    private static readonly ScoutingMatch HarborMatch = new("Northwind Five vs Harbor Array", new DateOnly(2026, 11, 14), 10, 12);
    private static readonly ScoutingMatch VectorMatch = new("Northwind Five vs Vector Union", new DateOnly(2026, 11, 18), 9, 12);
    private static readonly ScoutingMatch SummitMatch = new("Northwind Five vs Summit Relay", new DateOnly(2026, 11, 23), 10, 12);
    private static readonly ScoutingMatch DawnMatch = new("Northwind Five vs Dawn Collective", new DateOnly(2026, 11, 29), 10, 12);

    public static OpponentScoutingReport Report { get; } = new(
        Opponent: "Northwind Five",
        Map: "Ascent",
        Side: "Opponent defense",
        Matches: [MeridianMatch, HarborMatch, VectorMatch, SummitMatch, DawnMatch],
        Findings:
        [
            new(
                Title: "Early B Main utility",
                Priority: ScoutingPriority.High,
                Frequency: new RoundSample(39, 50),
                Confidence: ScoutingConfidence.High,
                ConfidenceReason: "The opening utility event log is available for all 50 eligible rounds.",
                Observation: "Northwind Five repeatedly cast defensive utility around B Main in the first 15 seconds. The logs show the cast location and time. The final placement is estimated where it was not recorded.",
                SuggestedResponse: "Show light presence at B Main and wait for the first defensive cast. Clear the setup with utility before committing players through the choke.",
                Evidence:
                [
                    new(MeridianMatch, 3, TimeSpan.FromSeconds(8), "B Main utility cast recorded.", "b-cast-molly"),
                    new(VectorMatch, 8, TimeSpan.FromSeconds(11), "B Main utility cast recorded.", "b-place-smoke"),
                    new(DawnMatch, 10, TimeSpan.FromSeconds(13), "Second defensive cast recorded before the attackers committed.", "b-followup")
                ],
                PrimaryMapEventId: "b-place-molly"),
            new(
                Title: "Early Operator hold toward Mid",
                Priority: ScoutingPriority.Medium,
                Frequency: new RoundSample(11, 26),
                Confidence: ScoutingConfidence.Medium,
                ConfidenceReason: "Only 26 rounds contain usable opening position samples and active weapon records.",
                Observation: "The defender was recorded with the Operator active on a Mid sightline within 20 seconds. The count excludes rounds where only weapon ownership was known.",
                SuggestedResponse: "Contest Mid with a smoke or flash and a player ready to trade. Keep the opener flexible until the sightline is confirmed.",
                Evidence:
                [
                    new(HarborMatch, 5, TimeSpan.FromSeconds(14), "Active Operator recorded at Mid.", "mid-hold"),
                    new(SummitMatch, 9, TimeSpan.FromSeconds(18), "Active Operator recorded on the Mid sightline.", "mid-reposition")
                ],
                PrimaryMapEventId: "mid-hold"),
            new(
                Title: "Possible A-to-B rotation after early B pressure",
                Priority: ScoutingPriority.Medium,
                Frequency: new RoundSample(13, 20),
                Confidence: ScoutingConfidence.Low,
                ConfidenceReason: "The rotation is inferred from sampled positions. Gaps leave the route and exact departure time uncertain.",
                Observation: "After an early B-side pressure event, an A-side defender was later sampled closer to B in 13 of the 20 rounds with usable positions before and after the event.",
                SuggestedResponse: "Keep one player gathering A-side information while applying B pressure. Review the later position samples before committing to a rotation call.",
                Evidence:
                [
                    new(VectorMatch, 4, TimeSpan.FromSeconds(28), "Later position sample traces defender rotation through Spawn toward B.", "a-to-b-rot-end"),
                    new(DawnMatch, 7, TimeSpan.FromSeconds(32), "Position change toward B inferred from two samples.")
                ],
                PrimaryMapEventId: "a-to-b-rot-end")
        ]);
}
