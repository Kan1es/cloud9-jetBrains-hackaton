using System.Text.Json;
using System.Text.Json.Serialization;
using Cloud9.Analytics.Reports;

namespace Cloud9.AI;

internal sealed record EvidenceChoice(string Id, IReadOnlyList<string> EvidenceIds);
internal sealed record EvidenceCandidate(string Id, string Text, IReadOnlyList<string> EvidenceIds);

internal sealed class EvidenceRecommendationService(OllamaEvidenceModel model)
{
    private const int CandidateLimit = 12;
    private static readonly JsonSerializerOptions ModelJson = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict
    };

    public async Task<AntiStratReport> PrioritizeAsync(AntiStratReport report, CancellationToken token)
    {
        if (report.Recommendations.Count < 2)
        {
            return report;
        }

        var knownEvidence = report.Insights.SelectMany(insight => insight.Evidence).DistinctBy(item => item.Id)
            .ToDictionary(item => item.Id, item => item.ReplayUrl);
        var candidates = report.Recommendations.Take(CandidateLimit)
            .Select((item, index) => new EvidenceCandidate($"r{index + 1}", item.Text,
                item.Evidence.Where(knownEvidence.ContainsKey).Select(id => knownEvidence[id]).Distinct().ToArray())).ToArray();
        if (candidates.Any(item => item.EvidenceIds.Count == 0))
        {
            return report;
        }

        try
        {
            var json = await model.RankAsync(candidates, token);
            if (json is null)
            {
                return report;
            }
            var selection = JsonSerializer.Deserialize<ModelSelection>(json, ModelJson);
            if (selection?.Order is not { } order || order.Count != candidates.Length)
            {
                return report;
            }
            var indexes = candidates.Select((item, index) => (item.Id, Index: index))
                .ToDictionary(item => item.Id, item => item.Index, StringComparer.Ordinal);
            var recommendations = new List<ReportRecommendation>();
            foreach (var choice in order)
            {
                if (choice?.Id is not { } id || choice.EvidenceIds is not { } links || !indexes.Remove(id, out var index)
                    || links.Count != candidates[index].EvidenceIds.Count
                    || !links.ToHashSet(StringComparer.Ordinal).SetEquals(candidates[index].EvidenceIds))
                {
                    return report;
                }
                recommendations.Add(report.Recommendations[index]);
            }
            recommendations.AddRange(report.Recommendations.Skip(candidates.Length));
            return report with { Recommendations = recommendations };
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException
            || (exception is OperationCanceledException && !token.IsCancellationRequested))
        {
            return report;
        }
    }

    private sealed record ModelSelection(IReadOnlyList<EvidenceChoice?> Order);
}
