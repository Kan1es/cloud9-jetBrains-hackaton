using Cloud9.Analytics.AntiStrat;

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
