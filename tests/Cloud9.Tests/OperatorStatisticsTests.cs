using Cloud9.Analytics.Operator.Statistics;
using Cloud9.Analytics.Operator.Tracking;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class OperatorStatisticsTests
{
    [Fact]
    public async Task SeparatesPossessionFromConfirmedWeaponsAndCountsOpeningDeathsAtLossBoundary()
    {
        using var fixture = new GridFixture();
        const string file = "statistics.jsonl.zst";
        var game = Entity("game", "g");
        var first = Entity("round", "r1");
        var second = Entity("round", "r2");
        var third = Entity("round", "r3");
        var player = Entity("player", "a");
        var victim = Entity("player", "b");
        var weapon = Entity("item", "operator");
        fixture.Write(file,
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "start-1", game, first, Snapshot(3000, 0, true)),
            Packet(3, 3, "round-ended-freezetime", "live-1", first, state: Snapshot(0, 4700, true), full: true),
            Packet(4, 4, "player-teamkilled-player", "teamkill", victim, Entity("player", "c")),
            Packet(5, 5, "player-killed-player", "unknown-weapon", player, victim),
            Packet(6, 6, "game-ended-round", "end-1", game, first),
            Packet(7, 7, "game-started-round", "start-2", game, second, Snapshot(5000, 0, false)),
            Packet(8, 8, "round-ended-freezetime", "live-2", second, state: Snapshot(null, 5000, false)),
            Packet(9, 9, "player-pickedUp-item", "pickup", player, weapon),
            Packet(10, 10, "player-killed-player", "confirmed", Killer("b", "operator"), player),
            Packet(11, 11, "game-ended-round", "end-2", game, second),
            Packet(12, 12, "game-started-round", "start-3", game, third, Snapshot(9000, 0, false)),
            Packet(13, 13, "player-killed-player", "without-clock", Killer("b", "classic"), player),
            Packet(14, 14, "game-ended-round", "end-3", game, third),
            Packet(15, 15, "tournament-ended-series", "final", state: Result("g", true), full: true),
            Packet(16, 16, "grid-ended-feed", "close")
        ]);

        var service = new OperatorStatisticsService(fixture.Reader, fixture.Extractor, new OperatorWeaponTracker(fixture.Reader));
        var profiles = await service.AnalyzeAsync(file);
        var a = Assert.Single(profiles, profile => profile.PlayerId == "a");
        var b = Assert.Single(profiles, profile => profile.PlayerId == "b");
        Assert.Equal(3, a.ObservedRounds);
        Assert.Equal(2, a.RoundsWithPossession);
        Assert.Equal(3, a.RoundsWithInventorySnapshot);
        Assert.Equal(2, a.OpeningSampleRounds);
        Assert.Equal(1, a.OpeningKillsWhileHolding);
        Assert.Equal(1, a.OpeningDeathsWhileHolding);
        Assert.Null(a.Rounds[2].OpeningDeath);
        Assert.Equal(1, a.EnemyKills);
        Assert.Equal(0, a.KillsWithKnownWeapon);
        Assert.Empty(a.ConfirmedKills);
        Assert.Equal("r2", Assert.Single(a.ConfirmedDeaths).RoundId);
        Assert.Equal("confirmed", Assert.Single(b.ConfirmedKills).Kill.Source.Id);
        Assert.Equal(2, b.KillsWithKnownWeapon);
        Assert.Equal(new OperatorEconomyMetric(1, 0), a.BuyEndMoney);
        Assert.Equal(new OperatorEconomyMetric(2, 4850), a.BuyEndLoadout);
        Assert.Equal(new OperatorEconomyMetric(0, null), a.BuyEndNetWorth);
        Assert.Equal(new OperatorEconomyMetric(0, null), b.BuyEndMoney);
    }

    [Fact]
    public async Task ExcludesInvalidSessions()
    {
        using var fixture = new GridFixture();
        var game = Entity("game", "g");
        var round = Entity("round", "r");
        fixture.Write("invalid.jsonl.zst",
        [
            Packet(1, 1, "tournament-started-series", "title", state: Title, full: true),
            Packet(2, 2, "game-started-round", "start", game, round, Snapshot(800, 0, true)),
            Packet(3, 3, "game-ended-round", "end", game, round),
            Packet(4, 4, "tournament-ended-series", "final", state: Result("g", false), full: true),
            Packet(5, 5, "grid-ended-feed", "close")
        ]);
        var service = new OperatorStatisticsService(fixture.Reader, fixture.Extractor, new OperatorWeaponTracker(fixture.Reader));
        Assert.Empty(await service.AnalyzeAsync("invalid.jsonl.zst"));
    }

    private static object Killer(string id, string weapon) => new
    {
        type = "player", id, stateDelta = new { game = new { weaponKills = new Dictionary<string, int> { [weapon] = 1 } } }
    };

    private static object Snapshot(int? money, int? loadoutValue, bool holds) => new
    {
        games = new[]
        {
            new
            {
                id = "g",
                teams = new[]
                {
                    new
                    {
                        players = new[]
                        {
                            new { id = "a", money, loadoutValue, inventory = new
                                { items = new[] { new { id = holds ? "operator" : "classic", quantity = 1 } } } }
                        }
                    }
                }
            }
        }
    };
}
