using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cloud9.AI.Validation;

internal sealed record EvidenceCandidate(string Id, string Text, IReadOnlyList<string> EvidenceIds, int SupportingRounds);

internal static class EvidenceResponseValidator
{
    private static readonly JsonSerializerOptions ModelJson = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict
    };

    public static IReadOnlyList<int>? ReadOrder(string json, IReadOnlyList<EvidenceCandidate> candidates)
    {
        var selection = JsonSerializer.Deserialize<ModelSelection>(json, ModelJson);
        if (selection?.Order is not { } order || order.Count != candidates.Count) return null;

        var remaining = candidates.Select((item, index) => (item.Id, Index: index))
            .ToDictionary(item => item.Id, item => item.Index, StringComparer.Ordinal);
        var indexes = new List<int>(order.Count);
        foreach (var choice in order)
        {
            if (choice?.Id is not { } id || choice.EvidenceIds is not { } links || !remaining.Remove(id, out var index))
                return null;
            var expected = candidates[index];
            if (choice.SupportingRounds != expected.SupportingRounds || links.Count != expected.EvidenceIds.Count
                || !links.ToHashSet(StringComparer.Ordinal).SetEquals(expected.EvidenceIds))
                return null;
            indexes.Add(index);
        }
        return indexes;
    }

    private sealed record ModelSelection(IReadOnlyList<EvidenceChoice?> Order);
    private sealed record EvidenceChoice(string Id, IReadOnlyList<string> EvidenceIds, int SupportingRounds);
}
