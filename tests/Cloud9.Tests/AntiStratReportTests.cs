using Cloud9.Analytics.Operator.Tracking;
using Cloud9.Analytics.Reports;
using Cloud9.Analytics.Strategies.Features;
using Cloud9.Grid;
using Cloud9.Infrastructure.Evidence;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class AntiStratReportTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AggregatesVerifiedEvidenceAndRecommendsOnlyWithEnoughRounds(bool repeats)
    {
        using var fixture = new GridFixture();
        var game = Entity("game", "g", new { map = new { name = "ascent" } });
        var first = Entity("round", "r1");
        var second = Entity("round", "r2");
        var third = Entity("round", "r3");
        var player = Entity("player", "p", new { teamId = "a" });
        var enemy = Entity("player", "q", new { teamId = "b" });
        var flash = Entity("ability", "flash");
        object[] repeatedEvents = repeats
            ? [Packet(12, 12, "player-used-ability", "cast-r2", player, flash),
                Packet(13, 13, "player-pickedUp-item", "pickup-r2", player, Entity("item", "operator"))]
            : [];
        fixture.Write("events_42_grid.jsonl.zst",
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "start", game, first),
            Packet(3, 3, "round-ended-freezetime", "live", first, state: Roster),
            Packet(4, 4, "player-used-ability", "cast-1", player, flash),
            Packet(5, 5, "player-used-ability", "cast-2", player, flash),
            Packet(6, 6, "player-pickedUp-item", "pickup", player, Entity("item", "operator")),
            Packet(7, 7, "player-killed-player", "opening", player, enemy),
            Packet(8, 8, "team-completed-plantBomb", "plant", Entity("team", "a")),
            Packet(9, 9, "game-ended-round", "end", game, first),
            Packet(10, 10, "game-started-round", "start-2", game, second),
            Packet(11, 11, "round-ended-freezetime", "live-2", second, state: Roster),
            ..repeatedEvents,
            Packet(14, 14, "game-ended-round", "end-2", game, second),
            Packet(15, 15, "game-started-round", "start-3", game, third),
            Packet(16, 16, "round-ended-freezetime", "live-3", third, state: Roster),
            Packet(17, 17, "game-ended-round", "end-3", game, third),
            Packet(18, 18, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(19, 19, "grid-ended-feed", "close")
        ]);
        var replay = new GridReplayReader(fixture.Extractor, fixture.Options);
        var extractor = new RoundFeatureExtractor(fixture.Extractor, fixture.Reconstructor);
        var tracker = new OperatorWeaponTracker(fixture.Reader);
        var evidence = new PatternEvidenceService(replay, fixture.Reconstructor);
        var service = new AntiStratReportService(replay, extractor, tracker, evidence);
        var report = await service.BuildAsync("42", "a", "ASCENT");
        Assert.True(report.UsesRankingEngine);
        Assert.True(report.UsesRulesEngine);
        Assert.Equal(4, report.Insights.Count);
        Assert.All(report.Coverage, item => Assert.Equal(3, item.EligibleRounds));
        Assert.Equal(1, Assert.Single(report.Coverage, item => item.Section == ReportSection.Strategy).RoundsWithEvidence);
        var utility = Assert.Single(report.Insights, insight => insight.Section == ReportSection.Utility);
        Assert.Equal((repeats ? 2 : 1) / 3.0, utility.Frequency);
        string[] castIds = repeats ? ["cast-1", "cast-2", "cast-r2"] : ["cast-1", "cast-2"];
        Assert.Equal(castIds, utility.Evidence.Select(item => item.Id.EventId));
        Assert.All(report.Insights.SelectMany(item => item.Evidence), item =>
            Assert.StartsWith($"/api/replay/42/1/g/{item.Id.Round.RoundId}/", item.ReplayUrl));
        if (repeats)
        {
            Assert.Equal(ReportSection.Operator, report.Insights[0].Section);
            Assert.Collection(report.Recommendations,
                item => Assert.Equal(new[] { "pickup", "pickup-r2" }, item.Evidence.Select(id => id.EventId)),
                item => Assert.Equal(new[] { "cast-1", "cast-r2" }, item.Evidence.Select(id => id.EventId)));
        }
        else
        {
            Assert.Empty(report.Recommendations);
        }
        var empty = await service.BuildAsync("404", "a");
        Assert.Empty(empty.Insights);
        Assert.Empty(empty.Recommendations);
        Assert.All(empty.Coverage, item => Assert.Equal(0, item.EligibleRounds));

        var fallback = await new AntiStratReportService(replay, extractor, tracker, evidence, null, null).BuildAsync("42", "a");
        Assert.False(fallback.UsesRankingEngine);
        Assert.False(fallback.UsesRulesEngine);
        Assert.Empty(fallback.Recommendations);
        Assert.Equal(report.Insights.Count, fallback.Insights.Count);

        var configured = new AntiStratReportService(replay, extractor, tracker, evidence, new TestRanker(), new TestRules());
        var withEngines = await configured.BuildAsync("42", "a");
        Assert.Equal(ReportSection.Operator, withEngines.Insights[0].Section);
        Assert.Equal("Watch the opening angle", Assert.Single(withEngines.Recommendations).Text);
    }

    private static object Roster => new
    {
        games = new[] { new { id = "g", teams = new[]
        {
            new { id = "a", players = new[] { new { id = "p" } } },
            new { id = "b", players = new[] { new { id = "q" } } }
        } } }
    };

    private sealed class TestRanker : IReportInsightRanker
    {
        public double? Score(ReportInsight insight) => insight.Section == ReportSection.Operator ? 1 : null;
    }

    private sealed class TestRules : IReportCounterRules
    {
        public IEnumerable<ReportRecommendation> Recommend(IReadOnlyList<ReportInsight> insights)
        {
            var id = insights[0].Evidence[0].Id;
            yield return new("Watch the opening angle", [id]);
            yield return new("Unverified", [id with { EventId = "missing" }]);
        }
    }
}
