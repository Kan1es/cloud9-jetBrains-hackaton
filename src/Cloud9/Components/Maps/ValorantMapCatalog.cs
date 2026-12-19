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
    IReadOnlyList<ValorantMapCallout>? Callouts = null)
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

public static class ValorantMapCatalog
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
        ]);

    public static ValorantMapDefinition Split { get; } = new(
        Id: "split",
        DisplayName: "Split",
        DarkImagePath: "maps/split-midnight.png",
        LightImagePath: "maps/split-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7.8e-5,
        YMultiplier: -7.8e-5,
        XScalarToAdd: 0.842188,
        YScalarToAdd: 0.697578,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 6588.6597, -6761.131, IsSite: true),
            new("B", -2167.2456, -6264.7715, IsSite: true),
            new("A Main", 6279.9795, -4492.833),
            new("Top", 2021.9575, -4596.936),
            new("Def", 2142.3635, -8964.969),
            new("Atk", 1901.97, 59.588867)
        ]);

    public static ValorantMapDefinition Fracture { get; } = new(
        Id: "fracture",
        DisplayName: "Fracture",
        DarkImagePath: "maps/fracture-midnight.png",
        LightImagePath: "maps/fracture-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7.8e-5,
        YMultiplier: -7.8e-5,
        XScalarToAdd: 0.556952,
        YScalarToAdd: 1.155886,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 8125.7627, 3373.7861, IsSite: true),
            new("B", 8178, -5942, IsSite: true),
            new("A Main", 5878.792, 3450.9639),
            new("B Main", 5967, -5343),
            new("Def", 9156, -677),
            new("Atk", 4345.554, -948.4505)
        ]);

    public static ValorantMapDefinition Bind { get; } = new(
        Id: "bind",
        DisplayName: "Bind",
        DarkImagePath: "maps/bind-midnight.png",
        LightImagePath: "maps/bind-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 5.9e-5,
        YMultiplier: -5.9e-5,
        XScalarToAdd: 0.576941,
        YScalarToAdd: 0.967566,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 10747.902, 2664.4436, IsSite: true),
            new("B", 11108.108, -4831.4585, IsSite: true),
            new("Def", 14641.918, -1017.6743),
            new("Atk", 161.64832, 77.51108)
        ]);

    public static ValorantMapDefinition Breeze { get; } = new(
        Id: "breeze",
        DisplayName: "Breeze",
        DarkImagePath: "maps/breeze-midnight.png",
        LightImagePath: "maps/breeze-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7e-5,
        YMultiplier: -7e-5,
        XScalarToAdd: 0.465123,
        YScalarToAdd: 0.833078,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 4825, 6325, IsSite: true),
            new("B", 6450, -5650, IsSite: true),
            new("B Main", 3550, -4450),
            new("Mid", 6175, 525),
            new("Def", 8900, 3525),
            new("Atk", -575, -450)
        ]);

    public static ValorantMapDefinition Abyss { get; } = new(
        Id: "abyss",
        DisplayName: "Abyss",
        DarkImagePath: "maps/abyss-midnight.png",
        LightImagePath: "maps/abyss-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 8.1e-5,
        YMultiplier: -8.1e-5,
        XScalarToAdd: 0.5,
        YScalarToAdd: 0.5,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 4300, -200, IsSite: true),
            new("B", -4425, -1175, IsSite: true),
            new("A Main", 3800, 1650),
            new("B Main", -4450, 1525),
            new("Mid", 775, -2375),
            new("Def", 950, -5275),
            new("Atk", 950, 4950)
        ]);

    public static ValorantMapDefinition Lotus { get; } = new(
        Id: "lotus",
        DisplayName: "Lotus",
        DarkImagePath: "maps/lotus-midnight.png",
        LightImagePath: "maps/lotus-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7.2e-5,
        YMultiplier: -7.2e-5,
        XScalarToAdd: 0.454789,
        YScalarToAdd: 0.917752,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 7735.5396, 5557.309, IsSite: true),
            new("B", 6368.0327, 668.18317, IsSite: true),
            new("C", 6676.6636, -4265.876, IsSite: true),
            new("A Main", 5288.3022, 4159.762),
            new("B Main", 4876.832, -47.87195),
            new("C Main", 5311.2646, -3148.162),
            new("Def", 9686.767, 1697.8223),
            new("Atk", 1401.2915, 777.29834)
        ]);

    public static ValorantMapDefinition Sunset { get; } = new(
        Id: "sunset",
        DisplayName: "Sunset",
        DarkImagePath: "maps/sunset-midnight.png",
        LightImagePath: "maps/sunset-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7.8e-5,
        YMultiplier: -7.8e-5,
        XScalarToAdd: 0.5,
        YScalarToAdd: 0.515625,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 1000, 3200, IsSite: true),
            new("B", -600, -5850, IsSite: true),
            new("A Main", -400, 2200),
            new("B Main", -2000, -5650),
            new("Mid", -600, -1200),
            new("Def", 3805.4785, -1989.0962),
            new("Atk", -6025, -400)
        ]);

    public static ValorantMapDefinition Pearl { get; } = new(
        Id: "pearl",
        DisplayName: "Pearl",
        DarkImagePath: "maps/pearl-midnight.png",
        LightImagePath: "maps/pearl-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7.8e-5,
        YMultiplier: -7.8e-5,
        XScalarToAdd: 0.480469,
        YScalarToAdd: 0.916016,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 6613.846, 5569.5254, IsSite: true),
            new("B", 5800, -2850, IsSite: true),
            new("A Main", 6368.5713, 3825),
            new("B Main", 4050, -4375),
            new("Mid", 2750, -325),
            new("Doors", 4701.24, 597.23285),
            new("Def", 11092.458, 378.79883),
            new("Atk", -550, -600)
        ]);

    public static ValorantMapDefinition Icebox { get; } = new(
        Id: "icebox",
        DisplayName: "Icebox",
        DarkImagePath: "maps/icebox-midnight.png",
        LightImagePath: "maps/icebox-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7.2e-5,
        YMultiplier: -7.2e-5,
        XScalarToAdd: 0.460214,
        YScalarToAdd: 0.304687,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", -6400, 3200, IsSite: true),
            new("B", 1725, 2575, IsSite: true),
            new("Mid", -3375, 2925),
            new("Def", -3750, 7075),
            new("Atk", -3925, -4450)
        ]);

    public static ValorantMapDefinition Corrode { get; } = new(
        Id: "corrode",
        DisplayName: "Corrode",
        DarkImagePath: "maps/corrode-midnight.png",
        LightImagePath: "maps/corrode-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7e-5,
        YMultiplier: -7e-5,
        XScalarToAdd: 0.526158,
        YScalarToAdd: 0.5,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 3458.2793, -1824.5004, IsSite: true),
            new("B", -2716.7234, -1174.5138, IsSite: true),
            new("A Main", 5933.2793, 1225.4977),
            new("B Main", -2716.7236, 750.4862),
            new("Mid", 133.2815, -1824.5093),
            new("Def", 8.286561, -5749.507),
            new("Atk", -25, 5675)
        ]);

    public static ValorantMapDefinition Haven { get; } = new(
        Id: "haven",
        DisplayName: "Haven",
        DarkImagePath: "maps/haven-midnight.png",
        LightImagePath: "maps/haven-cloud.png",
        AspectRatio: 1.0,
        XMultiplier: 7.5e-5,
        YMultiplier: -7.5e-5,
        XScalarToAdd: 1.09345,
        YScalarToAdd: 0.642728,
        RotationDegrees: 90,
        Callouts:
        [
            new("A", 6309.3076, -9225.703, IsSite: true),
            new("B", 1884.706, -9231.335, IsSite: true),
            new("C", -2378.1328, -9010.557, IsSite: true),
            new("Mid", 1822.1299, -6712.6875),
            new("Doors", 151.11594, -6262.9155),
            new("Def", 2946.3042, -12714.707),
            new("Atk", 1741.7622, -2642.7925)
        ]);

    public static ValorantMapDefinition Summit { get; } = new(
        "summit", "Summit", "maps/competitive/summit.webp", "maps/competitive/summit.webp",
        1, 7.5e-5, -7.5e-5, 0.047401, 0.978891,
        Callouts: [new("A", 7675, 11600, IsSite: true), new("B", 8550, 1375.0001, IsSite: true)]);

    private static readonly ValorantMapDefinition[] Definitions =
    [
        Ascent, Split, Fracture, Bind, Breeze, Abyss,
        Lotus, Sunset, Pearl, Icebox, Corrode, Haven, Summit
    ];

    public static IReadOnlyDictionary<string, ValorantMapDefinition> All { get; } =
        Definitions.ToDictionary(map => map.Id, StringComparer.OrdinalIgnoreCase);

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
