using Cloud9.Grid;

namespace Cloud9.Analytics.Strategies.Zones;

internal sealed record MapZone(string Map, string Id, IReadOnlyList<GridEventPosition> Vertices);
internal readonly record struct ZoneSample(GridEventCursor Cursor, GridEventPosition? Position);
internal readonly record struct ZoneTransition(GridEventCursor Cursor, string? FromZone, string? ToZone);

internal sealed class ZoneMappingService
{
    private const double BoundaryTolerance = 1e-7;
    private readonly ILookup<string, MapZone> maps;

    public ZoneMappingService(IEnumerable<MapZone> zones)
    {
        maps = zones.Select(ValidateAndCopy).ToLookup(zone => zone.Map, StringComparer.OrdinalIgnoreCase);
        foreach (var map in maps)
        {
            if (map.Select(zone => zone.Id).Distinct(StringComparer.Ordinal).Count() != map.Count())
            {
                throw new ArgumentException($"Zone IDs must be unique on map '{map.Key}'.", nameof(zones));
            }
        }
    }

    // The first declared polygon wins when zones overlap or share an edge.
    public string? FindZone(string? map, GridEventPosition? position) =>
        map is not null && position is { } point && IsFinite(point)
            ? maps[map].FirstOrDefault(zone => Contains(zone.Vertices, point))?.Id
            : null;

    // A caller supplies samples for one player in one round; a new session starts a new track.
    public IEnumerable<ZoneTransition> GetTransitions(string? map, IEnumerable<ZoneSample> samples)
    {
        string? previous = null;
        int? session = null;
        foreach (var sample in samples.OrderBy(sample => sample.Cursor.Session)
            .ThenBy(sample => sample.Cursor.SequenceNumber).ThenBy(sample => sample.Cursor.EventIndex))
        {
            var zone = FindZone(map, sample.Position);
            if (session == sample.Cursor.Session && zone != previous)
            {
                yield return new(sample.Cursor, previous, zone);
            }
            session = sample.Cursor.Session;
            previous = zone;
        }
    }

    private static MapZone ValidateAndCopy(MapZone zone)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zone.Map);
        ArgumentException.ThrowIfNullOrWhiteSpace(zone.Id);
        var polygon = zone.Vertices.ToArray();
        if (polygon.Length < 3 || polygon.Any(point => !IsFinite(point)))
        {
            throw new ArgumentException($"Zone '{zone.Id}' requires at least three finite vertices.");
        }

        var origin = polygon[0];
        var twiceArea = 0.0;
        for (var index = 1; index < polygon.Length - 1; index++)
        {
            twiceArea += Cross(origin, polygon[index], polygon[index + 1]);
        }
        if (!double.IsFinite(twiceArea) || twiceArea == 0)
        {
            throw new ArgumentException($"Zone '{zone.Id}' requires a polygon with nonzero area.");
        }
        return zone with { Vertices = polygon };
    }

    private static bool Contains(IReadOnlyList<GridEventPosition> polygon, GridEventPosition point)
    {
        var inside = false;
        var start = polygon[^1];
        foreach (var end in polygon)
        {
            var length = double.Hypot(end.X - start.X, end.Y - start.Y);
            if (length > 0 && Math.Abs(Cross(start, end, point)) <= BoundaryTolerance * length
                && point.X >= Math.Min(start.X, end.X) - BoundaryTolerance
                && point.X <= Math.Max(start.X, end.X) + BoundaryTolerance
                && point.Y >= Math.Min(start.Y, end.Y) - BoundaryTolerance
                && point.Y <= Math.Max(start.Y, end.Y) + BoundaryTolerance)
            {
                return true;
            }

            if ((start.Y > point.Y) != (end.Y > point.Y)
                && point.X < start.X + (end.X - start.X) * ((point.Y - start.Y) / (end.Y - start.Y)))
            {
                inside = !inside;
            }
            start = end;
        }
        return inside;
    }

    private static double Cross(GridEventPosition start, GridEventPosition end, GridEventPosition point) =>
        (end.X - start.X) * (point.Y - start.Y) - (end.Y - start.Y) * (point.X - start.X);

    private static bool IsFinite(GridEventPosition point) => double.IsFinite(point.X) && double.IsFinite(point.Y);
}
