using Cloud9.Components.Maps;

namespace Cloud9.Scouting;

internal static class MockScoutingMap
{
    public static ValorantMapDefinition Map => ValorantMapCatalog.Ascent;

    private static IReadOnlyList<TacticalMapPosition> WorldPath(params ValorantWorldPosition[] waypoints) =>
        waypoints.Select(point => Map.WorldToNormalized(point)).ToArray();

    private static TacticalMapEvent WorldEvent(
        string id,
        string title,
        string context,
        string detail,
        ValorantWorldPosition world,
        TacticalMapMarkerKind kind,
        bool isEstimated = false,
        string? agent = null,
        string? ability = null,
        string? linkedEventId = null,
        double? areaRadius = null,
        IReadOnlyList<TacticalMapPosition>? path = null,
        (double X, double Y)? aim = null) =>
        new(
            id,
            title,
            context,
            detail,
            Map.WorldToNormalized(world, isEstimated),
            kind,
            agent,
            ability,
            world,
            linkedEventId,
            areaRadius,
            path,
            aim is { } vector ? ProjectHeading(world, vector) : null);

    private static double? ProjectHeading(ValorantWorldPosition origin, (double X, double Y) aim)
    {
        if (aim == (0, 0)) return null;

        var start = Map.WorldToNormalized(origin);
        var end = Map.WorldToNormalized(origin.X + aim.X, origin.Y + aim.Y);
        var degrees = Math.Atan2((end.X - start.X) * Map.AspectRatio, start.Y - end.Y) * 180 / Math.PI;
        return (degrees + 360) % 360;
    }

    public static IReadOnlyList<TacticalMapLayer> Layers { get; } =
    [
        new("ability-casts", "Ability casts",
        [
            WorldEvent(
                "b-cast-molly",
                "B Lane Nanoswarm cast",
                "Round 3 · 0:08",
                "Measured cast origin interpolated from movement samples as defenders anchor B Lane.",
                new(-1239, -6770, 120),
                TacticalMapMarkerKind.AbilityCast,
                agent: "Killjoy",
                ability: "Nanoswarm", aim: (0, 1)),
            WorldEvent(
                "b-cast-smoke",
                "Market Dark Cover cast",
                "Round 8 · 0:11",
                "Measured cast origin from Market before attackers commit to B Main.",
                new(189, -7413, 160),
                TacticalMapMarkerKind.AbilityCast,
                agent: "Omen",
                ability: "Dark Cover", aim: (-1, 0)),
            WorldEvent(
                "a-cast-recon",
                "A Site Recon Bolt cast",
                "Round 4 · 0:10",
                "Measured opening Recon Bolt cast from A Site toward A Main.",
                new(5975, -5984, 95),
                TacticalMapMarkerKind.AbilityCast,
                agent: "Sova",
                ability: "Recon Bolt", aim: (0.2, 1)),
            new(
                "b-followup",
                "Follow-up utility cast",
                "Round 10 · 0:13",
                "The demonstration log includes the cast and its time. Position is unavailable.",
                null,
                TacticalMapMarkerKind.AbilityCast,
                Agent: "Killjoy",
                Ability: "Nanoswarm")
        ], TacticalMapMarkerKind.AbilityCast),
        new("ability-placements", "Ability placements",
        [
            WorldEvent(
                "b-place-molly",
                "B Main choke Nanoswarm",
                "Round 3 · 0:08",
                "Estimated choke denial zone paired with the Round 3 Nanoswarm cast.",
                new(-1239, -5770),
                TacticalMapMarkerKind.AbilityPlacement,
                isEstimated: true,
                agent: "Killjoy",
                ability: "Nanoswarm",
                linkedEventId: "b-cast-molly",
                areaRadius: 0.036,
                path: WorldPath(new(-1239, -6770), new(-1239, -5770))),
            WorldEvent(
                "b-place-smoke",
                "B Main deep Dark Cover",
                "Round 8 · 0:11",
                "Estimated one-way/entry smoke landing at B Main choke.",
                new(-2168, -5699),
                TacticalMapMarkerKind.AbilityPlacement,
                isEstimated: true,
                agent: "Omen",
                ability: "Dark Cover",
                linkedEventId: "b-cast-smoke",
                areaRadius: 0.044,
                path: WorldPath(
                    new(189, -7413),
                    new(-668, -7413),
                    new(-1097, -7413),
                    new(-1097, -5770),
                    new(-2168, -5699))),
            WorldEvent(
                "a-place-recon",
                "A Main Recon Bolt",
                "Round 4 · 0:10",
                "Estimated scan radius over the A Main approach.",
                new(5975, -4770),
                TacticalMapMarkerKind.AbilityPlacement,
                isEstimated: true,
                agent: "Sova",
                ability: "Recon Bolt",
                linkedEventId: "a-cast-recon",
                areaRadius: 0.040,
                path: WorldPath(new(5975, -5984), new(5975, -4770)))
        ], TacticalMapMarkerKind.AbilityPlacement),
        new("operator", "Operator",
        [
            WorldEvent(
                "mid-hold",
                "Mid Operator hold",
                "Round 5 · 0:14",
                "Measured position sampled while the Operator was active on Mid Bottom.",
                new(1118, -5984),
                TacticalMapMarkerKind.Operator,
                agent: "Jett",
                ability: "Operator"),
            WorldEvent(
                "mid-reposition",
                "Mid Market reposition",
                "Round 9 · 0:18",
                "Estimated position between two movement samples falling back toward Market.",
                new(1118, -7413),
                TacticalMapMarkerKind.Operator,
                isEstimated: true,
                agent: "Jett",
                ability: "Operator",
                linkedEventId: "mid-hold",
                path: WorldPath(new(1118, -5984), new(1118, -7413)))
        ], TacticalMapMarkerKind.Operator),
        new("opening", "Opening duels",
        [
            WorldEvent(
                "a-opening",
                "A-side opening duel",
                "Round 4 · 0:21",
                "Measured position of the opening elimination in A Lobby / Main.",
                new(4546, -3556),
                TacticalMapMarkerKind.OpeningDuel,
                agent: "KAY/O",
                ability: "Vandal")
        ], TacticalMapMarkerKind.OpeningDuel),
        new("rotations", "Rotations",
        [
            WorldEvent(
                "a-to-b-rot-start",
                "A Heaven anchor",
                "Round 4 · 0:18",
                "Measured defender position on A Heaven before B pressure triggered rotation.",
                new(4761, -8127),
                TacticalMapMarkerKind.Rotation,
                agent: "Sova"),
            WorldEvent(
                "a-to-b-rot-end",
                "A-to-B Defender rotation",
                "Round 4 · 0:28",
                "Estimated rotation route through Defender Spawn toward B Site.",
                new(-1097, -8127),
                TacticalMapMarkerKind.Rotation,
                isEstimated: true,
                agent: "Sova",
                linkedEventId: "a-to-b-rot-start",
                path: WorldPath(
                    new(4761, -8127),
                    new(4761, -9270),
                    new(-1097, -9270),
                    new(-1097, -8127)))
        ], TacticalMapMarkerKind.Rotation)
    ];
}
