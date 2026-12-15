namespace Cloud9.Components.Maps;

public sealed record TacticalMapLayer(string Id, string Label, IReadOnlyList<TacticalMapEvent> Events);

public sealed record TacticalMapEvent(string Id, string Title, string Context, string Detail, TacticalMapPosition? Position);

// Positions are normalized from the top-left corner of the artwork to its bottom-right corner.
public sealed record TacticalMapPosition(double X, double Y, bool IsEstimated = false);
