using Cloud9.Analytics.Strategies.Aggregation;
using Cloud9.Analytics.Strategies.Zones;
using Cloud9.Components.Maps;

namespace Cloud9.Analytics.Classification.Rules;

internal static class TacticalStrategyClassifier
{
    private const long FastWindowMs = 25_000;
    private const long LateWindowMs = 55_000;
    private const long ApproachWindowMs = 10_000;
    private const long MaxApproachSeparationMs = 4_000;

    public static ZoneMappingService Zones { get; } = new(CreateAscentZones());

    public static StrategyObservation? Classify(StrategyRoundContext round)
    {
        if (round.Side != "attacker" || round.Features.FirstPlant is not { RoundTimeMs: >= 0 } plant
            || plant.TeamId != round.TeamId)
        {
            return null;
        }

        var lanes = round.PlantZone switch
        {
            "site-a" => ("a-main", "a-short"),
            "site-b" => ("b-main", "b-market"),
            _ => ((string?)null, (string?)null)
        };
        if (lanes.Item1 is not null)
        {
            var approach = round.Features.StrategyPositions.Where(sample => sample.TeamId == round.TeamId
                    && (plant.Source.Cursor.OccurredAt - sample.Source.Cursor.OccurredAt).TotalMilliseconds is >= 0 and <= ApproachWindowMs)
                .Select(sample => (Sample: sample, Zone: Zones.FindZone(round.Features.Round.Map, sample.Position)))
                .Where(item => item.Zone == lanes.Item1 || item.Zone == lanes.Item2)
                .Reverse().DistinctBy(item => item.Sample.PlayerId).ToArray();
            var pair = (from main in approach where main.Zone == lanes.Item1
                from alternate in approach where alternate.Zone == lanes.Item2
                where Math.Abs((main.Sample.Source.Cursor.OccurredAt - alternate.Sample.Source.Cursor.OccurredAt).TotalMilliseconds)
                    <= MaxApproachSeparationMs
                select (Main: main.Sample, Alternate: alternate.Sample)).FirstOrDefault();
            if (pair.Main is not null)
            {
                return new("split", plant.RoundTimeMs, [plant.Source.Id, pair.Main.Source.Id, pair.Alternate.Source.Id]);
            }
        }

        var strategy = (plant.RoundTimeMs, round.PlantZone) switch
        {
            (<= FastWindowMs, "site-a") => "fast-a",
            (<= FastWindowMs, "site-b") => "fast-b",
            (>= LateWindowMs, _) => "late-execute",
            _ => null
        };
        return strategy is null ? null : new(strategy, plant.RoundTimeMs, [plant.Source.Id]);
    }

    private static IEnumerable<MapZone> CreateAscentZones()
    {
        var map = ValorantMapCatalog.All["ascent"];
        foreach (var (label, id, halfWidth, halfHeight) in new (string, string, int, int)[]
        {
            ("A", "site-a", 950, 850), ("B", "site-b", 950, 850),
            ("A Main", "a-main", 650, 700), ("Catwalk", "a-short", 600, 650),
            ("B Main", "b-main", 700, 650), ("Market", "b-market", 650, 650)
        })
        {
            var point = map.Callouts!.Single(callout => callout.Label == label);
            var x = point.WorldX;
            var y = point.WorldY;
            yield return new(map.Id, id, [new(x - halfWidth, y - halfHeight), new(x + halfWidth, y - halfHeight),
                new(x + halfWidth, y + halfHeight), new(x - halfWidth, y + halfHeight)]);
        }
    }
}
