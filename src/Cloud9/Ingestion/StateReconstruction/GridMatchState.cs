using System.Collections.Immutable;

namespace Cloud9.Grid;

internal readonly record struct GridEventCursor(long SequenceNumber, int EventIndex, DateTimeOffset OccurredAt, int Session = 1);

internal sealed record GridMatchState(
    string SeriesId,
    bool SeriesFinished,
    ImmutableDictionary<string, GridTeamState> SeriesTeams,
    GridEventCursor Cursor,
    string EventId,
    string EventType,
    string? ActorId,
    string? TargetId,
    GridGameState? Game,
    GridRoundState? Round,
    string? ReversedEventId,
    GridSessionResult? SessionResult);

internal sealed record GridSessionResult(bool? Valid, bool Finished, bool FeedEnded, IReadOnlyList<string> Warnings);

internal sealed record GridGameState(string Id)
{
    public int? Number { get; init; }
    public string? Map { get; init; }
    public bool Finished { get; init; }
    public ImmutableDictionary<string, GridTeamState> Teams { get; init; } =
        ImmutableDictionary<string, GridTeamState>.Empty;
    public ImmutableDictionary<string, GridPlayerState> Players { get; init; } =
        ImmutableDictionary<string, GridPlayerState>.Empty;
}

internal sealed record GridTeamState(string Id)
{
    public string? Name { get; init; }
    public int? Score { get; init; }
    public string? Side { get; init; }
    public bool? Won { get; init; }
}

internal sealed record GridPlayerState(string Id)
{
    public string? Name { get; init; }
    public string? TeamId { get; init; }
    public string? Agent { get; init; }
    public bool? Alive { get; init; }
    public double? Health { get; init; }
    public GridPlayerPosition? LastKnownPosition { get; init; }
}

internal sealed record GridPlayerPosition(double X, double Y, GridEventCursor LastChangedAt);

internal sealed record GridRoundState(
    string Id,
    int? Number,
    GridRoundPhase Phase = GridRoundPhase.FreezeTime,
    GridSpikeStatus Spike = GridSpikeStatus.NotPlanted,
    string? WinnerTeamId = null);

internal enum GridRoundPhase { FreezeTime, Live, PostRound, Finished }
internal enum GridSpikeStatus { NotPlanted, Planted, Defused, Exploded }
