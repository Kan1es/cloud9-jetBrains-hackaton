using Cloud9.Analytics.Operator.Tracking;
using Cloud9.Analytics.Players.Advanced;
using Cloud9.Analytics.Players.Performance;
using Cloud9.Analytics.Replay.Frames;
using Cloud9.Analytics.Reports;
using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Strategies.Features;
using Cloud9.Analytics.Strategies.Zones;
using Cloud9.Api.Endpoints.Players;
using Cloud9.Api.Endpoints.Replay;
using Cloud9.Api.Endpoints.Reports;
using Cloud9.Api.Endpoints.Strategies;
using Cloud9.Infrastructure.Evidence;

namespace Cloud9.Api;

internal static class PlayerReportApi
{
    public static void AddPlayerReportAnalytics(this IServiceCollection services)
    {
        services.AddSingleton<RoundFeatureExtractor>();
        services.AddSingleton<OperatorWeaponTracker>();
        services.AddSingleton<PlayerPerformanceService>();
        services.AddSingleton<TradeClutchService>();
        services.AddSingleton<PatternEvidenceService>();
        services.AddSingleton<AntiStratReportService>();
        services.AddSingleton<ReplayFrameGenerator>();
        services.AddSingleton<StrategyAggregationService>();
        services.AddSingleton<ZoneMappingService>();
    }

    public static void MapPlayerReportAnalytics(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPlayerAnalyticsEndpoints();
        endpoints.MapScoutingReportEndpoints();
        endpoints.MapPatternEvidenceEndpoints();
        endpoints.MapReplayRoundEndpoints();
        endpoints.MapStrategyEndpoints();
    }
}
