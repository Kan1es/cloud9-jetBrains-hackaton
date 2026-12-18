namespace Cloud9.Ingestion.Abilities;

public sealed record UtilityCast(
    string Id, string SeriesId, int Session, string GameId, string? RoundId, int? RoundNumber, string? Map,
    string? TeamId, string? PlayerId, string? PlayerName, string? Agent, string? Side, string? AbilityId,
    string? AbilityName, string? Slot, int? ChargesConsumed, DateTimeOffset OccurredAt, long? RoundTimeMs,
    bool? BuyPhase, string Quality, string PositionSource, bool IsEstimatedPosition,
    CastPosition? Position, CastDirection? View, string? GridEventId, long? SequenceNumber, int? EventIndex,
    long? SupplementSourceLine);

public sealed record CastPosition(double X, double Y, double? Z);
public sealed record CastDirection(double X, double Y, double Z);

public sealed record UtilityRound(
    string SeriesId, int Session, string GameId, string RoundId, int? RoundNumber, string? Map,
    DateTimeOffset StartedAt, DateTimeOffset? LiveStartedAt, DateTimeOffset EndedAt, string? WinnerTeamId);

internal sealed record UtilityRoundPlayer(
    string SeriesId, int Session, string GameId, string RoundId, string PlayerId, string? PlayerName,
    string? TeamId, string? Side, string? Agent);

internal sealed record UtilitySeries(
    string SeriesId, IReadOnlyList<UtilityRound> Rounds, IReadOnlyList<UtilityRoundPlayer> RoundPlayers,
    IReadOnlyList<UtilityCast> Casts);
