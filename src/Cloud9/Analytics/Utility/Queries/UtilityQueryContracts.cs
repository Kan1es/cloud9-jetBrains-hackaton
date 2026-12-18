namespace Cloud9.Analytics.Utility.Queries;

public sealed record UtilityFilter
{
    public string? SeriesId { get; init; }
    public int? Session { get; init; }
    public string? GameId { get; init; }
    public string? RoundId { get; init; }
    public string? Map { get; init; }
    public string? TeamId { get; init; }
    public string? PlayerId { get; init; }
    public string? Agent { get; init; }
    public string? AbilityId { get; init; }
    public string? Side { get; init; }
    public string? Quality { get; init; }
    public int? FromMs { get; init; }
    public int? ToMs { get; init; }
    public bool? BuyPhase { get; init; }
    public bool? HasPosition { get; init; }
}

public sealed record UtilityPage<T>(IReadOnlyList<T> Items, int Limit, int Offset, bool HasMore);
public sealed record UtilityAbility(string AbilityId, string? Name, string? Agent, string? Slot, long CastCount);
public sealed record UtilityUsage(long EligibleRounds, long RoundsWithCasts, long CastCount)
{
    public double Frequency => EligibleRounds == 0 ? 0 : (double)RoundsWithCasts / EligibleRounds;
}
public sealed record UtilityTimingBucket(long StartMs, long EndMs, long CastCount);
