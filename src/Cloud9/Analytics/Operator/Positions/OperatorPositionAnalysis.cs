using Cloud9.Analytics.Operator.Tracking;
using Cloud9.Grid;

namespace Cloud9.Analytics.Operator.Positions;

internal sealed record OperatorPositionSample(GridEventReference Source, double X, double Y, long? RoundTimeMs);

internal sealed record OperatorPositionCoverage(
    OperatorPossession Possession, IReadOnlyList<OperatorPositionSample> Samples, bool HasRoundClock)
{
    public bool HasPositions => Samples.Count > 0;
}

internal sealed record OperatorPositionCell(string? Map, string? UnmappedGameId, long XCell, long YCell, int SampleCount);
internal sealed record OperatorTimingBucket(long StartMs, int SampleCount);

internal sealed record OperatorPositionAnalysis(
    IReadOnlyList<OperatorPositionCoverage> Intervals,
    IReadOnlyList<OperatorPositionCell> SpatialDistribution,
    IReadOnlyList<OperatorTimingBucket> TimingDistribution)
{
    public int SamplesWithoutRoundTime => Intervals.Sum(interval => interval.Samples.Count(sample => sample.RoundTimeMs is null));
}
