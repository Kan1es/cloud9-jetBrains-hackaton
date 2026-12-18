using System.Globalization;

namespace Cloud9.Components.Maps;

public readonly record struct ValorantWorldPosition(double X, double Y, double? Z = null)
{
    public string FormatCoordinates() => string.Create(CultureInfo.InvariantCulture, $"X {X:0} · Y {Y:0}");
}

public sealed record ValorantMapBounds(double MinX, double MinY, double MaxX, double MaxY);

public sealed record ValorantMapCallout(string Label, double WorldX, double WorldY, bool IsSite = false);

public sealed record ValorantMapDefinition(
    string Id,
    string DisplayName,
    string DarkImagePath,
    string LightImagePath,
    double AspectRatio,
    double XMultiplier,
    double YMultiplier,
    double XScalarToAdd,
    double YScalarToAdd,
    int RotationDegrees = 0,
    ValorantMapBounds? GridBounds = null,
    IReadOnlyList<ValorantMapCallout>? Callouts = null,
    IReadOnlyList<ValorantMapCallout>? ArtworkCallouts = null)
{
    public string ImagePath => DarkImagePath;

    /// <summary>
    /// Converts VALORANT/GRID world coordinates (in centimeters) into normalized 0..1 map coordinates.
    /// Riot's minimap projection swaps world X and Y axes; optional clockwise rotation aligns the canonical vertical board.
    /// </summary>
    public TacticalMapPosition WorldToNormalized(double worldX, double worldY, bool isEstimated = false)
    {
        if (!double.IsFinite(worldX))
        {
            throw new ArgumentOutOfRangeException(nameof(worldX));
        }

        if (!double.IsFinite(worldY))
        {
            throw new ArgumentOutOfRangeException(nameof(worldY));
        }

        var rawX = worldY * XMultiplier + XScalarToAdd;
        var rawY = worldX * YMultiplier + YScalarToAdd;
        var (x, y) = RotateNormalized(rawX, rawY, RotationDegrees);
        return new TacticalMapPosition(x, y, isEstimated);
    }

    public TacticalMapPosition WorldToNormalized(ValorantWorldPosition world, bool isEstimated = false) =>
        WorldToNormalized(world.X, world.Y, isEstimated);

    public double? ProjectHeading(ValorantWorldPosition origin, double directionX, double directionY)
    {
        if (!double.IsFinite(directionX) || !double.IsFinite(directionY) || (directionX == 0 && directionY == 0))
        {
            return null;
        }

        var start = WorldToNormalized(origin);
        var end = WorldToNormalized(origin.X + directionX, origin.Y + directionY);
        var degrees = Math.Atan2((end.X - start.X) * AspectRatio, start.Y - end.Y) * 180 / Math.PI;
        return (degrees + 360) % 360;
    }

    public bool TryWorldToNormalized(double worldX, double worldY, bool isEstimated, out TacticalMapPosition? position)
    {
        if (!double.IsFinite(worldX) || !double.IsFinite(worldY))
        {
            position = null;
            return false;
        }

        var rawX = worldY * XMultiplier + XScalarToAdd;
        var rawY = worldX * YMultiplier + YScalarToAdd;
        var (x, y) = RotateNormalized(rawX, rawY, RotationDegrees);
        if (x is < 0 or > 1 || y is < 0 or > 1)
        {
            position = null;
            return false;
        }

        position = new TacticalMapPosition(x, y, isEstimated);
        return true;
    }

    public bool TryWorldToNormalized(ValorantWorldPosition world, bool isEstimated, out TacticalMapPosition? position) =>
        TryWorldToNormalized(world.X, world.Y, isEstimated, out position);

    public bool IsWithinBounds(ValorantWorldPosition world)
    {
        if (!double.IsFinite(world.X) || !double.IsFinite(world.Y))
        {
            return false;
        }

        if (GridBounds is { } bounds)
        {
            return world.X >= bounds.MinX && world.X <= bounds.MaxX
                && world.Y >= bounds.MinY && world.Y <= bounds.MaxY;
        }

        return TryWorldToNormalized(world.X, world.Y, isEstimated: false, out _);
    }

    public (double WorldX, double WorldY) NormalizedToWorld(double normalizedX, double normalizedY)
    {
        var (rawX, rawY) = UnrotateNormalized(normalizedX, normalizedY, RotationDegrees);
        var worldY = (rawX - XScalarToAdd) / XMultiplier;
        var worldX = (rawY - YScalarToAdd) / YMultiplier;
        return (worldX, worldY);
    }

    private static (double X, double Y) RotateNormalized(double x, double y, int rotationDegrees) => rotationDegrees switch
    {
        90 => (1.0 - y, x),
        180 => (1.0 - x, 1.0 - y),
        270 => (y, 1.0 - x),
        _ => (x, y)
    };

    private static (double X, double Y) UnrotateNormalized(double x, double y, int rotationDegrees) => rotationDegrees switch
    {
        90 => (y, 1.0 - x),
        180 => (1.0 - x, 1.0 - y),
        270 => (1.0 - y, x),
        _ => (x, y)
    };
}

public static partial class ValorantMapCatalog
{
    public static ValorantMapDefinition Ascent { get; } = new(
        Id: "ascent",
        DisplayName: "Ascent",
        DarkImagePath: "maps/ascent-midnight.png",
        LightImagePath: "maps/ascent-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7e-5,
        YMultiplier: -7e-5,
        XScalarToAdd: 0.813895,
        YScalarToAdd: 0.573242,
        RotationDegrees: 90,
        GridBounds: new(-4850.0, -11100.0, 7550.0, 2200.0),
        Callouts:
        [
            new("A", 6153.585, -6626.2114, IsSite: true),
            new("B", -2344.065, -7548.511, IsSite: true),
            new("Mid", 1222.7029, -4586.6),
            new("A Main", 5321.6206, -4710.1274),
            new("B Main", -1983.6713, -5840.8125),
            new("Market", 1089.1044, -7363.1914),
            new("Catwalk", 2315.7944, -4127.2554),
            new("Def", 1995.2354, -9744.923),
            new("Atk", 60.0, 50.0)
        ],
        ArtworkCallouts: AscentArtworkCallouts());

    public static IReadOnlyDictionary<string, ValorantMapDefinition> All { get; } =
        CompetitiveMaps().Prepend(Ascent).ToDictionary(map => map.Id, StringComparer.OrdinalIgnoreCase);

    public static bool TryGet(string? mapId, out ValorantMapDefinition? map)
    {
        if (string.IsNullOrWhiteSpace(mapId))
        {
            map = null;
            return false;
        }

        return All.TryGetValue(mapId.Trim(), out map);
    }
}
