using System.Text.Json;

namespace Cloud9.Components.Pages.Utility;

internal sealed record UtilityCast(string Id, string Agent, string Ability, string Side,
    string Player, int Round, int Seconds, string Quality, double X, double Y);

internal static class MockUtilityApi
{
    internal static async Task<UtilityCast[]> GetCastsAsync(string root)
    {
        await using var stream = File.OpenRead(Path.Combine(root, "mock", "utility.json"));
        return await JsonSerializer.DeserializeAsync<UtilityCast[]>(stream, JsonSerializerOptions.Web)
            ?? throw new JsonException("Expected a list of casts.");
    }
}
