using Cloud9.Analytics.Utility.Queries;
using Cloud9.Ingestion.Abilities;

namespace Cloud9.Api.Endpoints.Utility;

public interface IUtilityClusterProvider
{
    Task<UtilityPage<UtilityCluster>> ListAsync(UtilityFilter filter, int limit, int offset, CancellationToken token);

    Task<UtilityPage<UtilityCast>?> ListExamplesAsync(string clusterId, UtilityFilter filter, int limit, int offset,
        CancellationToken token);
}
