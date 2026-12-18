using Cloud9.Analytics.AntiStrat;
using Cloud9.Analytics.Classification;

static void Check(bool success, string scenario)
{
    if (!success) throw new Exception(scenario);
}

var baseline = new Insight("a", 2, 3, .5, 1);
Check(baseline.Score.HasValue, "inclusive cutoffs");
Check((baseline with { Eligible = 2 }).Score is null, "small sample");
Check((baseline with { Quality = .499 }).Score is null, "low quality");
Check((baseline with { Eligible = 0 }).Score is null, "missing sample");
Check(Insight.Rank([baseline with { Id = "b" }, baseline, baseline with { Id = "c", Quality = 1 }])
    .Select(item => item.Id).SequenceEqual(["c", "a", "b"]), "stable score order");
foreach (var threat in Enum.GetValues<Threat>())
{
    Check(CounterRules.Suggest(threat, baseline, ["round1"])?.Threat == threat, "typed response");
    Check(CounterRules.Suggest(threat, baseline, []) is null, "missing evidence");
    Check(CounterRules.Suggest(threat, baseline with { Eligible = 2 }, ["r"]) is null, "small sample");
    Check(CounterRules.Suggest(threat, baseline with { Eligible = 6 }, ["r"]) is null, "rare pattern");
}

Check(StrategyRules.Classify(new("A", 25000, [])) == Pattern.FastA, "Fast A boundary");
Check(StrategyRules.Classify(new("B", 19000, [])) == Pattern.FastB, "Fast B");
Check(StrategyRules.Classify(new("A", 55000, [])) == Pattern.LateExecute, "Late boundary");
Check(StrategyRules.Classify(new(null, null, [])) == Pattern.Unknown, "No plant");
Check(StrategyRules.Classify(new("B", 30000, [new("p","b-main",21000), new("q","b-market",25000)]))
    == Pattern.Split, "Two lanes");
Check(StrategyRules.Classify(new("B", 30000, [new("p","b-main",21000), new("p","b-market",25000)]))
    == Pattern.Unknown, "One player cannot split");

var clock = new Cloud9.Components.Replay.ReplayClock([0, 1000, 3000]);
clock.Seek(-2);
clock.Next();
Check(clock.Time == 1000, "seek to next marker");
clock.Speed = 2;
clock.Advance(100);
Check(clock.Time == 1200, "double speed");
clock.Previous();
Check(clock.Time == 1000, "previous event");
clock.Advance(5000);
clock.Next();
Check(clock.Time == 3000, "stop at end");

var query = new RoundFeature("A", 20000, [new("p", "a-main", 10000)]);
var candidates = new Dictionary<string, RoundFeature>
{
    ["query"] = query, ["b"] = query, ["a"] = query, ["missing"] = new(null, null, []),
    ["partial"] = new("A", null, []), ["near"] = query with { AttackPlantMs = 25000 }
};
var ranked = RoundSimilarity.Search("query", query, candidates).ToArray();
Check(ranked.Select(r => r.Id).SequenceEqual(["a", "b", "near", "partial"]), "normalized ranking and ties");
Check(ranked[0].Score == 1 && ranked[^1].ComparedFeatures == 1, "coverage");
Check(!RoundSimilarity.Search("missing", candidates["missing"], candidates).Any(), "unavailable query");
