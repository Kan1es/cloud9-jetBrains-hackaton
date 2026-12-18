namespace Cloud9.Analytics.Clustering;

public readonly record struct SpatialPoint(double X, double Y, double HeadingDegrees);

public static class SpatialDbscan
{
    public const int Noise = -1;
    private const int Unvisited = -2;

    /// <summary>
    /// Returns zero-based cluster labels in input order, or Noise for outliers.
    /// The radius uses XY units. MinPoints includes the point itself.
    /// </summary>
    public static int[] Cluster(IReadOnlyList<SpatialPoint> points, double radius,
        double maxAngleDegrees, int minPoints, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (!double.IsFinite(radius) || radius < 0)
            throw new ArgumentOutOfRangeException(nameof(radius));
        if (!double.IsFinite(maxAngleDegrees) || maxAngleDegrees is < 0 or > 180)
            throw new ArgumentOutOfRangeException(nameof(maxAngleDegrees));
        ArgumentOutOfRangeException.ThrowIfLessThan(minPoints, 1);

        foreach (var point in points)
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || !double.IsFinite(point.HeadingDegrees))
                throw new ArgumentException("Coordinates and headings must be finite.", nameof(points));

        var labels = new int[points.Count];
        Array.Fill(labels, Unvisited);
        var pending = new Queue<int>();
        var neighbors = new List<int>();
        var cluster = 0;

        for (var seed = 0; seed < points.Count; seed++)
        {
            if (labels[seed] != Unvisited) continue;
            if (!FindCoreNeighbors(seed))
            {
                labels[seed] = Noise;
                continue;
            }

            labels[seed] = cluster;
            AddNeighbors();
            while (pending.TryDequeue(out var index))
                if (FindCoreNeighbors(index))
                    AddNeighbors();

            cluster++;
        }

        return labels;

        bool FindCoreNeighbors(int index)
        {
            token.ThrowIfCancellationRequested();
            neighbors.Clear();
            var center = points[index];
            for (var i = 0; i < points.Count; i++)
            {
                var other = points[i];
                if (double.Hypot(center.X - other.X, center.Y - other.Y) > radius) continue;

                var delta = center.HeadingDegrees % 360 - other.HeadingDegrees % 360;
                if (Math.Abs(Math.IEEERemainder(delta, 360)) <= maxAngleDegrees)
                    neighbors.Add(i);
            }
            return neighbors.Count >= minPoints;
        }

        void AddNeighbors()
        {
            foreach (var i in neighbors)
            {
                // Previously visited noise can become a border point, but cannot expand the cluster.
                if (labels[i] == Unvisited) pending.Enqueue(i);
                if (labels[i] < 0) labels[i] = cluster;
            }
        }
    }
}
