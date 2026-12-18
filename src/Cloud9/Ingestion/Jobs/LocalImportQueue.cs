using System.Threading.Channels;

namespace Cloud9.Ingestion.Jobs;

internal sealed record ImportJobStatus(Guid Id, string SeriesId, string State, ImportStage? Stage = null,
    UtilityImportResult? Result = null, string? Error = null);

internal sealed class LocalImportQueue(IUtilityImportRunner runner, ILogger<LocalImportQueue> logger) : BackgroundService
{
    private const int Capacity = 32;
    private readonly Channel<Job> pending = Channel.CreateBounded<Job>(Capacity);
    private readonly Dictionary<Guid, Job> jobs = [];
    private readonly Lock gate = new();

    public ImportJobStatus? Enqueue(string seriesId)
    {
        lock (gate)
        {
            var active = jobs.Values.FirstOrDefault(job => job.Status.SeriesId == seriesId && !job.IsTerminal);
            if (active is not null) return active.Status;
            if (jobs.Count >= Capacity)
            {
                var finished = jobs.Values.FirstOrDefault(job => job.IsTerminal);
                if (finished is null) return null;
                jobs.Remove(finished.Status.Id);
            }
            var job = new Job(new(Guid.NewGuid(), seriesId, "queued"));
            if (!pending.Writer.TryWrite(job)) return null;
            jobs.Add(job.Status.Id, job);
            return job.Status;
        }
    }

    public ImportJobStatus? Get(Guid id)
    {
        lock (gate) return jobs.GetValueOrDefault(id)?.Status;
    }

    public ImportJobStatus? Cancel(Guid id)
    {
        Job? job;
        ImportJobStatus requested;
        lock (gate)
        {
            if (!jobs.TryGetValue(id, out job)) return null;
            if (job.IsTerminal) return job.Status;
            requested = job.Status = job.Status with { State = "canceling" };
        }
        job.Cancellation.Cancel();
        return requested;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in pending.Reader.ReadAllAsync(stoppingToken))
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, job.Cancellation.Token);
            try
            {
                linked.Token.ThrowIfCancellationRequested();
                lock (gate)
                {
                    if (job.Status.State == "queued") job.Status = job.Status with { State = "running" };
                }
                var result = await runner.RunAsync(job.Status.SeriesId, stage =>
                {
                    lock (gate) job.Status = job.Status with { Stage = stage };
                }, linked.Token);
                lock (gate) job.Status = job.Status with { State = "completed", Result = result };
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                lock (gate) job.Status = job.Status with { State = "canceled" };
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Local GRID import job {JobId} failed", job.Status.Id);
                lock (gate) job.Status = job.Status with { State = "failed", Error = exception.Message };
            }
        }
    }

    private sealed class Job(ImportJobStatus status)
    {
        public ImportJobStatus Status { get; set; } = status;
        public CancellationTokenSource Cancellation { get; } = new();
        public bool IsTerminal => Status.State is "completed" or "failed" or "canceled";
    }
}
