using Cloud9.Analytics.Strategies.Zones;
using Cloud9.Grid;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class ZoneMappingTests
{
    [Theory]
    [InlineData(1, 3, "site")]
    [InlineData(3, 1, "site")]
    [InlineData(3, 3, null)]
    [InlineData(2, 4, "site")]
    [InlineData(0, 0, "site")]
    [InlineData(-1, 0, null)]
    [InlineData(double.NaN, 1, null)]
    public void HandlesConcavePolygonsBoundariesAndUnknownCoordinates(double x, double y, string? expected)
    {
        var zones = new ZoneMappingService(
            [new("ascent", "site", [new(0, 0), new(4, 0), new(4, 2), new(2, 2), new(2, 4), new(0, 4), new(0, 0)])]);

        Assert.Equal(expected, zones.FindZone("ASCENT", new(x, y)));
        Assert.Null(zones.FindZone("unknown", new(1, 1)));
        Assert.Null(zones.FindZone("ascent", null));
    }

    [Fact]
    public void PreservesUnknownGapsAndResetsBetweenSessions()
    {
        var zones = new ZoneMappingService(
        [
            new("ascent", "site", [new(0, 0), new(2, 0), new(2, 2), new(0, 2)]),
            new("ascent", "main", [new(2, 0), new(4, 0), new(4, 2), new(2, 2)])
        ]);
        var unknown = new GridEventCursor(3, 0, At(3));
        var found = new GridEventCursor(4, 0, At(4));
        var next = new GridEventCursor(1, 0, At(6), Session: 2);
        var nextTransition = new GridEventCursor(2, 0, At(7), Session: 2);

        Assert.Equal("site", zones.FindZone("ascent", new(2, 1)));
        Assert.Equal(
            [new(unknown, "site", null), new(found, null, "main"), new(nextTransition, "site", "main")],
            zones.GetTransitions("ascent",
            [
                new(found, new(3, 1)), new(new(1, 0, At(1)), new(1, 1)),
                new(new(2, 0, At(2)), new(2, 1)), new(unknown, null),
                new(next, new(1, 1)), new(nextTransition, new(3, 1))
            ]));
    }

    [Fact]
    public void RejectsDegeneratePolygons()
    {
        Assert.Throws<ArgumentException>(() => new ZoneMappingService(
            [new("ascent", "line", [new(0, 0), new(1, 1), new(2, 2)])]));
    }
}
