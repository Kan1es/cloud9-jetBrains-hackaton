namespace Cloud9.Components.Maps;

public sealed record ValorantMapBounds(double MinX, double MinY, double MaxX, double MaxY);

public sealed record ValorantMapCallout(string Label, double WorldX, double WorldY, bool IsSite = false);

public sealed record ValorantMapDefinition(
    string Id,
    string DisplayName,
    string ImagePath,
    double AspectRatio,
    double XMultiplier,
    double YMultiplier,
    double XScalarToAdd,
    double YScalarToAdd,
    ValorantMapBounds? GridBounds = null,
    IReadOnlyList<ValorantMapCallout>? Callouts = null)
{
    /// <summary>
    /// Converts VALORANT/GRID world coordinates (in centimeters) into normalized 0..1 map coordinates.
    /// Riot's minimap projection swaps world X and Y axes.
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

        var x = worldY * XMultiplier + XScalarToAdd;
        var y = worldX * YMultiplier + YScalarToAdd;
        return new TacticalMapPosition(x, y, isEstimated);
    }

    public bool TryWorldToNormalized(double worldX, double worldY, bool isEstimated, out TacticalMapPosition? position)
    {
        if (!double.IsFinite(worldX) || !double.IsFinite(worldY))
        {
            position = null;
            return false;
        }

        var x = worldY * XMultiplier + XScalarToAdd;
        var y = worldX * YMultiplier + YScalarToAdd;
        if (x is < 0 or > 1 || y is < 0 or > 1)
        {
            position = null;
            return false;
        }

        position = new TacticalMapPosition(x, y, isEstimated);
        return true;
    }

    public (double WorldX, double WorldY) NormalizedToWorld(double normalizedX, double normalizedY)
    {
        var worldY = (normalizedX - XScalarToAdd) / XMultiplier;
        var worldX = (normalizedY - YScalarToAdd) / YMultiplier;
        return (worldX, worldY);
    }
}

public static class ValorantMapCatalog
{
    public static ValorantMapDefinition Ascent { get; } = new(
        Id: "ascent",
        DisplayName: "Ascent",
        ImagePath: "maps/ascent.png",
        AspectRatio: 1.0,
        XMultiplier: 7e-5,
        YMultiplier: -7e-5,
        XScalarToAdd: 0.813895,
        YScalarToAdd: 0.573242,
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

    public static IReadOnlyDictionary<string, ValorantMapDefinition> All { get; } =
        new Dictionary<string, ValorantMapDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            [Ascent.Id] = Ascent
        };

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
