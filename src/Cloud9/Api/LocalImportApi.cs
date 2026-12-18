using System.Net;
using Cloud9.Analytics.DataQuality;
using Cloud9.Grid;
using Cloud9.Ingestion.Jobs;

namespace Cloud9.Api;

internal static class LocalImportApi
{
    public static void AddLocalImports(this IServiceCollection services)
    {
        services.AddSingleton<IUtilityImportRunner, GridUtilityImportService>();
        services.AddSingleton<LocalImportQueue>();
        services.AddHostedService(provider => provider.GetRequiredService<LocalImportQueue>());
        services.AddSingleton<DatasetQualityService>();
    }

    public static void MapLocalImports(this IEndpointRouteBuilder endpoints)
    {
        var jobs = endpoints.MapGroup("/api/import/jobs").AddEndpointFilter((context, next) =>
        {
            var address = context.HttpContext.Connection.RemoteIpAddress;
            return address is not null && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address)
                ? next(context) : ValueTask.FromResult<object?>(Results.StatusCode(StatusCodes.Status403Forbidden));
        });
        jobs.MapPost("", (ImportRequest request, LocalImportQueue queue) =>
        {
            if (!GridReplayReader.IsSeriesId(request.SeriesId)) return Results.BadRequest();
            var job = queue.Enqueue(request.SeriesId);
            return job is null ? Results.StatusCode(StatusCodes.Status429TooManyRequests)
                : Results.Accepted($"/api/import/jobs/{job.Id}", job);
        });
        jobs.MapGet("/{id:guid}", (Guid id, LocalImportQueue queue) => JobResult(queue.Get(id)));
        jobs.MapDelete("/{id:guid}", (Guid id, LocalImportQueue queue) => JobResult(queue.Cancel(id)));

        endpoints.MapGet("/api/datasets/{seriesId}/quality", async (string seriesId, DatasetQualityService quality, CancellationToken token) =>
        {
            if (!GridReplayReader.IsSeriesId(seriesId)) return Results.BadRequest();
            var report = await quality.ReadAsync(seriesId, token);
            return report is null ? Results.NotFound() : Results.Ok(report);
        }).AddEndpointFilter(ValorantEndpoints.HandleDataErrorsAsync);
    }

    private static IResult JobResult(ImportJobStatus? job) => job is null ? Results.NotFound() : Results.Ok(job);
    private sealed record ImportRequest(string? SeriesId);
}
