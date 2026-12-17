using System.Collections.Immutable;

namespace Cloud9.Grid;

internal sealed record GridRoundSummary(
    string RoundId, int? RoundNumber, DateTimeOffset StartedAt, DateTimeOffset? LiveStartedAt,
    DateTimeOffset? EndedAt, string? WinnerTeamId, int KillCount, int CastCount);

internal sealed record GridExtractedRound(
    string SeriesId,
    string GameId,
    string? Map,
    string RoundId,
    int? RoundNumber,
    GridEventReference Started,
    GridEventReference? LiveStarted,
    GridEventReference? Ended,
    string? WinnerTeamId,
    ImmutableArray<GridKill> Kills,
    ImmutableArray<GridAbilityCast> Casts,
    int Session,
    bool? SessionValid,
    bool SessionFinished,
    ImmutableArray<GridRoundPlayer> Players);

internal sealed record GridRoundPlayer(string Id, string? Name, string? TeamId, string? Side, string? Agent);

internal readonly record struct GridEventReference(string Id, GridEventCursor Cursor);

internal sealed record GridKill(
    GridEventReference Source,
    string Type,
    GridEventPlayer? Killer,
    GridEventPlayer? Victim,
    string? WeaponId);

internal sealed record GridAbilityCast(
    GridEventReference Source,
    GridEventPlayer? Caster,
    string? AbilityId,
    string? AbilityName,
    GridRoundPhase Phase);

internal sealed record GridEventPlayer(
    string Id,
    string? Name,
    string? TeamId,
    string? Agent,
    GridEventPosition? Position,
    string? Side);

internal readonly record struct GridEventPosition(double X, double Y);
