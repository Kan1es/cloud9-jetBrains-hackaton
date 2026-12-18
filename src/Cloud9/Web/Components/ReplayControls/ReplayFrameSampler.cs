using Cloud9.Contracts.Replay;

namespace Cloud9.Web.Components.ReplayControls;

internal sealed record SampledReplayPlayer(ReplayPlayer Player, bool IsInterpolated, bool IsHeldPosition);

internal static class ReplayFrameSampler
{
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
    /// Samples all players at the requested timestamp for smooth 2D replay visualization,
    /// interpolating across gaps up to 6000 ms and retaining the last known position when a player holds an angle.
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
                result.Add(new(player with { Position = null }, false, false));
                continue;
            }

            if (player.Position is not { } sample)
            {
                result.Add(new(player, false, false));
                continue;
            }

            var sampleTime = current.TimeMs - (long)(current.Source.Cursor.OccurredAt - sample.LastChangedAt.OccurredAt).TotalMilliseconds;
            var interpolated = false;
            var held = false;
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

                    var nextTime = next.TimeMs - (long)(next.Source.Cursor.OccurredAt - target.LastChangedAt.OccurredAt).TotalMilliseconds;
                    var span = nextTime - sampleTime;
                    if (span is > 0 and <= 6000 && nextTime >= time)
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
                    break;
                }

                if (!foundNext && time - sampleTime > 1500)
                {
                    held = true;
                }
            }

            result.Add(new(player with { Position = resolved }, interpolated, held));
        }

        return result;
    }
}
