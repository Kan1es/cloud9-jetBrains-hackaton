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
            format = CreateFormat(candidates),
            options = new { temperature = 0 },
            messages = new[]
            {
                new { role = "system", content = "Prioritize the supplied VALORANT scouting recommendations by usefulness. "
                    + "Include each recommendation once in priority order. Copy its evidenceIds and supportingRounds exactly." },
                new { role = "user", content = JsonSerializer.Serialize(candidates, JsonSerializerOptions.Web) }
            }
        }, token);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: token);
        return result is { Done: true } ? result.Message?.Content : null;
    }

    private static object CreateFormat(IReadOnlyList<EvidenceCandidate> candidates) => new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "order" },
        properties = new
        {
            order = new
            {
                type = "array",
                minItems = candidates.Count,
                maxItems = candidates.Count,
                items = new
                {
                    anyOf = candidates.Select(candidate => new
                    {
                        type = "object",
                        additionalProperties = false,
                        required = new[] { "id", "evidenceIds", "supportingRounds" },
                        properties = new
                        {
                            id = new { @const = candidate.Id },
                            evidenceIds = new
                            {
                                type = "array",
                                minItems = candidate.EvidenceIds.Count,
                                maxItems = candidate.EvidenceIds.Count,
                                items = new { @enum = candidate.EvidenceIds }
                            },
                            supportingRounds = new { @const = candidate.SupportingRounds }
                        }
                    })
                }
            }
        }
    };

    private sealed record ChatResponse(bool Done, ChatMessage? Message);
    private sealed record ChatMessage(string? Content);
}
