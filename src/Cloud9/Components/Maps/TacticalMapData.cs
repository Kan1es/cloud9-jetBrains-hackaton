namespace Cloud9.Components.Maps;

public enum TacticalMapMarkerKind
{
    Generic,
    AbilityCast,
    AbilityPlacement,
    Operator,
    OpeningDuel,
    Rotation,
    PlayerTeamA,
    PlayerTeamB,
    Spike
}

public sealed record TacticalMapLayer(
    string Id,
    string Label,
    IReadOnlyList<TacticalMapEvent> Events,
    TacticalMapMarkerKind IconKind = TacticalMapMarkerKind.Generic);

public sealed record TacticalMapEvent(
    string Id,
    string Title,
    string Context,
    string Detail,
    TacticalMapPosition? Position,
    TacticalMapMarkerKind Kind = TacticalMapMarkerKind.Generic,
    string? Agent = null,
    string? Ability = null,
    ValorantWorldPosition? WorldPosition = null,
    string? LinkedEventId = null,
    double? AreaRadius = null,
    IReadOnlyList<TacticalMapPosition>? Path = null,
    // Clockwise from the top of the rendered artwork.
    double? CastHeadingDegrees = null,
    string? BadgeText = null);

// Positions are normalized from the top-left corner of the artwork to its bottom-right corner.
public sealed record TacticalMapPosition(double X, double Y, bool IsEstimated = false);
