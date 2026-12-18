using System.Text.Json;

namespace Cloud9.Components.Pages.Utility;

internal sealed record DemoUtilityCast(string Id, string Agent, string Ability, string Side,
    string Player, int Round, int Seconds, string Quality, double X, double Y);

internal static class MockUtilityApi
{
    internal static async Task<DemoUtilityCast[]> GetCastsAsync(string root, CancellationToken token)
    {
        await using var stream = File.OpenRead(Path.Combine(root, "mock", "utility.json"));
        return await JsonSerializer.DeserializeAsync<DemoUtilityCast[]>(stream, JsonSerializerOptions.Web, token)
            ?? throw new JsonException("Expected a list of casts.");
    }
}
