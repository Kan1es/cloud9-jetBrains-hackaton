using Cloud9.Grid;

namespace Cloud9.Analytics.Strategies.Features;

internal sealed record RoundFeatures(GridExtractedRound Round, long? LiveDurationMs,
    RoundStateFeatures? AtStart, RoundStateFeatures? AtLiveStart, RoundStateFeatures? AtEnd,
    IReadOnlyList<TimedRoundKill> Kills, IReadOnlyList<TimedRoundCast> Casts, RoundPlant? FirstPlant)
{
    public IReadOnlyList<RoundPositionObservation> StrategyPositions { get; init; } = [];

    public TimedRoundKill? FirstEnemyKill => Kills.FirstOrDefault(kill => kill.AfterFreezeTime == true
        && kill.Event.Type == "player-killed-player");
}

internal sealed record RoundStateFeatures(GridEventReference Source, GridRoundPhase Phase, GridSpikeStatus Spike,
    IReadOnlyList<RoundTeamFeatures> Teams, IReadOnlyList<RoundPlayerFeatures> Players);

internal sealed record RoundTeamFeatures(string TeamId, string? Side, int? Score);
internal sealed record RoundPlayerFeatures(string PlayerId, string? TeamId, string? Agent, bool? Alive,
    double? Health, GridPlayerPosition? LastKnownPosition);

internal sealed record TimedRoundKill(GridKill Event, long? RoundTimeMs, bool? AfterFreezeTime);
internal sealed record TimedRoundCast(GridAbilityCast Event, long? RoundTimeMs, bool? AfterFreezeTime);
internal sealed record RoundPlant(GridEventReference Source, long? RoundTimeMs, string? PlayerId, string? TeamId,
    GridEventPosition? Position);
internal sealed record RoundPositionObservation(GridEventReference Source, string PlayerId, string TeamId,
    GridEventPosition Position);
