using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
public partial class MessageIndexingWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MessageIndexingWorker> _logger;
    private readonly int _maxAttempts;
    private readonly int _pollIntervalSeconds;
    private readonly int _processingTimeoutSeconds;
    private readonly int _lockDurationSeconds;
    private readonly int _initialRetryDelaySeconds;
    private readonly int _maxRetryDelaySeconds;

    public MessageIndexingWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<MessageIndexingWorker> logger,
        IConfiguration configuration)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _maxAttempts = configuration.GetValue<int>("Memory:Indexing:MaxAttempts", 5);
        _pollIntervalSeconds = configuration.GetValue<int>("Memory:Indexing:PollIntervalSeconds", 5);
        _processingTimeoutSeconds = configuration.GetValue<int>("Memory:Indexing:ProcessingTimeoutSeconds", 60);
        _lockDurationSeconds = configuration.GetValue<int>("Memory:Indexing:LockDurationSeconds", 120);
        _initialRetryDelaySeconds = configuration.GetValue<int>("Memory:Indexing:InitialRetryDelaySeconds", 10);
        _maxRetryDelaySeconds = configuration.GetValue<int>("Memory:Indexing:MaxRetryDelaySeconds", 300);
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation("Message indexing worker started.");

        try
        {
            //until app shutdown, continuously process jobs from the queue.
            while (!stoppingToken.IsCancellationRequested)
            {
                await RecordIndexingPendingAsync(stoppingToken);

                try
                {
                    if (await ProcessNextDeletionAsync(stoppingToken) ||
                        await ProcessNextJobAsync(stoppingToken))
                    {
                        // Drain due jobs without adding the idle polling delay.
                        continue;
                    }
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        "Indexing worker cycle failed. Failure type: {FailureType}.",
                        ex.GetType().Name);
                }
                // Empty queue, lost claim, or cycle failure: avoid a busy loop.
                await Task.Delay(
                    TimeSpan.FromSeconds(_pollIntervalSeconds),
                    stoppingToken);
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Application shutdown par cancellation expected hai.
        }

        _logger.LogInformation("Message indexing worker stopped.");
    }

    private async Task RecordIndexingPendingAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();

            // Includes active reservations and scheduled retries, not just due jobs.
            var pending = await db.MessageIndexingJobs
                .LongCountAsync(j => j.CompletedAt == null && j.FailedAt == null,
                    cancellationToken);

            MemoryMetrics.IndexingPending.Record(pending);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A failed observation is not zero backlog and must not stop indexing.
            _logger.LogWarning("Pending indexing metric could not be refreshed. Failure type: {FailureType}.",
                ex.GetType().Name);
        }
    }

    private async Task<bool> ProcessNextJobAsync(
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var db = scope.ServiceProvider
            .GetRequiredService<CompanionDbContext>();

        var now = DateTime.UtcNow;

        // A crash after the last claim never enters HandleFailureAsync. Once its
        // reservation expires, retire it without issuing an extra external write.
        var exhausted = await db.MessageIndexingJobs
            .Where(j => j.CompletedAt == null && j.FailedAt == null &&
                j.Attempts >= _maxAttempts &&
                (j.LockedUntil == null || j.LockedUntil <= now))
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.FailedAt, (DateTime?)now)
                .SetProperty(j => j.LastError, "RetryLimitExceeded")
                .SetProperty(j => j.LockedBy, (Guid?)null)
                .SetProperty(j => j.LockedUntil, (DateTime?)null), cancellationToken);
        if (exhausted > 0)
            _logger.LogWarning("Retired {Count} indexing jobs with exhausted attempts.", exhausted);

        // 1. Ek due job dhoondo jo currently reserved nahi hai.
        var job = await db.MessageIndexingJobs
            .AsNoTracking()
            .Where(j =>
                j.CompletedAt == null &&
                j.FailedAt == null &&
                j.Attempts < _maxAttempts &&
                j.NextAttemptAt <= now &&
                (j.LockedUntil == null || j.LockedUntil <= now))
            .OrderBy(j => j.NextAttemptAt)
            .ThenBy(j => j.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (job is null)
        {
            return false;
        }

        // 2. Is processing attempt ka unique ownership token.
        var lockId = Guid.NewGuid();
        var claimTime = DateTime.UtcNow;
        var lockedUntil = claimTime.AddSeconds(_lockDurationSeconds);

        // 3. Conditions dobara check karke atomically claim karo.
        int updatedRows = await db.MessageIndexingJobs
            .Where(j =>
                j.Id == job.Id &&
                j.CompletedAt == null &&
                j.FailedAt == null &&
                j.Attempts < _maxAttempts &&
                j.Attempts == job.Attempts &&
                j.NextAttemptAt <= claimTime &&
                (j.LockedUntil == null || j.LockedUntil <= claimTime))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(j => j.LockedBy, (Guid?)lockId)
                .SetProperty(j => j.LockedUntil, (DateTime?)lockedUntil)
                .SetProperty(j => j.Attempts, j => j.Attempts + 1),
                cancellationToken);

        if (updatedRows == 0)
        {
            // Another worker claimed it, or the job state changed.
            return false;
        }
        // ExecuteUpdate updates SQL, not the previously loaded job object.
        int attempt = job.Attempts + 1;
        _logger.LogInformation(
            "Claimed indexing job {JobId}, attempt {Attempt}, until {LockedUntil}.",
            job.Id,
            attempt,
            lockedUntil);

        // Keep the source rows locked until the external write finishes. A SQL
        // delete must wait, then atomically enqueue cleanup after this write.
        await using var indexingTransaction = await db.Database.BeginTransactionAsync(
            db.Database.IsSqlServer()
                ? System.Data.IsolationLevel.RepeatableRead
                : System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var stopwatch = Stopwatch.StartNew();
        try
        {
            // 4. Original message aur uska owner SQL se read karo.
            var item = await db.ConversationMessages
                .Where(m => m.Id == job.MessageId)
                .Join(
                    db.Conversations,
                    message => message.ConversationId,
                    conversation => conversation.Id,
                    (message, conversation) => new
                    {
                        Message = message,
                        UserId = conversation.UserId
                    })
                .SingleOrDefaultAsync(cancellationToken);

            if (item is null)
            {
                // Message/conversation delete ho chuki ho sakti hai.
                await indexingTransaction.CommitAsync(cancellationToken);
                return true;
            }

            // Processing timeout is validated to be shorter than the reservation.
            using var processingTimeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            processingTimeout.CancelAfter(TimeSpan.FromSeconds(_processingTimeoutSeconds));

            var memory = scope.ServiceProvider
                .GetRequiredService<IMessageMemoryService>();

            await memory.IndexMessageAsync(
                item.Message,
                item.UserId,
                processingTimeout.Token);

            // 6. Sirf current, unexpired owner job complete kar sakta hai.
            var completedAt = DateTime.UtcNow;

            int completedRows = await db.MessageIndexingJobs
                .Where(j =>
                    j.Id == job.Id &&
                    j.LockedBy == lockId &&
                    j.LockedUntil > completedAt &&
                    j.CompletedAt == null &&
                    j.FailedAt == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(j => j.CompletedAt, (DateTime?)completedAt)
                    .SetProperty(j => j.LockedBy, (Guid?)null)
                    .SetProperty(j => j.LockedUntil, (DateTime?)null)
                    .SetProperty(j => j.LastError, (string?)null),
                    cancellationToken);

            await indexingTransaction.CommitAsync(cancellationToken);

            if (completedRows == 1)
            {
                MemoryMetrics.IndexingCompleted.Add(1);

                _logger.LogInformation(
                    "Completed indexing job {JobId}.",
                    job.Id);
            }
            else
            {
                _logger.LogWarning(
                    "Could not complete indexing job {JobId}: ownership expired or state changed.",
                    job.Id);
            }
           
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // App shutdown: leave the job recoverable after reservation expiry.
            throw;
        }
        catch (Exception ex)
        {
            await indexingTransaction.RollbackAsync(cancellationToken);
            await indexingTransaction.DisposeAsync();
            // Use the application token, not the expired processing-timeout token.
            await HandleFailureAsync(
                db, job.Id, lockId, attempt, ex, cancellationToken);
        }
        finally
        {
            stopwatch.Stop();

            MemoryMetrics.IndexingDuration.Record(
                stopwatch.Elapsed.TotalSeconds);
        }

        return true;
    }

    private async Task HandleFailureAsync(
        CompanionDbContext db,
        Guid jobId,
        Guid lockId,
        int attempt,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        bool exhausted = attempt >= _maxAttempts;

        // Exponential backoff with a configured upper bound.
        double delaySeconds = exhausted ? 0 : Math.Min(
            _maxRetryDelaySeconds,
            _initialRetryDelaySeconds * Math.Pow(2, attempt - 1));
        var nextAttemptAt = now.AddSeconds(delaySeconds);
        DateTime? failedAt = exhausted ? now : null;

        // Persist only a safe error category, not private text or provider responses.
        string error = exception.GetType().Name;

        // An expired/replaced owner must not change the new owner's job state.
        int updatedRows = await db.MessageIndexingJobs
            .Where(j =>
                j.Id == jobId &&
                j.LockedBy == lockId &&
                j.LockedUntil > now &&
                j.CompletedAt == null &&
                j.FailedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(j => j.NextAttemptAt, nextAttemptAt)
                .SetProperty(j => j.FailedAt, failedAt)
                .SetProperty(j => j.LastError, error)
                .SetProperty(j => j.LockedBy, (Guid?)null)
                .SetProperty(j => j.LockedUntil, (DateTime?)null),
                cancellationToken);

        if (updatedRows == 0)
        {
            _logger.LogWarning(
                "Could not record failure for job {JobId}: ownership expired or state changed.",
                jobId);
            return;
        }
        MemoryMetrics.IndexingAttemptFailures.Add(1);
        if (exhausted)
        {
            _logger.LogError(
                "Indexing job {JobId} failed after attempt {Attempt}. Failure type: {FailureType}.",
                jobId, attempt, error);
        }
        else
        {
            _logger.LogWarning(
                "Indexing job {JobId} failed on attempt {Attempt}. Retry eligible at {NextAttemptAt}. Failure type: {FailureType}.",
                jobId, attempt, nextAttemptAt, error);
        }
    }
}
