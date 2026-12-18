using Cloud9.Analytics.Clustering;

namespace Cloud9.Tests.Analytics.Clustering;

public class SpatialDbscanTests
{
    [Fact]
    public void SeparatesGroupsAndPreservesInputOrder()
    {
        var labels = SpatialDbscan.Cluster(SpatialFixtures.TwoGroupsAndNoise, 1.5, 0, 3);
        Assert.Equal(new[] { 0, 1, 0, 1, 0, 1, SpatialDbscan.Noise }, labels);
    }

    [Fact]
    public void EmptySampleHasNoLabels() =>
        Assert.Empty(SpatialDbscan.Cluster([], 1, 30, 2));

    [Fact]
    public void WrapsAnglesAndSeparatesOppositeDirections()
    {
        var labels = SpatialDbscan.Cluster(SpatialFixtures.OppositeHeadings, 0, 1, 2);
        Assert.Equal(new[] { 0, 1, 0, 1 }, labels);
    }

    [Fact]
    public void ExpandsThroughCorePointsAndReclaimsInitialNoise()
    {
        var labels = SpatialDbscan.Cluster(SpatialFixtures.Chain, 1, 0, 3);
        Assert.All(labels, label => Assert.Equal(0, label));
    }

    [Fact]
    public void InsufficientDensityLeavesOnlyNoise()
    {
        var labels = SpatialDbscan.Cluster(SpatialFixtures.Chain, 1, 0, 4);
        Assert.All(labels, label => Assert.Equal(SpatialDbscan.Noise, label));
    }

    [Fact]
    public void UsesEuclideanDistance()
    {
        SpatialPoint[] points = [new(0, 0, 45), new(3, 4, 45)];
        Assert.All(SpatialDbscan.Cluster(points, 4, 0, 2), label => Assert.Equal(SpatialDbscan.Noise, label));
        Assert.All(SpatialDbscan.Cluster(points, 5, 0, 2), label => Assert.Equal(0, label));
    }
}
