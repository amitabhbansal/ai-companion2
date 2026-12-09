using Microsoft.EntityFrameworkCore;

public class ManagedMemoryWorker(IServiceScopeFactory scopes, IConfiguration configuration,
    ILogger<ManagedMemoryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Two-layer memory worker started.");
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (await ProcessNextAsync(stoppingToken)) continue;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    logger.LogError("Managed memory cycle failed. Failure type: {FailureType}.", ex.GetType().Name);
                }
                await Task.Delay(TimeSpan.FromSeconds(configuration.GetValue("Memory:Managed:PollIntervalSeconds", 3)),
                    stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var maxAttempts = configuration.GetValue("Memory:Managed:MaxAttempts", 5);
        var now = DateTime.UtcNow;
        MemoryMetrics.ManagedPending.Record(await db.ManagedMemoryJobs.LongCountAsync(j =>
            j.CompletedAt == null && j.FailedAt == null, ct));
        await db.ManagedMemoryJobs.Where(j => j.Kind == "extract" && j.CompletedAt == null &&
            j.FailedAt == null && j.Attempts >= maxAttempts && (j.LockedUntil == null || j.LockedUntil <= now))
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.FailedAt, (DateTime?)now)
                .SetProperty(j => j.LastError, "RetryLimitExceeded")
                .SetProperty(j => j.LockedBy, (Guid?)null).SetProperty(j => j.LockedUntil, (DateTime?)null), ct);
        var enabled = configuration.GetValue("Memory:Managed:Enabled", true);
        var job = await db.ManagedMemoryJobs.AsNoTracking().Where(j => j.CompletedAt == null &&
            j.FailedAt == null && j.NextAttemptAt <= now &&
            (j.Kind == "index" || (enabled && j.Attempts < maxAttempts)) &&
            (j.LockedUntil == null || j.LockedUntil <= now))
            .OrderBy(j => j.Kind == "index" ? 0 : 1).ThenBy(j => j.CreatedAt).ThenBy(j => j.Id)
            .FirstOrDefaultAsync(ct);
        if (job is null) return false;
        var token = Guid.NewGuid();
        var claim = DateTime.UtcNow;
        var lockedUntil = claim.AddSeconds(configuration.GetValue("Memory:Managed:LockDurationSeconds", 180));
        var won = await db.ManagedMemoryJobs.Where(j => j.Id == job.Id && j.CompletedAt == null &&
            j.FailedAt == null && j.Attempts == job.Attempts &&
            (j.Kind == "index" || j.Attempts < maxAttempts) && j.NextAttemptAt <= claim &&
            (j.LockedUntil == null || j.LockedUntil <= claim))
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.LockedBy, (Guid?)token)
                .SetProperty(j => j.LockedUntil, (DateTime?)lockedUntil)
                .SetProperty(j => j.Attempts, j => j.Attempts + 1), ct);
        if (won == 0) return false;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(configuration.GetValue("Memory:Managed:ProcessingTimeoutSeconds", 120)));
            await scope.ServiceProvider.GetRequiredService<ManagedMemoryProcessor>().ProcessAsync(job, token, timeout.Token);
            MemoryMetrics.ManagedCompleted.Add(1, new KeyValuePair<string, object?>("kind", job.Kind));
            logger.LogInformation("Completed managed memory {Kind} job {JobId}.", job.Kind, job.Id);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            // Projection/deletion writes retry indefinitely; extraction has a poison-job cap.
            var attempt = job.Attempts + 1;
            var failed = job.Kind == "extract" && attempt >= maxAttempts;
            var failedAt = DateTime.UtcNow;
            var delay = Math.Min(configuration.GetValue("Memory:Managed:MaxRetryDelaySeconds", 300),
                configuration.GetValue("Memory:Managed:InitialRetryDelaySeconds", 10) * Math.Pow(2, Math.Min(attempt - 1, 20)));
            var recorded = await db.ManagedMemoryJobs.Where(j => j.Id == job.Id && j.LockedBy == token &&
                j.LockedUntil > failedAt && j.CompletedAt == null && j.FailedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.FailedAt, failed ? (DateTime?)failedAt : null)
                    .SetProperty(j => j.NextAttemptAt, failedAt.AddSeconds(delay))
                    .SetProperty(j => j.LockedBy, (Guid?)null).SetProperty(j => j.LockedUntil, (DateTime?)null)
                    .SetProperty(j => j.LastError, ex.GetType().Name), ct);
            if (recorded == 1)
                MemoryMetrics.ManagedFailures.Add(1, new KeyValuePair<string, object?>("kind", job.Kind));
            logger.LogWarning("Managed memory {Kind} job {JobId} attempt {Attempt} failed. Failure type: {FailureType}.",
                job.Kind, job.Id, attempt, ex.GetType().Name);
        }
        return true;
    }
}
