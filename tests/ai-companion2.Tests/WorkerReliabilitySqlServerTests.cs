using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

[Trait("Category", "SqlServer")]
public class WorkerReliabilitySqlServerTests
{
    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    public async Task ExpiredExhaustedClaim_IsFailedWithoutAnotherIndexCall(int attempts)
    {
        await using var fixture = await Fixture.CreateAsync(attempts);
        await fixture.UpdateAsync(db => db.MessageIndexingJobs.ExecuteUpdateAsync(s => s
            .SetProperty(j => j.LockedBy, (Guid?)Guid.NewGuid())
            .SetProperty(j => j.LockedUntil, (DateTime?)DateTime.UtcNow.AddSeconds(-1))
            // An exhausted job must retire even if its retry timestamp is later.
            .SetProperty(j => j.NextAttemptAt, DateTime.UtcNow.AddHours(1))));
        var memory = new PausedMemory();
        using var provider = fixture.Provider(memory);
        var worker = provider.GetRequiredService<MessageIndexingWorker>();
        await worker.StartAsync(default);
        try { await fixture.UntilAsync(j => j.FailedAt != null); }
        finally { await worker.StopAsync(default); }
        var job = await fixture.ReadAsync();
        Assert.Equal(attempts, job.Attempts);
        Assert.Equal("RetryLimitExceeded", job.LastError);
        Assert.Null(job.CompletedAt);
        Assert.Null(job.LockedBy);
        Assert.Null(job.LockedUntil);
        Assert.Equal(0, memory.Calls);
    }

    [Fact]
    public async Task ActiveFinalAttempt_IsNotRetiredBeforeItsLockExpires()
    {
        await using var fixture = await Fixture.CreateAsync(attempts: 4);
        var memory = new PausedMemory();
        using var firstProvider = fixture.Provider(memory);
        using var secondProvider = fixture.Provider(memory);
        var first = firstProvider.GetRequiredService<MessageIndexingWorker>();
        var second = secondProvider.GetRequiredService<MessageIndexingWorker>();
        await first.StartAsync(default);
        try
        {
            await memory.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await second.StartAsync(default);
            await Task.Delay(250);
            var active = await fixture.ReadAsync();
            Assert.Equal(5, active.Attempts);
            Assert.Null(active.FailedAt);
            Assert.NotNull(active.LockedBy);
            Assert.Equal(1, memory.Calls);
            memory.Release.TrySetResult();
            await fixture.UntilAsync(j => j.CompletedAt != null);
        }
        finally
        {
            memory.Release.TrySetResult();
            await first.StopAsync(default);
            await second.StopAsync(default);
        }
        var completed = await fixture.ReadAsync();
        Assert.Equal(5, completed.Attempts);
        Assert.Null(completed.FailedAt);
        Assert.Equal(1, memory.Calls);
    }

    [Fact]
    public async Task ShutdownDuringFinalAttempt_RestartRetiresExpiredClaim()
    {
        await using var fixture = await Fixture.CreateAsync(attempts: 0);
        var memory = new PausedMemory();
        var settings = new Dictionary<string, string?>
        {
            ["Memory:Indexing:MaxAttempts"] = "1",
            ["Memory:Indexing:ProcessingTimeoutSeconds"] = "2",
            ["Memory:Indexing:LockDurationSeconds"] = "3"
        };
        using (var provider = fixture.Provider(memory, settings: settings))
        {
            var worker = provider.GetRequiredService<MessageIndexingWorker>();
            await worker.StartAsync(default);
            await memory.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await worker.StopAsync(default);
        }
        var abandoned = await fixture.ReadAsync();
        Assert.Equal(1, abandoned.Attempts);
        Assert.NotNull(abandoned.LockedBy);
        Assert.Null(abandoned.FailedAt);
        Assert.Null(abandoned.CompletedAt);
        using (var provider = fixture.Provider(memory, settings: settings))
        {
            var restarted = provider.GetRequiredService<MessageIndexingWorker>();
            await restarted.StartAsync(default);
            try { await fixture.UntilAsync(j => j.FailedAt != null); }
            finally { await restarted.StopAsync(default); }
        }
        var failed = await fixture.ReadAsync();
        Assert.Equal(1, failed.Attempts);
        Assert.Equal(1, memory.Calls);
        Assert.Equal("RetryLimitExceeded", failed.LastError);
        Assert.Null(failed.LockedBy);
    }

    [Fact]
    public async Task ExpiredClaimBelowLimit_IsRecoveredAndCompletesFinalAttempt()
    {
        await using var fixture = await Fixture.CreateAsync(attempts: 4);
        await fixture.UpdateAsync(db => db.MessageIndexingJobs.ExecuteUpdateAsync(s => s
            .SetProperty(j => j.LockedBy, (Guid?)Guid.NewGuid())
            .SetProperty(j => j.LockedUntil, (DateTime?)DateTime.UtcNow.AddSeconds(-1))));
        var memory = new PausedMemory();
        memory.Release.TrySetResult();
        using var provider = fixture.Provider(memory);
        var worker = provider.GetRequiredService<MessageIndexingWorker>();
        await worker.StartAsync(default);
        try { await fixture.UntilAsync(j => j.CompletedAt != null); }
        finally { await worker.StopAsync(default); }
        var job = await fixture.ReadAsync();
        Assert.Equal(5, job.Attempts);
        Assert.Null(job.FailedAt);
        Assert.Null(job.LockedBy);
        Assert.Equal(1, memory.Calls);
    }

    [Fact]
    public async Task TwoWorkersReadingSameCandidate_OnlyOneClaimAndIndexCallWins()
    {
        var barrier = new CandidateBarrier();
        await using var fixture = await Fixture.CreateAsync(attempts: 4, interceptor: barrier);
        var memory = new PausedMemory();
        using var firstProvider = fixture.Provider(memory);
        using var secondProvider = fixture.Provider(memory);
        var first = firstProvider.GetRequiredService<MessageIndexingWorker>();
        var second = secondProvider.GetRequiredService<MessageIndexingWorker>();
        await first.StartAsync(default);
        await second.StartAsync(default);
        try
        {
            await barrier.BothSelected.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await memory.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            // Force both SELECTs to race before either conditional UPDATE.
            await Task.Delay(250);
            var claimed = await fixture.ReadAsync();
            Assert.Equal(5, claimed.Attempts);
            Assert.Null(claimed.FailedAt);
            Assert.Equal(1, memory.Calls);
            memory.Release.TrySetResult();
            await fixture.UntilAsync(j => j.CompletedAt != null);
        }
        finally
        {
            barrier.BothSelected.TrySetResult();
            memory.Release.TrySetResult();
            await first.StopAsync(default);
            await second.StopAsync(default);
        }
        Assert.Equal(1, memory.Calls);
        Assert.Equal(5, (await fixture.ReadAsync()).Attempts);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task StaleOwner_CannotCompleteOrFailJob(bool replaceOwner, bool failIndexing)
    {
        await using var fixture = await Fixture.CreateAsync(attempts: 0);
        var memory = new PausedMemory { Fail = failIndexing };
        var logger = new GuardLogger();
        using var provider = fixture.Provider(memory, logger: logger);
        var worker = provider.GetRequiredService<MessageIndexingWorker>();
        await worker.StartAsync(default);
        MessageIndexingJob expected;
        try
        {
            await memory.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var active = await fixture.ReadAsync();
            var owner = replaceOwner ? Guid.NewGuid() : active.LockedBy;
            var expiry = replaceOwner ? DateTime.UtcNow.AddMinutes(5) : DateTime.UtcNow.AddSeconds(-1);
            await fixture.UpdateAsync(db => db.MessageIndexingJobs.ExecuteUpdateAsync(s => s
                .SetProperty(j => j.LockedBy, owner)
                .SetProperty(j => j.LockedUntil, (DateTime?)expiry)
                .SetProperty(j => j.LastError, "ReplacementOwnerState")
                .SetProperty(j => j.NextAttemptAt, DateTime.UtcNow.AddHours(1))));
            expected = await fixture.ReadAsync();
            memory.Release.TrySetResult();
            await logger.Rejected.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            memory.Release.TrySetResult();
            await worker.StopAsync(default);
        }
        var actual = await fixture.ReadAsync();
        Assert.Equal(expected.LockedBy, actual.LockedBy);
        Assert.Equal(expected.LockedUntil, actual.LockedUntil);
        Assert.Equal(expected.NextAttemptAt, actual.NextAttemptAt);
        Assert.Equal(expected.LastError, actual.LastError);
        Assert.Equal(1, actual.Attempts);
        Assert.Null(actual.CompletedAt);
        Assert.Null(actual.FailedAt);
    }

    private sealed class PausedMemory : IMessageMemoryService
    {
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);
        public bool Fail { get; init; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task IndexMessageAsync(ConversationMessage message, string userId,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
            Started.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            if (Fail) throw new InvalidOperationException("Synthetic failure");
        }
    }

    private sealed class CandidateBarrier : DbCommandInterceptor
    {
        private int _selected;
        public TaskCompletionSource BothSelected { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("SELECT TOP(1)") &&
                command.CommandText.Contains("FROM [MessageIndexingJobs]"))
            {
                var selected = Interlocked.Increment(ref _selected);
                if (selected == 2) BothSelected.TrySetResult();
                if (selected <= 2) await BothSelected.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            return result;
        }
    }

    private sealed class GuardLogger : ILogger<MessageIndexingWorker>
    {
        public TaskCompletionSource Rejected { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (formatter(state, exception).StartsWith("Could not ")) Rejected.TrySetResult();
        }
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly DbContextOptions<CompanionDbContext> _options;
        private Fixture(DbContextOptions<CompanionDbContext> options) => _options = options;
        public static async Task<Fixture> CreateAsync(int attempts, DbCommandInterceptor? interceptor = null)
        {
            var connection = Environment.GetEnvironmentVariable("COMPANION_TEST_SQLSERVER_CONNECTION_STRING")
                ?? throw new InvalidOperationException("SQL Server test connection is required.");
            var builder = new SqlConnectionStringBuilder(connection)
            {
                InitialCatalog = $"CompanionWorkerTests_{Guid.NewGuid():N}"
            };
            var options = new DbContextOptionsBuilder<CompanionDbContext>().UseSqlServer(builder.ConnectionString);
            if (interceptor is not null) options.AddInterceptors(interceptor);
            var fixture = new Fixture(options.Options);
            try
            {
                await using var db = new CompanionDbContext(fixture._options);
                await db.Database.EnsureCreatedAsync();
                var user = new ApplicationUser { Id = "worker-owner", UserName = "worker-owner" };
                var companion = new Companion { User = user, UserId = user.Id, Name = "Worker fixture" };
                var conversation = new Conversation { User = user, UserId = user.Id, Companion = companion };
                db.Conversations.Add(conversation);
                var message = new ConversationMessage
                {
                    ConversationId = conversation.Id, Role = "user", Content = "Synthetic worker fixture"
                };
                db.MessageIndexingJobs.Add(new MessageIndexingJob
                {
                    Message = message, MessageId = message.Id, Attempts = attempts,
                    NextAttemptAt = DateTime.UtcNow.AddMinutes(-1)
                });
                await db.SaveChangesAsync();
                return fixture;
            }
            catch { await fixture.DisposeAsync(); throw; }
        }
        public ServiceProvider Provider(PausedMemory memory,
            Dictionary<string, string?>? settings = null, GuardLogger? logger = null)
        {
            var values = new Dictionary<string, string?> { ["Memory:Indexing:PollIntervalSeconds"] = "1" };
            if (settings is not null) foreach (var item in settings) values[item.Key] = item.Value;
            var services = new ServiceCollection();
            services.AddLogging();
            if (logger is not null) services.AddSingleton<ILogger<MessageIndexingWorker>>(logger);
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
            services.AddScoped(_ => new CompanionDbContext(_options));
            services.AddSingleton<IMessageMemoryService>(memory);
            services.AddSingleton<MessageIndexingWorker>();
            return services.BuildServiceProvider();
        }
        public async Task UpdateAsync(Func<CompanionDbContext, Task> update)
        {
            await using var db = new CompanionDbContext(_options);
            await update(db);
        }
        public async Task<MessageIndexingJob> ReadAsync()
        {
            await using var db = new CompanionDbContext(_options);
            return await db.MessageIndexingJobs.AsNoTracking().SingleAsync();
        }
        public async Task UntilAsync(Func<MessageIndexingJob, bool> condition)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (!condition(await ReadAsync())) await Task.Delay(25, timeout.Token);
        }
        public async ValueTask DisposeAsync()
        {
            await using var db = new CompanionDbContext(_options);
            await db.Database.EnsureDeletedAsync();
        }
    }
}
