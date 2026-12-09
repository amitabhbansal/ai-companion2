using Microsoft.EntityFrameworkCore;

public partial class MessageIndexingWorker
{
    private async Task<bool> ProcessNextDeletionAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
        var now = DateTime.UtcNow;
        var job = await db.MemoryDeletionJobs.AsNoTracking()
            .Where(j => j.CompletedAt == null && j.NextAttemptAt <= now &&
                (j.LockedUntil == null || j.LockedUntil <= now))
            .OrderBy(j => j.NextAttemptAt).ThenBy(j => j.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (job is null) return false;

        var token = Guid.NewGuid();
        var claimTime = DateTime.UtcNow;
        var claimed = await db.MemoryDeletionJobs
            .Where(j => j.Id == job.Id && j.CompletedAt == null &&
                j.NextAttemptAt <= claimTime &&
                (j.LockedUntil == null || j.LockedUntil <= claimTime))
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.LockedBy, (Guid?)token)
                .SetProperty(j => j.LockedUntil, (DateTime?)claimTime.AddSeconds(_lockDurationSeconds))
                .SetProperty(j => j.Attempts, j => j.Attempts + 1), cancellationToken);
        if (claimed == 0) return false;

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(_processingTimeoutSeconds));
            var deletion = scope.ServiceProvider.GetRequiredService<IMemoryDeletionService>();
            await deletion.DeleteConversationAsync(
                job.CollectionName, job.UserId, job.ConversationId, timeout.Token);

            var completedAt = DateTime.UtcNow;
            var updated = await db.MemoryDeletionJobs
                .Where(j => j.Id == job.Id && j.LockedBy == token &&
                    j.LockedUntil > completedAt && j.CompletedAt == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(j => j.CompletedAt, (DateTime?)completedAt)
                    .SetProperty(j => j.LockedBy, (Guid?)null)
                    .SetProperty(j => j.LockedUntil, (DateTime?)null)
                    .SetProperty(j => j.LastError, (string?)null), cancellationToken);
            if (updated == 1)
                _logger.LogInformation("Completed memory deletion job {JobId}.", job.Id);
            else
                _logger.LogWarning("Memory deletion job {JobId} lost ownership before completion.", job.Id);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Recover after lock expiry on restart; Qdrant delete is idempotent.
            throw;
        }
        catch (Exception ex)
        {
            // Cleanup must not be silently abandoned at the indexing attempt cap.
            // Retry indefinitely with capped exponential backoff, persisting only type.
            var failedAt = DateTime.UtcNow;
            var delay = Math.Min(_maxRetryDelaySeconds,
                _initialRetryDelaySeconds * Math.Pow(2, Math.Min(job.Attempts, 30)));
            await db.MemoryDeletionJobs
                .Where(j => j.Id == job.Id && j.LockedBy == token &&
                    j.LockedUntil > failedAt && j.CompletedAt == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(j => j.NextAttemptAt, failedAt.AddSeconds(delay))
                    .SetProperty(j => j.LockedBy, (Guid?)null)
                    .SetProperty(j => j.LockedUntil, (DateTime?)null)
                    .SetProperty(j => j.LastError, ex.GetType().Name), cancellationToken);
            _logger.LogWarning("Memory deletion job {JobId} will retry. Failure type: {FailureType}.",
                job.Id, ex.GetType().Name);
        }
        return true;
    }
}
