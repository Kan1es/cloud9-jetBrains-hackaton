using System.Globalization;
using Cloud9.Contracts.Replay;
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

    private static string RoundPath(ReplayRoundKey key) => FormattableString.Invariant(
        $"api/replay/{Uri.EscapeDataString(key.SeriesId)}/{key.Session}/{Uri.EscapeDataString(key.GameId)}/{Uri.EscapeDataString(key.RoundId)}");
}
