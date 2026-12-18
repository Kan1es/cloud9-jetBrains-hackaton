using Cloud9.Analytics.Utility.Queries;
using Cloud9.Infrastructure.DuckDB;

namespace Cloud9.Tests;

public sealed class UtilityQueryTests
{
    [Fact]
    public void UsageCountsUniqueEligibleRoundsAndHandlesEmptySelections()
    {
        using var fixture = new GridFixture();
        var storage = new UtilityStorage(fixture.Options);
        storage.ReplaceSeries(UtilityFixtures.Series(), default);
        var service = new UtilityQueryService(storage);
        var filter = new UtilityFilter { Map = "ASCENT", TeamId = "a", AbilityId = "shock-bolt" };
        var usage = service.GetUsage(filter, default);
        Assert.Equal(new UtilityUsage(2, 1, 2), usage);
        Assert.Equal(0.5, usage.Frequency);
        Assert.Equal(new UtilityUsage(0, 0, 0), service.GetUsage(filter with { TeamId = "unknown" }, default));
        Assert.Empty(service.ListCasts(filter with { Quality = "missing_both" }, 10, 0, false, default).Items);
        Assert.Equal(new[] { new UtilityTimingBucket(-1000, 0, 1), new UtilityTimingBucket(0, 1000, 1) },
            service.ListTimings(filter, 1000, default));
    }
}
