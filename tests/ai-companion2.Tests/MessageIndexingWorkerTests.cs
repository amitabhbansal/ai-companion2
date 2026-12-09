using Microsoft.Extensions.Configuration;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics.Metrics;
using Xunit;

[CollectionDefinition("Memory metric observations", DisableParallelization = true)]
public class MemoryMetricObservationCollection { }

[Collection("Memory metric observations")]
public class MessageIndexingWorkerTests
{
    [Fact]
    public async Task QueuedJobs_CompleteWithoutWaitingForIdlePollInterval()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                // Both jobs must finish well before this interval elapses.
                ["Memory:Indexing:PollIntervalSeconds"] = "60"
            }).Build());
        services.AddDbContext<CompanionDbContext>(o => o.UseSqlite(connection));
        var memory = new RecordingMemoryService();
        services.AddSingleton<IMessageMemoryService>(memory);
        services.AddSingleton<MessageIndexingWorker>();
        await using var provider = services.BuildServiceProvider();

        var messageIds = new List<Guid>();
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            await db.Database.EnsureCreatedAsync();
            var user = new ApplicationUser { Id = "drain-test", UserName = "drain-test" };
            var companion = new Companion { User = user, UserId = user.Id, Name = "Test" };
            var conversation = new Conversation
            {
                User = user, UserId = user.Id, Companion = companion
            };
            db.Conversations.Add(conversation);
            for (var i = 0; i < 2; i++)
            {
                var message = new ConversationMessage
                {
                    ConversationId = conversation.Id, Role = "user", Content = $"Synthetic {i}"
                };
                messageIds.Add(message.Id);
                db.MessageIndexingJobs.Add(new MessageIndexingJob
                {
                    Message = message, MessageId = message.Id,
                    NextAttemptAt = DateTime.UtcNow.AddMinutes(-1).AddSeconds(i)
                });
            }
            await db.SaveChangesAsync();
        }

        var worker = provider.GetRequiredService<MessageIndexingWorker>();
        using var metrics = new PendingMetricListener();
        await worker.StartAsync(CancellationToken.None);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                await using var scope = provider.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
                var jobs = await db.MessageIndexingJobs.AsNoTracking().ToListAsync(timeout.Token);
                if (jobs.All(j => j.CompletedAt is not null))
                {
                    Assert.Equal(2, jobs.Count);
                    Assert.All(jobs, j =>
                    {
                        Assert.Equal(1, j.Attempts);
                        Assert.Null(j.FailedAt);
                        Assert.Null(j.LockedBy);
                        Assert.Null(j.LockedUntil);
                    });
                    break;
                }
                await Task.Delay(20, timeout.Token);
            }
            await metrics.ZeroRecorded.Task.WaitAsync(timeout.Token);
        }
        finally
        {
            using var stopTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await worker.StopAsync(stopTimeout.Token);
        }

        Assert.Equal(messageIds, memory.MessageIds.ToArray());
        Assert.Equal(new long[] { 2, 1, 0 }, metrics.Values.ToArray());
    }

    [Fact]
    public async Task PendingMetric_IncludesReservedAndRetryJobsButExcludesTerminalJobs()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddDbContext<CompanionDbContext>(o => o.UseSqlite(connection));
        var memory = new RecordingMemoryService();
        services.AddSingleton<IMessageMemoryService>(memory);
        services.AddSingleton<MessageIndexingWorker>();
        await using var provider = services.BuildServiceProvider();
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            await db.Database.EnsureCreatedAsync();
            var user = new ApplicationUser { Id = "pending-test", UserName = "pending-test" };
            var companion = new Companion { User = user, UserId = user.Id, Name = "Test" };
            var conversation = new Conversation { User = user, UserId = user.Id, Companion = companion };
            db.Conversations.Add(conversation);
            for (var i = 0; i < 4; i++)
            {
                var message = new ConversationMessage
                {
                    ConversationId = conversation.Id, Role = "user", Content = $"Synthetic {i}"
                };
                db.MessageIndexingJobs.Add(new MessageIndexingJob
                {
                    Message = message, MessageId = message.Id,
                    NextAttemptAt = i == 0 ? DateTime.UtcNow.AddHours(1) : DateTime.UtcNow,
                    LockedBy = i == 1 ? Guid.NewGuid() : null,
                    LockedUntil = i == 1 ? DateTime.UtcNow.AddHours(1) : null,
                    CompletedAt = i == 2 ? DateTime.UtcNow : null,
                    FailedAt = i == 3 ? DateTime.UtcNow : null
                });
            }
            await db.SaveChangesAsync();
        }
        using var metrics = new PendingMetricListener();
        var worker = provider.GetRequiredService<MessageIndexingWorker>();
        await worker.StartAsync(default);
        try
        {
            Assert.Equal(2L, await metrics.FirstRecorded.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        }
        finally { await worker.StopAsync(default); }
        Assert.Empty(memory.MessageIds);
    }

    [Theory]
    [InlineData(0, false, 5, 10, 300)]
    [InlineData(4, true, 5, 10, 300)]
    [InlineData(1, true, 2, 20, 300)]
    [InlineData(2, false, 5, 20, 30)]
    public async Task ProcessingFailure_RecordsRetryOrTerminalFailure(
        int previousAttempts, bool expectedFailed, int maxAttempts,
        int initialDelaySeconds, int maxDelaySeconds)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Memory:Indexing:MaxAttempts"] = maxAttempts.ToString(),
                ["Memory:Indexing:InitialRetryDelaySeconds"] = initialDelaySeconds.ToString(),
                ["Memory:Indexing:MaxRetryDelaySeconds"] = maxDelaySeconds.ToString()
            }).Build());
        services.AddDbContext<CompanionDbContext>(o => o.UseSqlite(connection));
        services.AddSingleton<IMessageMemoryService, FailingMemoryService>();
        services.AddSingleton<MessageIndexingWorker>();
        await using var provider = services.BuildServiceProvider();

        var jobId = Guid.NewGuid();
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
            await db.Database.EnsureCreatedAsync();
            var user = new ApplicationUser { Id = "worker-test", UserName = "worker-test" };
            var companion = new Companion { User = user, UserId = user.Id, Name = "Test" };
            var conversation = new Conversation
            {
                User = user, UserId = user.Id, Companion = companion
            };
            db.Conversations.Add(conversation);
            var message = new ConversationMessage
            {
                ConversationId = conversation.Id, Role = "user", Content = "Synthetic test"
            };
            db.MessageIndexingJobs.Add(new MessageIndexingJob
            {
                Id = jobId, Message = message, MessageId = message.Id,
                Attempts = previousAttempts, NextAttemptAt = DateTime.UtcNow.AddMinutes(-1)
            });
            await db.SaveChangesAsync();
        }

        var worker = provider.GetRequiredService<MessageIndexingWorker>();
        var startedAt = DateTime.UtcNow;
        await worker.StartAsync(CancellationToken.None);
        MessageIndexingJob? result = null;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                // Never share the worker's scoped context with the observer.
                await using var scope = provider.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CompanionDbContext>();
                result = await db.MessageIndexingJobs.AsNoTracking()
                    .SingleAsync(j => j.Id == jobId, timeout.Token);
                if (result.LastError is not null)
                    break;
                await Task.Delay(20, timeout.Token);
            }
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        Assert.NotNull(result);
        Assert.Equal(previousAttempts + 1, result.Attempts);
        Assert.Null(result.CompletedAt);
        Assert.Null(result.LockedBy);
        Assert.Null(result.LockedUntil);
        Assert.Equal(nameof(InvalidOperationException), result.LastError);
        Assert.Equal(expectedFailed, result.FailedAt.HasValue);
        if (!expectedFailed)
            Assert.True(result.NextAttemptAt >= startedAt.AddSeconds(
                Math.Min(maxDelaySeconds, initialDelaySeconds * Math.Pow(2, previousAttempts))));
    }

    private sealed class PendingMetricListener : IDisposable
    {
        private readonly MeterListener _listener = new();
        public System.Collections.Concurrent.ConcurrentQueue<long> Values { get; } = new();
        public TaskCompletionSource<long> FirstRecorded { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ZeroRecorded { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public PendingMetricListener()
        {
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == MemoryMetrics.MeterName &&
                    instrument.Name == "companion.memory.indexing.pending")
                    listener.EnableMeasurementEvents(instrument);
            };
            _listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
            {
                Values.Enqueue(value);
                FirstRecorded.TrySetResult(value);
                if (value == 0) ZeroRecorded.TrySetResult();
            });
            _listener.Start();
        }

        public void Dispose() => _listener.Dispose();
    }

    private sealed class RecordingMemoryService : IMessageMemoryService
    {
        public System.Collections.Concurrent.ConcurrentQueue<Guid> MessageIds { get; } = new();

        public Task IndexMessageAsync(
            ConversationMessage message, string userId,
            CancellationToken cancellationToken = default)
        {
            MessageIds.Enqueue(message.Id);
            return Task.CompletedTask;
        }
    }

    private sealed class FailingMemoryService : IMessageMemoryService
    {
        public Task IndexMessageAsync(
            ConversationMessage message, string userId,
            CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Synthetic private detail must not be stored.");
    }
}
