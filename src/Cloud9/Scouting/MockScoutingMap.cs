using Cloud9.Components.Maps;

namespace Cloud9.Scouting;

internal static class MockScoutingMap
{
    public static ValorantMapDefinition Map => ValorantMapCatalog.Ascent;

    public static IReadOnlyList<TacticalMapLayer> Layers { get; } =
    [
        new("utility", "Utility",
        [
            new("b-cast", "B Main cast", "Round 3 · 0:08", "Recorded cast origin in the demonstration round.", Map.WorldToNormalized(-2280, -6850)),
            new("b-placement", "B Main placement", "Round 3 · 0:08", "Estimated endpoint for the same cast.", Map.WorldToNormalized(-1984, -5841, isEstimated: true)),
            new("b-followup", "Follow-up cast", "Round 10 · 0:13", "The demonstration log includes the cast and its time. Position is unavailable.", null)
        ]),
        new("operator", "Operator",
        [
            new("mid-hold", "Mid Operator hold", "Round 5 · 0:14", "Position sampled while the Operator was active.", Map.WorldToNormalized(1122, -6200)),
            new("mid-reposition", "Mid reposition", "Round 9 · 0:18", "Estimated position between two movement samples.", Map.WorldToNormalized(1450, -7260, isEstimated: true))
        ]),
        new("opening", "Opening duels",
        [
            new("a-opening", "A-side opening duel", "Round 4 · 0:21", "Recorded position of the opening elimination in the demonstration round.", Map.WorldToNormalized(5322, -4710))
        ])
    ];
}
