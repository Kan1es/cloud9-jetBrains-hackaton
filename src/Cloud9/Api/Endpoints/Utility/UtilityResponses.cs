using Cloud9.Ingestion.Abilities;

namespace Cloud9.Api.Endpoints.Utility;

public sealed record UtilityCluster(string Id, string Map, string? Agent, string? AbilityId, CastPosition Centroid,
    CastDirection? View, long CastCount, long RoundCount);

public sealed record UtilityHistoryExample(UtilityCast Cast, string SourceRoundUrl);
