using System.Text.Json;

namespace Cloud9.Grid;

internal static class GridJson
{
    public static JsonElement Property(JsonElement source, string key) =>
        source.ValueKind == JsonValueKind.Object && source.TryGetProperty(key, out var value) ? value : default;

    public static string? Text(JsonElement source, string key) =>
        Property(source, key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static double? Number(JsonElement source, string key) =>
        Property(source, key) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out var number)
            && double.IsFinite(number) ? number : null;

    public static (double X, double Y)? Position(JsonElement playerGameState)
    {
        var position = Property(playerGameState, "position");
        return Number(position, "x") is { } x && Number(position, "y") is { } y ? (x, y) : null;
    }
}
