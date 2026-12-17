using Cloud9.Analytics.Utility.Queries;
using Cloud9.Ingestion.Abilities;

namespace Cloud9.Api.Endpoints.Utility;

internal static class UtilityEndpoints
{
    public static void MapUtilityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var utility = endpoints.MapGroup("/api/utility")
            .AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync)
            .AddEndpointFilter(Validate);
        utility.MapGet("/casts", ListCasts);
        utility.MapGet("/abilities", ListAbilities);
        utility.MapGet("/rounds", ListRounds);
        utility.MapGet("/usage", GetUsage);
        utility.MapGet("/timings", ListTimings);
        utility.MapGet("/clusters", ListClustersAsync);
        utility.MapGet("/history", ListHistoryAsync);
    }

    private static UtilityPage<UtilityCast> ListCasts([AsParameters] UtilityFilter filter, [AsParameters] Paging page,
        UtilityQueryService queries, CancellationToken token) =>
        queries.ListCasts(filter, page.Size, page.Start, requireRound: false, token);

    private static UtilityPage<UtilityAbility> ListAbilities([AsParameters] UtilityFilter filter, [AsParameters] Paging page,
        UtilityQueryService queries, CancellationToken token) =>
        queries.ListAbilities(filter, page.Size, page.Start, token);

    private static UtilityPage<UtilityRound> ListRounds([AsParameters] UtilityFilter filter, [AsParameters] Paging page,
        UtilityQueryService queries, CancellationToken token) =>
        queries.ListRounds(filter, page.Size, page.Start, token);

    private static UtilityUsage GetUsage([AsParameters] UtilityFilter filter, UtilityQueryService queries, CancellationToken token) =>
        queries.GetUsage(filter, token);

    private static IResult ListTimings([AsParameters] UtilityFilter filter, int? bucketMs, UtilityQueryService queries,
        CancellationToken token)
    {
        var size = bucketMs ?? 5000;
        return size is >= 100 and <= 60_000
            ? Results.Ok(queries.ListTimings(filter, size, token))
            : Invalid("Use bucketMs between 100 and 60000.");
    }

    private static async Task<IResult> ListClustersAsync([AsParameters] UtilityFilter filter, [AsParameters] Paging page,
        HttpContext context, CancellationToken token)
    {
        var provider = context.RequestServices.GetService<IUtilityClusterProvider>();
        return provider is null ? ClusteringUnavailable() : Results.Ok(await provider.ListAsync(filter, page.Size, page.Start, token));
    }

    private static async Task<IResult> ListHistoryAsync([AsParameters] UtilityFilter filter, [AsParameters] Paging page,
        string? clusterId, UtilityQueryService queries, HttpContext context, CancellationToken token)
    {
        UtilityPage<UtilityCast>? examples;
        if (clusterId is null)
        {
            examples = queries.ListCasts(filter, page.Size, page.Start, requireRound: true, token);
        }
        else
        {
            var provider = context.RequestServices.GetService<IUtilityClusterProvider>();
            if (provider is null)
            {
                return ClusteringUnavailable();
            }
            examples = await provider.ListExamplesAsync(clusterId, filter, page.Size, page.Start, token);
            if (examples is null)
            {
                return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Cluster not found");
            }
        }

        var items = examples.Items.Where(cast => cast.RoundId is not null).Select(cast => new UtilityHistoryExample(cast,
            $"/api/matches/{Uri.EscapeDataString(cast.SeriesId)}/games/{Uri.EscapeDataString(cast.GameId)}"
            + $"/rounds/{Uri.EscapeDataString(cast.RoundId!)}")).ToArray();
        return Results.Ok(new UtilityPage<UtilityHistoryExample>(items, examples.Limit, examples.Offset, examples.HasMore));
    }

    private static ValueTask<object?> Validate(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var filter = context.Arguments.OfType<UtilityFilter>().Single();
        var page = context.Arguments.OfType<Paging>().SingleOrDefault();
        if (page is { Size: < 1 or > 1000 } or { Start: < 0 })
        {
            return ValueTask.FromResult<object?>(Invalid("Use a limit between 1 and 1000 and a non-negative offset."));
        }
        if (filter.Session is < 1 || filter.FromMs > filter.ToMs)
        {
            return ValueTask.FromResult<object?>(Invalid("Use a positive session and put fromMs before or equal to toMs."));
        }
        if (filter.Side is { } side && !side.Equals("attacker", StringComparison.OrdinalIgnoreCase)
            && !side.Equals("defender", StringComparison.OrdinalIgnoreCase))
        {
            return ValueTask.FromResult<object?>(Invalid("Use attacker or defender for side."));
        }
        return next(context);
    }

    private static IResult Invalid(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid utility parameters", detail: detail);

    private static IResult ClusteringUnavailable() =>
        Results.Problem(statusCode: StatusCodes.Status501NotImplemented, title: "Utility clustering is unavailable",
            detail: "Register the clustering provider to retrieve clusters and their examples.");

    internal sealed class Paging
    {
        public int? Limit { get; init; }
        public int? Offset { get; init; }
        internal int Size => Limit ?? 100;
        internal int Start => Offset ?? 0;
    }
}
