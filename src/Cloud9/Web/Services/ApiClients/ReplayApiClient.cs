using System.Globalization;
using Cloud9.Contracts.Replay;
using Cloud9.Infrastructure.Evidence;
using Microsoft.AspNetCore.WebUtilities;

namespace Cloud9.Web.Services.ApiClients;

internal sealed class ReplayApiClient(Cloud9ApiTransport api)
{
    public Task<IReadOnlyList<ReplayRoundSummary>> GetRoundsAsync(string seriesId, string gameId, int? session = null,
        CancellationToken token = default) =>
        api.GetAsync<IReadOnlyList<ReplayRoundSummary>>(QueryHelpers.AddQueryString(
            $"api/replay/{Uri.EscapeDataString(seriesId)}/rounds",
            new Dictionary<string, string?> { ["gameId"] = gameId, ["session"] = session?.ToString(CultureInfo.InvariantCulture) }), token);

    public Task<ReplayRoundResponse<ReplayKeyframe>> GetKeyframesAsync(ReplayRoundKey key, CancellationToken token = default) =>
        api.GetAsync<ReplayRoundResponse<ReplayKeyframe>>(RoundPath(key) + "/keyframes", token);

    public Task<ReplayRoundResponse<ReplayTimelineEvent>> GetTimelineAsync(ReplayRoundKey key, CancellationToken token = default) =>
        api.GetAsync<ReplayRoundResponse<ReplayTimelineEvent>>(RoundPath(key) + "/timeline", token);

    public async Task<DateTimeOffset?> GetEventTimeAsync(ReplayRoundKey key, string eventId, CancellationToken token = default)
    {
        try
        {
            var evidence = await api.GetAsync<PatternEvidenceEvent>(
                $"{RoundPath(key)}/events/{Uri.EscapeDataString(eventId)}", token);
            return evidence.Cursor.OccurredAt;
        }
        catch (Cloud9ApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private static string RoundPath(ReplayRoundKey key) => FormattableString.Invariant(
        $"api/replay/{Uri.EscapeDataString(key.SeriesId)}/{key.Session}/{Uri.EscapeDataString(key.GameId)}/{Uri.EscapeDataString(key.RoundId)}");
}
