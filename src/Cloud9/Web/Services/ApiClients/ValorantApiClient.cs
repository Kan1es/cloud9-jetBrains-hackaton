using System.Globalization;
using Cloud9.Grid;
using Microsoft.AspNetCore.WebUtilities;

namespace Cloud9.Web.Services.ApiClients;

internal sealed class ValorantApiClient(Cloud9ApiTransport api)
{
    public Task<GridMatchPage> GetMatchesAsync(int limit = 50, int offset = 0, CancellationToken token = default) =>
        api.GetAsync<GridMatchPage>(QueryHelpers.AddQueryString("api/matches", new Dictionary<string, string?>
        {
            ["limit"] = limit.ToString(CultureInfo.InvariantCulture),
            ["offset"] = offset.ToString(CultureInfo.InvariantCulture)
        }), token);

    public Task<GridMatchDetails> GetMatchAsync(string seriesId, CancellationToken token = default) =>
        api.GetAsync<GridMatchDetails>(MatchPath(seriesId), token);

    public Task<IReadOnlyList<GridRoundSummary>> GetRoundsAsync(string seriesId, string gameId, CancellationToken token = default) =>
        api.GetAsync<IReadOnlyList<GridRoundSummary>>($"{GamePath(seriesId, gameId)}/rounds", token);

    public Task<GridExtractedRound> GetRoundAsync(string seriesId, string gameId, string roundId, CancellationToken token = default) =>
        api.GetAsync<GridExtractedRound>($"{GamePath(seriesId, gameId)}/rounds/{Uri.EscapeDataString(roundId)}", token);

    public Task<IReadOnlyList<GridSupplementCast>> GetSupplementCastsAsync(string seriesId, string gameId,
        CancellationToken token = default) =>
        api.GetAsync<IReadOnlyList<GridSupplementCast>>($"{GamePath(seriesId, gameId)}/ability-casts", token);

    private static string MatchPath(string seriesId) => $"api/matches/{Uri.EscapeDataString(seriesId)}";

    private static string GamePath(string seriesId, string gameId) => $"{MatchPath(seriesId)}/games/{Uri.EscapeDataString(gameId)}";
}
