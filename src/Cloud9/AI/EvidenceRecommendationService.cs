using System.Text.Json;
using Cloud9.AI.Validation;
using Cloud9.Analytics.Reports;

namespace Cloud9.AI;

internal sealed class EvidenceRecommendationService(OllamaEvidenceModel model)
{
    private const int CandidateLimit = 12;

    public async Task<AntiStratReport> PrioritizeAsync(AntiStratReport report, CancellationToken token)
    {
        if (report.Recommendations.Count < 2)
        {
            return report;
        }

        var knownEvidence = report.Insights.SelectMany(insight => insight.Evidence).DistinctBy(item => item.Id)
            .ToDictionary(item => item.Id, item => item.ReplayUrl);
        var candidates = report.Recommendations.Take(CandidateLimit)
            .Select((item, index) =>
            {
                var ids = item.Evidence.Where(knownEvidence.ContainsKey).ToArray();
                return new EvidenceCandidate($"r{index + 1}", item.Text, ids.Select(id => knownEvidence[id]).Distinct().ToArray(),
                    ids.Select(id => id.Round).Distinct().Count());
            }).ToArray();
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
            var order = EvidenceResponseValidator.ReadOrder(json, candidates);
            return order is null ? report : report with
            {
                Recommendations = [.. order.Select(index => report.Recommendations[index]),
                    .. report.Recommendations.Skip(candidates.Length)]
            };
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException
            || (exception is OperationCanceledException && !token.IsCancellationRequested))
        {
            return report;
        }
    }

}
