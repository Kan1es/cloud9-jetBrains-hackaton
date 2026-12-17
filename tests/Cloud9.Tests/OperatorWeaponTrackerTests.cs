using System.Text.Json;
using Cloud9.Analytics.Operator.Tracking;
using Cloud9.Grid;
using Microsoft.Extensions.Options;
using ZstdSharp;

namespace Cloud9.Tests;

public sealed class OperatorWeaponTrackerTests
{
    [Fact]
    public async Task DropAndPickupSeparateOwnersAndDeathClosesPossession()
    {
        var intervals = await ReadAsync(
            Event(3, "player-pickedUp-item", Player("a"), Entity("item", "operator")),
            Event(4, "player-dropped-item", Player("a"), Entity("item", "operator")),
            Event(5, "player-pickedUp-item", Player("b"), Entity("item", "operator")),
            Event(6, "player-killed-player", Player("a"), Player("b")));

        Assert.Collection(intervals,
            interval =>
            {
                Assert.Equal("a", interval.PlayerId);
                Assert.Equal(OperatorPossessionChange.Pickup, interval.StartReason);
                Assert.Equal(OperatorPossessionChange.Drop, interval.EndReason);
                Assert.Equal("event-4", interval.End?.Id);
                Assert.Equal("ascent", interval.Map);
            },
            interval =>
            {
                Assert.Equal("b", interval.PlayerId);
                Assert.Equal("event-5", interval.Start.Id);
                Assert.Equal(OperatorPossessionChange.Death, interval.EndReason);
                Assert.Equal("event-6", interval.End?.Id);
            });
    }

    [Fact]
    public async Task OwnershipIgnoresActiveItemAndPartialInventoryOmissions()
    {
        var intervals = await ReadAsync(
            Event(3, "round-ended-freezetime", state: Inventory("a", holds: true, equipped: 0), full: true),
            Event(4, "player-pickedUp-item", Player("a"), Entity("item", "spike"), Inventory("a", holds: false)),
            Event(5, "player-equipped-item", Player("a"), Entity("item", "classic")),
            Event(6, "player-pickedUp-item", Player("b"), Entity("item", "operator")),
            Event(7, "player-completed-plantBomb", state: Inventory("a", holds: false), full: true));

        Assert.Collection(intervals,
            interval =>
            {
                Assert.Equal("a", interval.PlayerId);
                Assert.Equal("event-3", interval.Start.Id);
                Assert.Equal("event-7", interval.End?.Id);
                Assert.Equal(OperatorPossessionChange.Inventory, interval.EndReason);
                Assert.Equal("ascent", interval.Map);
            },
            interval =>
            {
                Assert.Equal("b", interval.PlayerId);
                Assert.Equal("event-6", interval.Start.Id);
                Assert.Equal(OperatorPossessionChange.RoundBoundary, interval.EndReason);
            });
    }

    [Fact]
    public async Task DoesNotCountAnUndonePickupOrAnAbandonedMap()
    {
        var intervals = await ReadAsync(
            Event(3, "player-pickedUp-item", Player("a"), Entity("item", "operator"), correlation: "pickup"),
            Event(4, "player-!pickedUp-item", Player("a"), Entity("item", "operator"), correlation: "pickup"),
            Event(5, "player-pickedUp-item", Player("b"), Entity("item", "operator")),
            Event(6, "series-!started-game", target: Entity("game", "g")),
            Event(7, "game-started-round", Entity("game", "new"), Entity("round", "r")),
            Event(8, "player-pickedUp-item", Player("c"), Entity("item", "operator")),
            Event(9, "game-ended-round", Entity("game", "new"), Entity("round", "r")));

        var interval = Assert.Single(intervals);
        Assert.Equal("new", interval.GameId);
        Assert.Equal("c", interval.PlayerId);
        Assert.Equal("event-9", interval.End?.Id);
    }

    [Fact]
    public async Task ReversedDropContinuesTheOriginalPossession()
    {
        var intervals = await ReadAsync(
            Event(3, "player-pickedUp-item", Player("a"), Entity("item", "operator")),
            Event(4, "player-dropped-item", Player("a"), Entity("item", "operator"), correlation: "drop"),
            Event(5, "player-!dropped-item", Player("a"), Entity("item", "operator"), correlation: "drop"),
            Event(6, "player-selfkilled-player", Player("a"), Player("a")));

        var interval = Assert.Single(intervals);
        Assert.Equal("event-3", interval.Start.Id);
        Assert.Equal("event-6", interval.End?.Id);
        Assert.Equal(OperatorPossessionChange.Death, interval.EndReason);
    }

    [Fact]
    public async Task InvalidFeedIsExcludedAndTruncatedFeedDoesNotInventALoss()
    {
        var pickup = Event(3, "player-pickedUp-item", Player("a"), Entity("item", "operator"));
        Assert.Empty(await ReadAsync(pickup, Event(4, "tournament-ended-series", state: new { valid = false })));
        var unfinished = Assert.Single(await ReadAsync([pickup], close: false));
        Assert.Null(unfinished.End);
        Assert.Null(unfinished.EndReason);
    }

    private static Task<List<OperatorPossession>> ReadAsync(params object[] entries) => ReadAsync(entries, close: true);

    private static async Task<List<OperatorPossession>> ReadAsync(object[] entries, bool close)
    {
        var directory = Directory.CreateTempSubdirectory("cloud9-operator-");
        try
        {
            const string file = "operator.jsonl.zst";
            using (var stream = File.Create(Path.Combine(directory.FullName, file)))
            using (var compressed = new CompressionStream(stream))
            using (var writer = new StreamWriter(compressed))
            {
                var sequence = new List<object>
                {
                    Event(1, "tournament-started-series", state: new { title = new { nameShortened = "val" } }),
                    Event(2, "game-started-round", Entity("game", "g", new { map = new { name = "ascent" } }), Entity("round", "r"))
                };
                sequence.AddRange(entries);
                if (close)
                {
                    sequence.Add(Event(90, "game-ended-round", Entity("game", "g"), Entity("round", "r")));
                    sequence.Add(Event(91, "grid-ended-feed"));
                }
                foreach (var packet in sequence)
                {
                    writer.WriteLine(JsonSerializer.Serialize(packet));
                }
            }

            var reader = new GridJsonlReader(Options.Create(new GridOptions { DataPath = directory.FullName }));
            var tracker = new OperatorWeaponTracker(reader);
            var intervals = new List<OperatorPossession>();
            await foreach (var interval in tracker.ReadAsync(file))
            {
                intervals.Add(interval);
            }
            return intervals;
        }
        finally
        {
            Directory.Delete(directory.FullName, recursive: true);
        }
    }

    private static object Event(int sequence, string type, object? actor = null, object? target = null, object? state = null,
        bool full = false, string? correlation = null) =>
        new { seriesId = "42", sequenceNumber = sequence, occurredAt = DateTimeOffset.UnixEpoch.AddSeconds(sequence),
            correlationId = correlation, events = new[] { new { id = $"event-{sequence}", type, actor, target,
                seriesState = state, includesFullState = full } } };

    private static object Player(string id) => Entity("player", id);

    private static object Entity(string type, string id, object? state = null) => new { type, id, state };

    private static object Inventory(string player, bool holds, int equipped = 1) => new
    {
        games = new[] { new { id = "g", map = new { name = "ascent" }, teams = new[]
        {
            new { players = new[] { new { id = player, alive = true,
                inventory = new { items = new[] { new { id = holds ? "operator" : "classic", quantity = 1, equipped } } } } } }
        } } }
    };
}
