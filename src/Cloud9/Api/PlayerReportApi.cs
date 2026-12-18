using Cloud9.AI;
using Cloud9.Analytics.Operator.Tracking;
using Cloud9.Analytics.Players.Advanced;
using Cloud9.Analytics.Players.Performance;
using Cloud9.Analytics.Replay.Cache;
using Cloud9.Analytics.Replay.Frames;
using Cloud9.Analytics.Reports;
using Cloud9.Analytics.Reports.HistoricalCounters;
using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Strategies.Drift;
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
        services.AddSingleton<HistoricalCounterService>();
        services.AddSingleton<ReplayFrameGenerator>();
        services.AddSingleton<ReplayFrameCache>();
        services.AddSingleton<StrategyAggregationService>();
        services.AddSingleton<StrategyDriftService>();
        services.AddSingleton<ZoneMappingService>();
        services.AddOptions<LocalScoutingOptions>().BindConfiguration("ScoutingAI");
        services.AddHttpClient<OllamaEvidenceModel>(http =>
        {
            http.BaseAddress = new Uri("http://127.0.0.1:11434/");
            http.Timeout = TimeSpan.FromSeconds(10);
            http.MaxResponseContentBufferSize = 32 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
        services.AddTransient<EvidenceRecommendationService>();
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
