using System.Collections.Concurrent;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.AI;
using Xunit;

public class MemoryDeletionTests
{
    private static IConfiguration Config => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Memory:CollectionName"] = "deletion-test-collection",
            ["Memory:Indexing:PollIntervalSeconds"] = "1",
            ["Memory:Indexing:InitialRetryDelaySeconds"] = "1",
            ["Memory:Indexing:MaxRetryDelaySeconds"] = "1",
            ["Memory:Indexing:MaxAttempts"] = "1"
        }).Build();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delete_AtomicallyQueuesScopedCleanupAndCascadesJobs(bool companionDelete)
    {
        await using var fixture = await Fixture.SqliteAsync();
        var ids = await SeedAsync(fixture.Options, conversations: 2);
        await using (var db = new CompanionDbContext(fixture.Options))
        {
            if (companionDelete) await new CompanionService(db, Config).DeleteAsync(ids.Companion, "owner");
            else await Chat(db).DeleteConversationAsync(ids.Conversations[0], "owner");
        }
        await using var check = new CompanionDbContext(fixture.Options);
        var jobs = await check.MemoryDeletionJobs.ToListAsync();
        Assert.Equal(companionDelete ? 2 : 1, jobs.Count);
        Assert.All(jobs, j =>
        {
            Assert.Equal("owner", j.UserId);
            Assert.Equal("deletion-test-collection", j.CollectionName);
            Assert.Contains(j.ConversationId, ids.Conversations);
            Assert.Null(j.CompletedAt);
        });
        Assert.Equal(companionDelete ? 0 : 1, await check.Conversations.CountAsync());
        Assert.Equal(companionDelete ? 0 : 1, await check.ConversationMessages.CountAsync());
        Assert.Equal(companionDelete ? 0 : 1, await check.MessageIndexingJobs.CountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnauthorizedDelete_DoesNotQueueOrDeleteAnything(bool companionDelete)
    {
        await using var fixture = await Fixture.SqliteAsync();
        var ids = await SeedAsync(fixture.Options);
        await using var db = new CompanionDbContext(fixture.Options);
        if (companionDelete)
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                new CompanionService(db, Config).DeleteAsync(ids.Companion, "another-owner"));
        else
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                Chat(db).DeleteConversationAsync(ids.Conversations[0], "another-owner"));
        Assert.Empty(await db.MemoryDeletionJobs.ToListAsync());
        Assert.Equal(1, await db.Conversations.CountAsync());
    }

    [Fact]
    public async Task SqlDeletionFailure_RollsBackCleanupOutboxToo()
    {
        await using var fixture = await Fixture.SqliteAsync();
        var ids = await SeedAsync(fixture.Options);
        await using (var db = new CompanionDbContext(fixture.Options))
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER prevent_delete BEFORE DELETE ON Conversations
                BEGIN SELECT RAISE(ABORT, 'Synthetic deletion failure'); END;
                """);
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                Chat(db).DeleteConversationAsync(ids.Conversations[0], "owner"));
        }
        await using var check = new CompanionDbContext(fixture.Options);
        Assert.Empty(await check.MemoryDeletionJobs.ToListAsync());
        Assert.Equal(1, await check.Conversations.CountAsync());
        Assert.Equal(1, await check.MessageIndexingJobs.CountAsync());
    }

    [Fact]
    public async Task CleanupFailure_PersistsRetryAndRecoversAfterWorkerRestart()
    {
        await using var fixture = await Fixture.SqliteAsync();
        var ids = await SeedAsync(fixture.Options);
        await using (var db = new CompanionDbContext(fixture.Options))
        {
            await Chat(db).DeleteConversationAsync(ids.Conversations[0], "owner");
            // Deletion must keep retrying even beyond the indexing attempt cap.
            await db.MemoryDeletionJobs.ExecuteUpdateAsync(s => s.SetProperty(j => j.Attempts, 2));
        }
        var memory = new FakeMemory { FailDeletion = true };
        using (var provider = Provider(fixture.Options, memory))
        {
            var worker = provider.GetRequiredService<MessageIndexingWorker>();
            await worker.StartAsync(default);
            try
            {
                await UntilAsync(fixture.Options, async db =>
                    await db.MemoryDeletionJobs.AnyAsync(j => j.LastError != null));
            }
            finally { await worker.StopAsync(default); }
        }
        await using (var check = new CompanionDbContext(fixture.Options))
        {
            var job = await check.MemoryDeletionJobs.SingleAsync();
            Assert.Equal(nameof(InvalidOperationException), job.LastError);
            Assert.Null(job.CompletedAt);
            Assert.Null(job.LockedBy);
            Assert.True(job.NextAttemptAt > job.CreatedAt);
        }
        memory.FailDeletion = false;
        using (var provider = Provider(fixture.Options, memory))
        {
            var worker = provider.GetRequiredService<MessageIndexingWorker>();
            await worker.StartAsync(default);
            try
            {
                await UntilAsync(fixture.Options, async db =>
                    await db.MemoryDeletionJobs.AnyAsync(j => j.CompletedAt != null));
            }
            finally { await worker.StopAsync(default); }
        }
        await using var completed = new CompanionDbContext(fixture.Options);
        var result = await completed.MemoryDeletionJobs.SingleAsync();
        Assert.True(result.Attempts >= 2);
        Assert.Null(result.LastError);
        Assert.False(memory.IndexingStarted.Task.IsCompleted);
        Assert.Equal(("deletion-test-collection", "owner", ids.Conversations[0]), memory.LastDeletion);
    }

    [Fact]
    public async Task CleanupWithReplacedOwner_CannotAcknowledgeTheNewOwnersJob()
    {
        await using var fixture = await Fixture.SqliteAsync();
        var ids = await SeedAsync(fixture.Options);
        await using (var db = new CompanionDbContext(fixture.Options))
            await Chat(db).DeleteConversationAsync(ids.Conversations[0], "owner");
        var replacement = Guid.NewGuid();
        var memory = new FakeMemory
        {
            AfterDeletion = async () =>
            {
                await using var db = new CompanionDbContext(fixture.Options);
                await db.MemoryDeletionJobs.ExecuteUpdateAsync(s => s
                    .SetProperty(j => j.LockedBy, (Guid?)replacement)
                    .SetProperty(j => j.LockedUntil, (DateTime?)DateTime.UtcNow.AddMinutes(5)));
            }
        };
        using var provider = Provider(fixture.Options, memory);
        var worker = provider.GetRequiredService<MessageIndexingWorker>();
        await worker.StartAsync(default);
        try
        {
            await UntilAsync(fixture.Options, async db =>
                await db.MemoryDeletionJobs.AnyAsync(j => j.LockedBy == replacement));
        }
        finally { await worker.StopAsync(default); }
        await using var check = new CompanionDbContext(fixture.Options);
        var job = await check.MemoryDeletionJobs.SingleAsync();
        Assert.Equal(replacement, job.LockedBy);
        Assert.Null(job.CompletedAt);
        Assert.Null(job.LastError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "SqlServer")]
    public async Task ConcurrentDelete_WaitsForIndexingThenRemovesItsVector(bool companionDelete)
    {
        await using var fixture = await Fixture.SqlServerAsync();
        var ids = await SeedAsync(fixture.Options);
        var memory = new FakeMemory { PauseIndexing = true };
        using var provider = Provider(fixture.Options, memory);
        var worker = provider.GetRequiredService<MessageIndexingWorker>();
        await worker.StartAsync(default);
        Task? deletion = null;
        try
        {
            await memory.IndexingStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            deletion = Task.Run(async () =>
            {
                await using var db = new CompanionDbContext(fixture.Options);
                if (companionDelete) await new CompanionService(db, Config).DeleteAsync(ids.Companion, "owner");
                else await Chat(db).DeleteConversationAsync(ids.Conversations[0], "owner");
            });
            await Task.Delay(250);
            Assert.False(deletion.IsCompleted, "Deletion must wait while the source is being indexed.");
            memory.ReleaseIndexing.TrySetResult();
            await deletion.WaitAsync(TimeSpan.FromSeconds(15));
            await UntilAsync(fixture.Options, async db =>
                await db.MemoryDeletionJobs.AnyAsync(j => j.CompletedAt != null));
            Assert.Empty(memory.Points);
            await using var check = new CompanionDbContext(fixture.Options);
            Assert.Empty(await check.Conversations.ToListAsync());
            Assert.Empty(await check.MessageIndexingJobs.ToListAsync());
        }
        finally
        {
            memory.ReleaseIndexing.TrySetResult();
            if (deletion is not null) await deletion.WaitAsync(TimeSpan.FromSeconds(15));
            await worker.StopAsync(default);
        }
    }

    private static ChatServices Chat(CompanionDbContext db) => new(
        null!, db, new ChatOptions(), NullLogger<ChatServices>.Instance, null!, Config);

    private static ServiceProvider Provider(DbContextOptions<CompanionDbContext> options, FakeMemory memory)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Config);
        services.AddScoped(_ => new CompanionDbContext(options));
        services.AddSingleton<IMessageMemoryService>(memory);
        services.AddSingleton<IMemoryDeletionService>(memory);
        services.AddSingleton<MessageIndexingWorker>();
        return services.BuildServiceProvider();
    }

    private static async Task UntilAsync(DbContextOptions<CompanionDbContext> options,
        Func<CompanionDbContext, Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (true)
        {
            await using var db = new CompanionDbContext(options);
            if (await condition(db)) return;
            await Task.Delay(25, timeout.Token);
        }
    }

    private static async Task<(Guid Companion, Guid[] Conversations)> SeedAsync(
        DbContextOptions<CompanionDbContext> options, int conversations = 1)
    {
        await using var db = new CompanionDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var user = new ApplicationUser { Id = "owner", UserName = "owner" };
        var companion = new Companion { User = user, UserId = user.Id, Name = "Deletion fixture" };
        var ids = new List<Guid>();
        for (var i = 0; i < conversations; i++)
        {
            var conversation = new Conversation { User = user, UserId = user.Id, Companion = companion };
            db.Conversations.Add(conversation);
            ids.Add(conversation.Id);
            var message = new ConversationMessage
            {
                ConversationId = conversation.Id, Content = "Synthetic deletion fixture", Role = "user"
            };
            db.MessageIndexingJobs.Add(new MessageIndexingJob { Message = message, MessageId = message.Id });
        }
        await db.SaveChangesAsync();
        return (companion.Id, ids.ToArray());
    }

    private sealed class FakeMemory : IMessageMemoryService, IMemoryDeletionService
    {
        public bool PauseIndexing { get; init; }
        public bool FailDeletion { get; set; }
        public Func<Task>? AfterDeletion { get; init; }
        public TaskCompletionSource IndexingStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseIndexing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentDictionary<Guid, Guid> Points { get; } = new();
        public (string, string, Guid) LastDeletion { get; private set; }
        public async Task IndexMessageAsync(ConversationMessage message, string userId,
            CancellationToken cancellationToken = default)
        {
            IndexingStarted.TrySetResult();
            if (PauseIndexing) await ReleaseIndexing.Task.WaitAsync(cancellationToken);
            Points[message.Id] = message.ConversationId;
        }
        public async Task DeleteConversationAsync(string collectionName, string userId, Guid conversationId,
            CancellationToken cancellationToken = default)
        {
            if (FailDeletion) throw new InvalidOperationException("Synthetic secret must not be persisted");
            LastDeletion = (collectionName, userId, conversationId);
            foreach (var point in Points.Where(p => p.Value == conversationId)) Points.TryRemove(point.Key, out _);
            if (AfterDeletion is not null) await AfterDeletion();
        }
    }

    private sealed class Fixture : IAsyncDisposable
    {
        public DbContextOptions<CompanionDbContext> Options { get; }
        private readonly SqliteConnection? _connection;
        private Fixture(DbContextOptions<CompanionDbContext> options, SqliteConnection? connection = null)
            => (Options, _connection) = (options, connection);
        public static async Task<Fixture> SqliteAsync()
        {
            // Each concurrent observer/worker needs its own connection. The open
            // anchor only keeps this named in-memory database alive for the test.
            var connection = new SqliteConnection($"Data Source=deletion-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");
            await connection.OpenAsync();
            return new Fixture(new DbContextOptionsBuilder<CompanionDbContext>().UseSqlite(connection.ConnectionString).Options, connection);
        }
        public static Task<Fixture> SqlServerAsync()
        {
            var connection = Environment.GetEnvironmentVariable("COMPANION_TEST_SQLSERVER_CONNECTION_STRING")
                ?? throw new InvalidOperationException("SQL Server test connection is required.");
            var builder = new SqlConnectionStringBuilder(connection)
            {
                InitialCatalog = $"CompanionDeletionTests_{Guid.NewGuid():N}"
            };
            return Task.FromResult(new Fixture(new DbContextOptionsBuilder<CompanionDbContext>()
                .UseSqlServer(builder.ConnectionString).Options));
        }
        public async ValueTask DisposeAsync()
        {
            if (_connection is not null) await _connection.DisposeAsync();
            else
            {
                await using var db = new CompanionDbContext(Options);
                await db.Database.EnsureDeletedAsync();
            }
        }
    }
}
