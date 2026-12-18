using Cloud9.Grid;

namespace Cloud9.Analytics.Replay.Frames;

internal readonly record struct ReplayRoundKey(string SeriesId, int Session, string GameId, string RoundId);
internal sealed record ReplayPlayer(string Id, string? TeamId, string? Agent, bool? Alive, double? Health,
    GridPlayerPosition? Position);
internal sealed record ReplayKeyframe(GridEventReference Source, long TimeMs, GridRoundPhase Phase, GridSpikeStatus Spike,
    int Segment, IReadOnlyList<ReplayPlayer> Players);
internal sealed record ReplayTimelineEvent(GridEventReference Source, long TimeMs, string Type, string? ActorId, string? TargetId);
internal sealed record RoundReplay(ReplayRoundKey Key, string? Map, int? RoundNumber, long? LiveStartsAtMs,
    IReadOnlyList<ReplayKeyframe> Keyframes, IReadOnlyList<ReplayTimelineEvent> Timeline);

internal sealed class ReplayFrameGenerator(GridReplayReader replay, GridMatchReconstructor reconstructor)
{
    private const long MaximumInterpolationGapMs = 1500;

    public async Task<RoundReplay?> ReadAsync(ReplayRoundKey key, CancellationToken token = default)
    {
        if (replay.FindFeed(key.SeriesId) is not { } path)
        {
            return null;
        }

        await foreach (var round in replay.ReadGameRoundsAsync(path, key.SeriesId, key.GameId, token))
        {
            if (round.Session == key.Session && round.RoundId == key.RoundId
                && round.SessionValid != false && round.Ended is not null)
            {
                return await BuildAsync(path, key, round, token);
            }
        }
        return null;
    }

    public static GridEventPosition? PositionAt(RoundReplay replay, string playerId, long timeMs)
    {
        GridPlayerPosition? previous = null;
        int? segment = null;
        GridEventPosition? exact = null;
        foreach (var frame in replay.Keyframes)
        {
            if (segment != frame.Segment)
            {
                if (frame.TimeMs > timeMs) return exact;
                previous = null;
                exact = null;
                segment = frame.Segment;
            }
            var player = frame.Players.FirstOrDefault(player => player.Id == playerId);
            if (player is not { Alive: true, Position: { } sample })
            {
                if (frame.TimeMs > timeMs) return exact;
                previous = null;
                exact = null;
                continue;
            }
            if (sample.LastChangedAt != frame.Source.Cursor)
            {
                continue;
            }
            if (frame.TimeMs <= timeMs)
            {
                previous = sample;
                exact = frame.TimeMs == timeMs ? new(sample.X, sample.Y) : null;
                continue;
            }
            if (exact is not null || previous is null)
            {
                return exact;
            }

            var duration = (sample.LastChangedAt.OccurredAt - previous.LastChangedAt.OccurredAt).TotalMilliseconds;
            if (duration is <= 0 or > MaximumInterpolationGapMs)
            {
                return null;
            }
            var progress = (duration - (frame.TimeMs - timeMs)) / duration;
            return new(double.Lerp(previous.X, sample.X, progress), double.Lerp(previous.Y, sample.Y, progress));
        }
        return exact;
    }

    private async Task<RoundReplay> BuildAsync(string path, ReplayRoundKey key, GridExtractedRound round, CancellationToken token)
    {
        var states = new List<GridMatchState>();
        var reversed = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var state in reconstructor.ReadAsync(path, token))
        {
            if (state.Cursor.Session > key.Session) break;
            if (state.Cursor.Session != key.Session) continue;
            if (state.ReversedEventId is { } id) reversed.Add(id);
            if (state.Game?.Id == key.GameId && state.Round?.Id == key.RoundId
                && Compare(state.Cursor, round.Started.Cursor) >= 0
                && Compare(state.Cursor, round.Ended!.Value.Cursor) <= 0)
            {
                states.Add(state);
            }
        }

        var discarded = states.Where(state => reversed.Contains(state.EventId) || state.ReversedEventId is not null)
            .Select(state => state.Cursor).ToHashSet();
        var frames = new List<ReplayKeyframe>();
        var timeline = new List<ReplayTimelineEvent>();
        var segment = 0;
        foreach (var state in states)
        {
            token.ThrowIfCancellationRequested();
            if (discarded.Contains(state.Cursor))
            {
                segment++;
                continue;
            }
            var source = new GridEventReference(state.EventId, state.Cursor);
            var time = TimeMs(round, state.Cursor);
            var phase = state.Round!.Phase;
            var spike = state.Round.Spike;
            var players = state.Game!.Players.Values.OrderBy(player => player.Id, StringComparer.Ordinal)
                .Select(player => new ReplayPlayer(player.Id, player.TeamId, player.Agent, player.Alive, player.Health,
                    player.LastKnownPosition is { } position && player.Alive != false
                        && Compare(position.LastChangedAt, round.Started.Cursor) >= 0 && !discarded.Contains(position.LastChangedAt)
                        ? position : null)).ToArray();
            var isTimeline = IsTimelineEvent(state.EventType);
            if (frames.Count > 0 && time < frames[^1].TimeMs) segment++;
            if (frames.Count == 0 || isTimeline || segment != frames[^1].Segment
                || phase != frames[^1].Phase || spike != frames[^1].Spike || !players.SequenceEqual(frames[^1].Players))
            {
                frames.Add(new(source, time, phase, spike, segment, players));
            }
            if (isTimeline)
            {
                timeline.Add(new(source, time, state.EventType, state.ActorId, state.TargetId));
            }
        }
        return new(key, round.Map, round.RoundNumber, round.LiveStarted is { } live ? TimeMs(round, live.Cursor) : null,
            frames, timeline);
    }

    private static bool IsTimelineEvent(string type) => type is "game-started-round" or "round-ended-freezetime"
        or "game-ended-round" or "team-won-round" or "player-killed-player" or "player-teamkilled-player"
        or "player-selfkilled-player" or "player-used-ability" or "player-completed-plantBomb" or "team-completed-plantBomb"
        or "player-completed-defuseBomb" or "team-completed-defuseBomb" or "player-completed-explodeBomb" or "team-completed-explodeBomb";

    private static long TimeMs(GridExtractedRound round, GridEventCursor cursor) =>
        (long)(cursor.OccurredAt - round.Started.Cursor.OccurredAt).TotalMilliseconds;

    private static int Compare(GridEventCursor first, GridEventCursor second) =>
        (first.SequenceNumber, first.EventIndex).CompareTo((second.SequenceNumber, second.EventIndex));
}
