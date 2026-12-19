using Cloud9.Contracts.Replay;

namespace Cloud9.Web.Components.ReplayControls;

internal sealed record ReplayTrailPoint(double X, double Y);

internal sealed record SampledReplayPlayer(
    ReplayPlayer Player,
    bool IsInterpolated,
    bool IsHeldPosition,
    long SampleGapMs,
    IReadOnlyList<ReplayTrailPoint> Trail);

internal readonly record struct ReplayWindow(long StartMs, long EndMs, bool PauseTrimmed)
{
    public long DurationMs => Math.Max(0, EndMs - StartMs);
}

internal static class ReplayFrameSampler
{
    private const long MaxBuyPhaseLeadMs = 45_000;
    private const long MaxInterpolationGapMs = 20_000;
    private const double MaxLinearSpeedUnitsPerSec = 1_450;
    private const long TrailWindowMs = 6_000;

    /// <summary>
    /// Computes the playable round clock window, excluding multi-minute pre-match/tech pauses
    /// and optionally starting right at live round start so round durations reflect real VALORANT play.
    /// </summary>
    public static ReplayWindow ComputeWindow(
        IReadOnlyList<ReplayKeyframe> frames,
        long? liveStartsAtMs,
        long rawDurationMs,
        bool includeBuyPhase)
    {
        var endMs = Math.Max(0, rawDurationMs);
        var liveStart = liveStartsAtMs
            ?? frames.FirstOrDefault(f => f.Phase == ReplayPhase.Live)?.TimeMs;

        if (liveStart is not { } live || live <= 0 || live >= endMs)
        {
            return new ReplayWindow(0, endMs, false);
        }

        if (!includeBuyPhase)
        {
            return new ReplayWindow(live, endMs, live > 60_000);
        }

        var clampedBuyStart = Math.Max(0, live - MaxBuyPhaseLeadMs);
        return new ReplayWindow(clampedBuyStart, endMs, clampedBuyStart > 0);
    }

    public static IReadOnlyList<ReplayPlayer> At(IReadOnlyList<ReplayKeyframe> frames, long time)
    {
        var index = -1;
        // Keyframes follow feed order. Only use the segment active at the requested time.
        for (var candidate = 0; candidate < frames.Count; candidate++)
        {
            if (frames[candidate].TimeMs <= time) index = candidate;
        }
        if (index < 0) return [];

        var current = frames[index];
        return current.Players.Select(player => player with { Position = Position(player, current, index) }).ToArray();

        ReplayPosition? Position(ReplayPlayer player, ReplayKeyframe frame, int frameIndex)
        {
            if (player is not { Alive: true, Position: { } sample }) return null;
            var sampleTime = frame.TimeMs - (long)(frame.Source.Cursor.OccurredAt - sample.LastChangedAt.OccurredAt).TotalMilliseconds;
            var startIndex = frameIndex;
            while (startIndex > 0 && frames[startIndex - 1].Segment == frame.Segment) startIndex--;
            if (sampleTime < frames[startIndex].TimeMs) return null;
            if (sampleTime == time) return sample;
            if (sampleTime > time || time - sampleTime > 1500) return null;

            for (var nextIndex = frameIndex + 1; nextIndex < frames.Count; nextIndex++)
            {
                var next = frames[nextIndex];
                if (frame.Segment != next.Segment) return null;
                var nextPlayer = next.Players.FirstOrDefault(item => item.Id == player.Id);
                if (nextPlayer is not { Alive: true, Position: { } target }) return null;
                if (target.LastChangedAt == sample.LastChangedAt) continue;

                var nextTime = next.TimeMs - (long)(next.Source.Cursor.OccurredAt - target.LastChangedAt.OccurredAt).TotalMilliseconds;
                var span = nextTime - sampleTime;
                if (span is <= 0 or > 1500 || nextTime < time) return null;
                var fraction = (double)(time - sampleTime) / span;
                return sample with { X = double.Lerp(sample.X, target.X, fraction), Y = double.Lerp(sample.Y, target.Y, fraction) };
            }
            return null;
        }
    }

    /// <summary>
    /// Samples all players at the requested timestamp for smooth 2D replay visualization.
    /// Smoothly interpolates across sparse event-driven GRID gaps without freeze-and-teleport
    /// artifacts, while holding instead of gliding through impossible teleports (e.g. Omen ult).
    /// </summary>
    public static IReadOnlyList<SampledReplayPlayer> AtSmooth(IReadOnlyList<ReplayKeyframe> frames, long time)
    {
        var index = -1;
        for (var candidate = 0; candidate < frames.Count; candidate++)
        {
            if (frames[candidate].TimeMs <= time) index = candidate;
        }
        if (index < 0) return [];

        var current = frames[index];
        var result = new List<SampledReplayPlayer>(current.Players.Count);
        foreach (var player in current.Players)
        {
            if (player is not { Alive: true })
            {
                result.Add(new(player with { Position = null }, false, false, 0, []));
                continue;
            }

            if (player.Position is not { } sample)
            {
                result.Add(new(player, false, false, 0, []));
                continue;
            }

            var sampleTime = SampleTimeOf(current, sample);
            var interpolated = false;
            var held = false;
            long gapMs = 0;
            ReplayPosition resolved = sample;

            if (sampleTime <= time)
            {
                var foundNext = false;
                for (var nextIndex = index + 1; nextIndex < frames.Count; nextIndex++)
                {
                    var next = frames[nextIndex];
                    if (next.Segment != current.Segment) break;
                    var nextPlayer = next.Players.FirstOrDefault(item => item.Id == player.Id);
                    if (nextPlayer is not { Alive: true, Position: { } target }) break;
                    if (target.LastChangedAt == sample.LastChangedAt) continue;

                    var nextTime = SampleTimeOf(next, target);
                    var span = nextTime - sampleTime;
                    if (span > 0 && nextTime >= time)
                    {
                        gapMs = span;
                        var dist = double.Sqrt(Math.Pow(target.X - sample.X, 2) + Math.Pow(target.Y - sample.Y, 2));
                        var speed = dist / (span / 1000.0);
                        var isTeleport = span > 500 && speed > MaxLinearSpeedUnitsPerSec && dist > 1200;

                        if (span <= MaxInterpolationGapMs && !isTeleport)
                        {
                            var fraction = Math.Clamp((double)(time - sampleTime) / span, 0, 1);
                            resolved = sample with
                            {
                                X = double.Lerp(sample.X, target.X, fraction),
                                Y = double.Lerp(sample.Y, target.Y, fraction)
                            };
                            interpolated = fraction is > 0 and < 1;
                            foundNext = true;
                        }
                    }
                    break;
                }

                if (!foundNext && time - sampleTime > 1500)
                {
                    held = true;
                }
            }

            var trail = BuildTrail(frames, index, current.Segment, player.Id, time, resolved);
            result.Add(new(player with { Position = resolved }, interpolated, held, gapMs, trail));
        }

        return result;
    }

    private static IReadOnlyList<ReplayTrailPoint> BuildTrail(
        IReadOnlyList<ReplayKeyframe> frames,
        int currentIndex,
        int segment,
        string playerId,
        long time,
        ReplayPosition currentPos)
    {
        var points = new List<ReplayTrailPoint>();
        var cutoff = time - TrailWindowMs;
        ReplayCursor? lastCursor = null;

        for (var i = currentIndex; i >= 0; i--)
        {
            var frame = frames[i];
            if (frame.Segment != segment) break;
            var p = frame.Players.FirstOrDefault(item => item.Id == playerId);
            if (p is not { Alive: true, Position: { } pos }) break;
            if (lastCursor == pos.LastChangedAt) continue;
            lastCursor = pos.LastChangedAt;

            var sTime = SampleTimeOf(frame, pos);
            if (sTime > time) continue;
            if (sTime < cutoff) break;

            if (double.Sqrt(Math.Pow(pos.X - currentPos.X, 2) + Math.Pow(pos.Y - currentPos.Y, 2)) > 60 || points.Count > 0)
            {
                points.Add(new ReplayTrailPoint(pos.X, pos.Y));
            }
            if (points.Count >= 5) break;
        }

        if (points.Count == 0) return [];
        points.Reverse();
        points.Add(new ReplayTrailPoint(currentPos.X, currentPos.Y));
        return points.Count >= 2 ? points : [];
    }

    private static long SampleTimeOf(ReplayKeyframe frame, ReplayPosition pos) =>
        frame.TimeMs - (long)(frame.Source.Cursor.OccurredAt - pos.LastChangedAt.OccurredAt).TotalMilliseconds;
}
