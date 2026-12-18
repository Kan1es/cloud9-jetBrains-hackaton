using System.Security.Cryptography;
using System.Text.Json;
using Cloud9.Analytics.Clustering;
using Cloud9.Analytics.Utility.Queries;
using Cloud9.Ingestion.Abilities;

namespace Cloud9.Api.Endpoints.Utility;

internal sealed class SpatialUtilityClusterProvider(UtilityQueryService queries) : IUtilityClusterProvider
{
    private const double Radius = 100;
    private const double MaxAngleDegrees = 30;
    private const int MinPoints = 3;

    public Task<UtilityPage<UtilityCluster>> ListAsync(UtilityFilter filter, int limit, int offset,
        CancellationToken token) => Task.FromResult(Page(BuildClusters(filter, token)
        .Select(match => match.Cluster), limit, offset));

    public Task<UtilityPage<UtilityCast>?> ListExamplesAsync(string clusterId, UtilityFilter filter, int limit,
        int offset, CancellationToken token)
    {
        var match = BuildClusters(filter, token).FirstOrDefault(match => match.Cluster.Id == clusterId);
        return Task.FromResult(match is null ? null : Page(
            match.Casts.Where(cast => cast.RoundId is not null), limit, offset));
    }

    private IEnumerable<ClusterMatch> BuildClusters(UtilityFilter filter, CancellationToken token)
    {
        var groups = queries.ListClusteringCasts(filter, token).Where(HasSpatialData)
            .GroupBy(cast => (Map: cast.Map!.ToLowerInvariant(), Agent: cast.Agent?.ToLowerInvariant(), cast.AbilityId));
        var matches = new List<ClusterMatch>();
        foreach (var group in groups)
        {
            token.ThrowIfCancellationRequested();
            var casts = group.ToArray();
            var points = casts.Select(cast => new SpatialPoint(cast.Position!.X, cast.Position.Y,
                Math.Atan2(cast.View!.Y, cast.View.X) * (180 / Math.PI))).ToArray();
            var labels = SpatialDbscan.Cluster(points, Radius, MaxAngleDegrees, MinPoints, token);
            foreach (var cluster in casts.Zip(labels).Where(pair => pair.Second != SpatialDbscan.Noise)
                .GroupBy(pair => pair.Second, pair => pair.First))
            {
                var members = cluster.ToArray();
                var roundCount = members.Where(cast => cast.RoundId is not null)
                    .Select(cast => (cast.SeriesId, cast.Session, cast.GameId, cast.RoundId)).Distinct().LongCount();
                var center = new CastPosition(members.Average(cast => cast.Position!.X),
                    members.Average(cast => cast.Position!.Y),
                    members.Select(cast => cast.Position!.Z).Where(z => z is { } value && double.IsFinite(value)).Average());
                var view = new CastDirection(members.Average(cast => cast.View!.X),
                    members.Average(cast => cast.View!.Y), members.Average(cast => cast.View!.Z));
                matches.Add(new(new(ClusterId(members), group.Key.Map, group.Key.Agent, group.Key.AbilityId,
                    center, view, members.LongLength, roundCount), members));
            }
        }
        return matches.OrderByDescending(match => match.Cluster.CastCount)
            .ThenBy(match => match.Cluster.Id, StringComparer.Ordinal);
    }

    private static bool HasSpatialData(UtilityCast cast) =>
        cast.Position is { } position && double.IsFinite(position.X) && double.IsFinite(position.Y)
        && cast.View is { } view && double.IsFinite(view.X) && double.IsFinite(view.Y) && double.IsFinite(view.Z)
        && (view.X != 0 || view.Y != 0);

    private static string ClusterId(IEnumerable<UtilityCast> members)
    {
        var keys = members.Select(cast => new { cast.SeriesId, cast.Session, cast.GameId, cast.Id })
            .OrderBy(key => key.SeriesId, StringComparer.Ordinal).ThenBy(key => key.Session)
            .ThenBy(key => key.GameId, StringComparer.Ordinal).ThenBy(key => key.Id, StringComparer.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(keys)));
    }

    private static UtilityPage<T> Page<T>(IEnumerable<T> items, int limit, int offset)
    {
        var page = items.Skip(offset).Take(limit + 1).ToList();
        var hasMore = page.Count > limit;
        if (hasMore)
        {
            page.RemoveAt(limit);
        }
        return new(page, limit, offset, hasMore);
    }

    private sealed record ClusterMatch(UtilityCluster Cluster, IReadOnlyList<UtilityCast> Casts);
}
