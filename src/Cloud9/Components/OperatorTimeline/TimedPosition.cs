using Cloud9.Components.Maps;

namespace Cloud9.Components.OperatorTimeline;

internal sealed record TimedPosition(string Round, long TimeMs, TacticalMapPosition? Point, ValorantWorldPosition? World = null)
{
    public int Bucket => (int)Math.Min(TimeMs / 20_000, 3);

    public static TimedPosition[] Demo(string player, string map)
    {
        long[] times = (player, map) switch
        {
            ("Kestrel", "Ascent") => [4000, 9000, 16000, 20000, 27500, 40000, 53000, 60000, 74000],
            ("Kestrel", "Haven") => [8000, 14000, 18000, 33000, 65000],
            ("Echo", "Ascent") => [12000, 31000, 49000],
            ("Echo", "Pearl") => [7000, 23000, 26000, 34000, 45000, 57000, 63000, 71000],
            ("Vale", "Haven") => [5000, 22000, 41000, 59000],
            _ => []
        };
        TacticalMapPosition[] points = [new(.34,.36), new(.48,.44), new(.73,.37), new(.41,.52),
            new(.29,.48), new(.55,.38), new(.62,.54), new(.39,.61), new(.68,.46)];
        return times.Select((time, index) => new TimedPosition($"Round {index + 2}", time,
            points[(index + (player == "Echo" ? 3 : 0)) % points.Length])).ToArray();
    }
}

public sealed record PositionFeed(PositionFeed.Interval[] Intervals)
{
    public sealed record Interval(Possession Possession, Sample[] Samples);
    public sealed record Possession(string RoundId);
    public sealed record Sample(double X, double Y, long? RoundTimeMs);

    internal TimedPosition[] Project(ValorantMapDefinition? map)
    {
        var positions = new List<TimedPosition>();
        foreach (var interval in Intervals)
        {
            foreach (var sample in interval.Samples)
            {
                if (sample.RoundTimeMs is not >= 0) continue;
                var world = new ValorantWorldPosition(sample.X, sample.Y);
                TacticalMapPosition? point = null;
                map?.TryWorldToNormalized(world, false, out point);
                positions.Add(new(interval.Possession.RoundId, sample.RoundTimeMs.Value, point, world));
            }
        }
        return positions.ToArray();
    }
}
