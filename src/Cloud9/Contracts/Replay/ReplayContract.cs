namespace Cloud9.Contracts.Replay;

public readonly record struct ReplayRoundKey(string SeriesId, int Session, string GameId, string RoundId);

public readonly record struct ReplayCursor(long SequenceNumber, int EventIndex, DateTimeOffset OccurredAt, int Session);

public readonly record struct ReplaySource(string Id, ReplayCursor Cursor);

public enum ReplayPhase
{
    FreezeTime = 0,
    Live = 1,
    PostRound = 2,
    Finished = 3
}

public enum ReplaySpike
{
    NotPlanted = 0,
    Planted = 1,
    Defused = 2,
    Exploded = 3
}

public sealed record ReplayPosition(double X, double Y, ReplayCursor LastChangedAt);

public sealed record ReplayPlayer(string Id, string? TeamId, string? Agent, bool? Alive, double? Health,
    ReplayPosition? Position);

public sealed record ReplayKeyframe(ReplaySource Source, long TimeMs, ReplayPhase Phase, ReplaySpike Spike,
    int Segment, IReadOnlyList<ReplayPlayer> Players);

public sealed record ReplayTimelineEvent(ReplaySource Source, long TimeMs, string Type, string? ActorId, string? TargetId);

public sealed record ReplayRoundSummary(ReplayRoundKey Key, string? Map, int? RoundNumber, DateTimeOffset StartsAt,
    long DurationMs, string? WinnerTeamId);

public sealed record ReplayRoundResponse<T>(ReplayRoundKey Key, string? Map, int? RoundNumber, long? LiveStartsAtMs,
    IReadOnlyList<T> Items);
