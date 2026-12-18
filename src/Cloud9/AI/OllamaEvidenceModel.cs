using System.Net.Http.Json;
using System.Text.Json;
using Cloud9.AI.Validation;
using Microsoft.Extensions.Options;

namespace Cloud9.AI;

internal sealed class LocalScoutingOptions
{
    public string? Model { get; set; }
}

internal sealed class OllamaEvidenceModel(HttpClient http, IOptions<LocalScoutingOptions> options)
{
    private static readonly JsonElement Format = JsonSerializer.Deserialize<JsonElement>("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["order"],
          "properties": {
            "order": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "required": ["id", "evidenceIds", "supportingRounds"],
                "properties": {
                  "id": { "type": "string" },
                  "evidenceIds": { "type": "array", "items": { "type": "string" } },
                  "supportingRounds": { "type": "integer", "minimum": 1 }
                }
              }
            }
          }
        }
        """);

    public async Task<string?> RankAsync(IReadOnlyList<EvidenceCandidate> candidates, CancellationToken token)
    {
        if (options.Value.Model is not { } model || string.IsNullOrWhiteSpace(model))
        {
            return null;
        }
        using var response = await http.PostAsJsonAsync("api/chat", new
        {
            model,
            stream = false,
            format = Format,
            options = new { temperature = 0 },
            messages = new[]
            {
                new { role = "system", content = "Prioritize the supplied VALORANT scouting recommendations by usefulness. "
                    + "Return every id exactly once in priority order. Copy its evidenceIds and supportingRounds exactly." },
                new { role = "user", content = JsonSerializer.Serialize(candidates, JsonSerializerOptions.Web) }
            }
        }, token);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: token);
        return result is { Done: true } ? result.Message?.Content : null;
    }

    private sealed record ChatResponse(bool Done, ChatMessage? Message);
    private sealed record ChatMessage(string? Content);
}
