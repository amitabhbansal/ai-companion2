using Microsoft.Extensions.Configuration;
using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public class ChatServicesTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SendAsync_SendsLatest20MessagesIncludingCurrentOnce(bool streaming)
    {
        // Arrange: keep this connection open so the temporary database survives
        // across the separate seeding and service contexts.
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<CompanionDbContext>()
            .UseSqlite(connection)
            .Options;

        await AssertLatest20MessagesAsync(options, streaming);
    }

    [Theory]
    [InlineData(false, "mixed")]
    [InlineData(true, "mixed")]
    [InlineData(false, "failure")]
    [InlineData(true, "failure")]
    [InlineData(false, "configured")]
    [InlineData(true, "configured")]
    public async Task SendAsync_RecallsOnlyAuthorizedOlderMessagesOrFallsBack(
        bool streaming, string memoryScenario)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<CompanionDbContext>()
            .UseSqlite(connection).Options;
        await AssertLatest20MessagesAsync(options, streaming, memoryScenario: memoryScenario);
    }

    [Fact]
    [Trait("Category", "SqlServer")]
    public async Task SendAsync_WithSameTimestamp_UsesSqlServerGuidOrder()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            "COMPANION_TEST_SQLSERVER_CONNECTION_STRING")
            ?? throw new InvalidOperationException(
                "Set COMPANION_TEST_SQLSERVER_CONNECTION_STRING to a SQL Server connection " +
                "with permission to create and drop temporary test databases.");

        // Never create tables in, or delete, the configured application database.
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"CompanionHistoryTests_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<CompanionDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        try
        {
            await AssertLatest20MessagesAsync(options, streaming: false, sameTimestamp: true);
        }
        finally
        {
            await using var cleanupDb = new CompanionDbContext(options);
            await cleanupDb.Database.EnsureDeletedAsync();
        }
    }

    private static async Task AssertLatest20MessagesAsync(
        DbContextOptions<CompanionDbContext> options,
        bool streaming,
        bool sameTimestamp = false,
        string? memoryScenario = null)
    {
        const string userId = "regression-user";
        var conversationId = Guid.NewGuid();
        var messageIds = new Dictionary<int, Guid>();
        var foreignMessageId = Guid.NewGuid();

        await using (var seedDb = new CompanionDbContext(options))
        {
            await seedDb.Database.EnsureCreatedAsync();
            var user = new ApplicationUser { Id = userId, UserName = userId };
            var companion = new Companion
            {
                User = user,
                UserId = userId,
                Name = "Test Companion",
                RelationshipType = "friend",
                Personality = "patient",
                CommunicationStyle = "brief"
            };
            seedDb.Conversations.Add(new Conversation
            {
                Id = conversationId,
                User = user,
                UserId = userId,
                Companion = companion
            });

            var start = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            for (var number = 1; number <= 24; number++)
            {
                var message = new ConversationMessage
                {
                    // These IDs sort m06 first in SQL Server, but m07 first in .NET.
                    Id = sameTimestamp ? number switch
                    {
                        6 => Guid.Parse("00000001-0000-0000-0000-000000000000"),
                        7 => Guid.Parse("00000000-0000-0000-0000-000000000001"),
                        _ => Guid.NewGuid()
                    } : Guid.NewGuid(),
                    ConversationId = conversationId,
                    Role = number % 2 == 1 ? "user" : "assistant",
                    Content = $"m{number:00}",
                    CreatedAt = start.AddSeconds(sameTimestamp && number == 7 ? 6 : number)
                };
                messageIds[number] = message.Id;
                seedDb.ConversationMessages.Add(message);
            }

            if (memoryScenario == "mixed")
            {
                var otherUser = new ApplicationUser { Id = "other-owner", UserName = "other-owner" };
                var otherCompanion = new Companion { User = otherUser, UserId = otherUser.Id, Name = "Other" };
                var otherConversation = new Conversation { User = otherUser, UserId = otherUser.Id, Companion = otherCompanion };
                seedDb.Conversations.Add(otherConversation);
                seedDb.ConversationMessages.Add(new ConversationMessage
                {
                    Id = foreignMessageId, ConversationId = otherConversation.Id,
                    Role = "user", Content = "PRIVATE OTHER USER TEXT", CreatedAt = start
                });
            }

            await seedDb.SaveChangesAsync();
        }

        // A fresh context prevents EF's tracked seed entities from affecting the test.
        await using var db = new CompanionDbContext(options);
        using var client = new CapturingChatClient();
        var memorySearch = new StubMessageMemorySearchService(
            memoryScenario == "configured"
                ? new[] { messageIds[3], messageIds[1], messageIds[2] }
                : memoryScenario == "mixed"
                    ? new[] { foreignMessageId, messageIds[6], messageIds[3] }
                    : Array.Empty<Guid>(),
            throwOnSearch: memoryScenario == "failure");
        var service = new ChatServices(
            client,
            db,
            new ChatOptions(),
            NullLogger<ChatServices>.Instance,
            memorySearch,
            new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Memory:Retrieval:MaxResults"] = memoryScenario == "configured" ? "1" : "3"
                }).Build());

        // Act: both public chat paths use PrepareTurnAsync.
        var request = new ChatRequest
        {
            ConversationId = conversationId,
            Message = "m25"
        };
        if (streaming)
        {
            // Reading to the end executes model generation and the final save.
            await foreach (var streamEvent in service.StreamResponseAsync(request, userId))
            {
                // The shared assertions below inspect the model input, not response events.
            }
        }
        else
        {
            await service.GetResponseAsync(request, userId);
        }

        // Empty/failing recall preserves m06..m25. Mixed candidates add only m03.
        var sent = Assert.IsType<ChatMessage[]>(client.CapturedMessages);
        var persona = Assert.Single(sent, m => m.Role == ChatRole.System);
        Assert.Same(persona, sent[0]);
        Assert.Contains("You are Test Companion, the user's friend.", persona.Text);

        var nonSystemMessages = sent.Where(m => m.Role != ChatRole.System).ToArray();
        bool recalledOlder = memoryScenario is "mixed" or "configured";
        Assert.Equal(recalledOlder ? 21 : 20, nonSystemMessages.Length);
        Assert.Equal(recalledOlder ? "m03" : "m06", nonSystemMessages[0].Text);
        Assert.Equal("m25", nonSystemMessages[^1].Text);
        Assert.Equal(ChatRole.User, nonSystemMessages[^1].Role);
        Assert.Single(sent, m => m.Text == "m25");
        var expected = Enumerable.Range(6, 20).Select(number => $"m{number:00}");
        if (recalledOlder)
            expected = new[] { "m03" }.Concat(expected);
        Assert.Equal(expected, nonSystemMessages.Select(m => m.Text));
        Assert.DoesNotContain(sent, m => m.Text == "PRIVATE OTHER USER TEXT");
        Assert.Equal(userId, memorySearch.UserId);
        Assert.Equal(conversationId, memorySearch.ConversationId);
        Assert.Equal(20, memorySearch.ExcludedIds.Count);
        Assert.Equal(memoryScenario == "configured" ? 1 : 3, memorySearch.Limit);
        Assert.Contains(messageIds[6], memorySearch.ExcludedIds);
        Assert.Single(nonSystemMessages, m => m.Text == "m06");

        // Completed normal/streaming replies queue both sides of the new turn.
        var jobs = await db.MessageIndexingJobs.AsNoTracking()
            .Include(j => j.Message).ToListAsync();
        Assert.Equal(2, jobs.Count);
        Assert.Single(jobs, j => j.Message.Role == "user" && j.Message.Content == "m25");
        Assert.Single(jobs, j => j.Message.Role == "assistant" && j.Message.Content == "Test reply");
        Assert.All(jobs, j => Assert.Null(j.CompletedAt));
    }

    [Theory]
    [InlineData("failure")]
    [InlineData("cancel")]
    [InlineData("stop-reading")]
    public async Task InterruptedStream_SavesPartialReplyWithoutAssistantIndexingJob(string mode)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<CompanionDbContext>()
            .UseSqlite(connection).Options;
        const string userId = "partial-stream-user";
        Guid companionId;
        await using (var seedDb = new CompanionDbContext(options))
        {
            await seedDb.Database.EnsureCreatedAsync();
            var user = new ApplicationUser { Id = userId, UserName = userId };
            var companion = new Companion { User = user, UserId = userId, Name = "Test" };
            seedDb.Companions.Add(companion);
            await seedDb.SaveChangesAsync();
            companionId = companion.Id;
        }

        await using var db = new CompanionDbContext(options);
        using var cancellation = new CancellationTokenSource();
        using var client = new CapturingChatClient(mode, cancellation);
        var service = new ChatServices(client, db, new ChatOptions(),
            NullLogger<ChatServices>.Instance,
            new EmptyMessageMemorySearchService(), new ConfigurationBuilder().Build());
        var request = new ChatRequest { CompanionId = companionId, Message = "hello" };
        var events = new List<string>();

        async Task ReadStreamAsync()
        {
            await foreach (var item in service.StreamResponseAsync(request, userId, cancellation.Token))
            {
                events.Add(item.Name);
                if (mode == "stop-reading" && item.Name == "delta")
                    break;
            }
        }

        if (mode == "failure")
            await Assert.ThrowsAsync<InvalidOperationException>(ReadStreamAsync);
        else if (mode == "cancel")
            await Assert.ThrowsAnyAsync<OperationCanceledException>(ReadStreamAsync);
        else
            await ReadStreamAsync();

        Assert.DoesNotContain("done", events);
        // Use a fresh context so assertions verify persisted state, including cancelled saves.
        await using var verificationDb = new CompanionDbContext(options);
        var messages = await verificationDb.ConversationMessages.AsNoTracking().ToListAsync();
        Assert.Equal(2, messages.Count);
        var partial = Assert.Single(messages, m => m.Role == "assistant");
        Assert.Equal("Test ", partial.Content);
        var job = Assert.Single(await verificationDb.MessageIndexingJobs.AsNoTracking().ToListAsync());
        Assert.Equal(Assert.Single(messages, m => m.Role == "user").Id, job.MessageId);
    }

    private sealed class StubMessageMemorySearchService(
        IReadOnlyList<Guid> result, bool throwOnSearch) : IMessageMemorySearchService
    {
        public string? UserId { get; private set; }
        public Guid ConversationId { get; private set; }
        public int Limit { get; private set; }
        public IReadOnlyCollection<Guid> ExcludedIds { get; private set; } = Array.Empty<Guid>();

        public Task<IReadOnlyList<Guid>> SearchAsync(
            string query, string userId, Guid conversationId,
            IReadOnlyCollection<Guid> excludedMessageIds, int? limit = null,
            CancellationToken cancellationToken = default)
        {
            UserId = userId;
            ConversationId = conversationId;
            Limit = limit ?? 3;
            ExcludedIds = excludedMessageIds.ToArray();
            if (throwOnSearch)
                throw new InvalidOperationException("Synthetic search outage");
            return Task.FromResult(result);
        }
    }

    // Short/partial-stream scenarios do not need recalled memories.
    private sealed class EmptyMessageMemorySearchService : IMessageMemorySearchService
    {
        public Task<IReadOnlyList<Guid>> SearchAsync(
            string query,
            string userId,
            Guid conversationId,
            IReadOnlyCollection<Guid> excludedMessageIds,
            int? limit = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());
    }

    // Replaces the real model: captures input and returns a fixed assistant reply.
    private sealed class CapturingChatClient(
        string mode = "complete",
        CancellationTokenSource? cancellation = null) : IChatClient
    {
        public ChatMessage[]? CapturedMessages { get; private set; }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            CapturedMessages = messages.ToArray();
            return Task.FromResult(
                new ChatResponse(new ChatMessage(ChatRole.Assistant, "Test reply")));
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            CapturedMessages = messages.ToArray();
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return new ChatResponseUpdate(ChatRole.Assistant, "Test ");
            if (mode == "failure")
                throw new InvalidOperationException("Synthetic stream failure");
            if (mode == "cancel")
            {
                cancellation!.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }
            yield return new ChatResponseUpdate(ChatRole.Assistant, "reply");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
