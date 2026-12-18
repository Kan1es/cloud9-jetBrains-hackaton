namespace Cloud9.Components.Maps;

internal sealed record PositionedMapCallout(ValorantMapCallout Callout, TacticalMapPosition Anchor,
    double X, double Y, double HalfWidth, double HalfHeight);

internal static class MapCalloutLayout
{
    private static readonly (double X, double Y)[] Offsets =
        (from x in Enumerable.Range(-12, 25)
         from y in Enumerable.Range(-12, 25)
         orderby x * x + y * y, Math.Abs(x), y, x
         select (x * .012, y * .012)).ToArray();

    public static IReadOnlyList<PositionedMapCallout> Arrange(ValorantMapDefinition map)
    {
        var callouts = map.ArtworkCallouts ?? map.Callouts ?? [];
        var placements = new List<PositionedMapCallout>(callouts.Count);
        foreach (var callout in callouts.OrderByDescending(item => item.IsSite))
        {
            var anchor = map.WorldToNormalized(callout.WorldX, callout.WorldY);
            var halfWidth = callout.IsSite ? .018 : (.011 * callout.Label.Length + .012) / 2;
            var halfHeight = callout.IsSite ? .018 : .013;
            var placement = Place(placements, callout, anchor, halfWidth, halfHeight);
            placements.Add(placement);
        }
        return placements;
    }

    private static PositionedMapCallout Place(List<PositionedMapCallout> placements, ValorantMapCallout callout,
        TacticalMapPosition anchor, double halfWidth, double halfHeight)
    {
        PositionedMapCallout At(double x, double y) => new(callout, anchor,
            Math.Clamp(x, halfWidth, 1 - halfWidth), Math.Clamp(y, halfHeight, 1 - halfHeight), halfWidth, halfHeight);
        foreach (var (x, y) in Offsets)
        {
            var candidate = At(anchor.X + x, anchor.Y + y);
            if (placements.All(previous => Math.Abs(previous.X - candidate.X) >= previous.HalfWidth + halfWidth
                || Math.Abs(previous.Y - candidate.Y) >= previous.HalfHeight + halfHeight))
            {
                return candidate;
            }
        }
        return At(anchor.X, anchor.Y);
    }
}
