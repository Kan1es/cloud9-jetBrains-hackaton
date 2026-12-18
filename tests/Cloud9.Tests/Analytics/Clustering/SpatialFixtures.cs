using Cloud9.Analytics.Clustering;

namespace Cloud9.Tests.Analytics.Clustering;

internal static class SpatialFixtures
{
    public static SpatialPoint[] TwoGroupsAndNoise =>
    [
        new(0, 0, 0), new(10, 10, 0), new(0, 1, 0),
        new(11, 10, 0), new(1, 1, 0), new(11, 11, 0), new(30, 30, 0)
    ];

    public static SpatialPoint[] OppositeHeadings =>
    [
        new(1, 1, 0), new(1, 1, 180), new(1, 1, 359), new(1, 1, -179)
    ];

    public static SpatialPoint[] Chain =>
    [
        new(0, 0, 0), new(1, 0, 0), new(2, 0, 0), new(3, 0, 0), new(4, 0, 0)
    ];
}
