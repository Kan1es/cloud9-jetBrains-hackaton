using System.Globalization;
using Cloud9.Analytics.Utility.Queries;
using Cloud9.Api.Endpoints.Utility;
using Cloud9.Ingestion.Abilities;
using Microsoft.AspNetCore.WebUtilities;

namespace Cloud9.Web.Services.ApiClients;

internal sealed class UtilityApiClient(Cloud9ApiTransport api)
{
    public Task<UtilityPage<UtilityCast>> GetCastsAsync(UtilityFilter filter, int limit = 100, int offset = 0,
        CancellationToken token = default) =>
        GetPageAsync<UtilityCast>("casts", filter, limit, offset, token);

    public Task<UtilityPage<UtilityAbility>> GetAbilitiesAsync(UtilityFilter filter, int limit = 100, int offset = 0,
        CancellationToken token = default) =>
        GetPageAsync<UtilityAbility>("abilities", filter, limit, offset, token);

    public Task<UtilityPage<UtilityRound>> GetRoundsAsync(UtilityFilter filter, int limit = 100, int offset = 0,
        CancellationToken token = default) =>
        GetPageAsync<UtilityRound>("rounds", filter, limit, offset, token);

    public Task<UtilityPage<UtilityCluster>> GetClustersAsync(UtilityFilter filter, int limit = 100, int offset = 0,
        CancellationToken token = default) =>
        GetPageAsync<UtilityCluster>("clusters", filter, limit, offset, token);

    public Task<UtilityPage<UtilityHistoryExample>> GetHistoryAsync(UtilityFilter filter, string? clusterId = null,
        int limit = 100, int offset = 0, CancellationToken token = default)
    {
        var parameters = Parameters(filter);
        parameters.Add("clusterId", clusterId);
        return GetPageAsync<UtilityHistoryExample>("history", parameters, limit, offset, token);
    }

    public Task<UtilityUsage> GetUsageAsync(UtilityFilter filter, CancellationToken token = default) =>
        api.GetAsync<UtilityUsage>(QueryHelpers.AddQueryString("api/utility/usage", Parameters(filter)), token);

    public Task<IReadOnlyList<UtilityTimingBucket>> GetTimingsAsync(UtilityFilter filter, int bucketMs = 5000,
        CancellationToken token = default)
    {
        var parameters = Parameters(filter);
        parameters.Add("bucketMs", bucketMs.ToString(CultureInfo.InvariantCulture));
        return api.GetAsync<IReadOnlyList<UtilityTimingBucket>>(QueryHelpers.AddQueryString("api/utility/timings", parameters), token);
    }

    private Task<UtilityPage<T>> GetPageAsync<T>(string endpoint, UtilityFilter filter, int limit, int offset, CancellationToken token) =>
        GetPageAsync<T>(endpoint, Parameters(filter), limit, offset, token);

    private Task<UtilityPage<T>> GetPageAsync<T>(string endpoint, Dictionary<string, string?> parameters,
        int limit, int offset, CancellationToken token)
    {
        parameters.Add("limit", limit.ToString(CultureInfo.InvariantCulture));
        parameters.Add("offset", offset.ToString(CultureInfo.InvariantCulture));
        return api.GetAsync<UtilityPage<T>>(QueryHelpers.AddQueryString($"api/utility/{endpoint}", parameters), token);
    }

    private static Dictionary<string, string?> Parameters(UtilityFilter filter) => new()
    {
        ["seriesId"] = filter.SeriesId,
        ["session"] = filter.Session?.ToString(CultureInfo.InvariantCulture),
        ["gameId"] = filter.GameId,
        ["roundId"] = filter.RoundId,
        ["map"] = filter.Map,
        ["teamId"] = filter.TeamId,
        ["playerId"] = filter.PlayerId,
        ["agent"] = filter.Agent,
        ["abilityId"] = filter.AbilityId,
        ["side"] = filter.Side,
        ["quality"] = filter.Quality,
        ["fromMs"] = filter.FromMs?.ToString(CultureInfo.InvariantCulture),
        ["toMs"] = filter.ToMs?.ToString(CultureInfo.InvariantCulture),
        ["buyPhase"] = filter.BuyPhase?.ToString(),
        ["hasPosition"] = filter.HasPosition?.ToString()
    };
}
