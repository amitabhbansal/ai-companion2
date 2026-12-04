using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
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
        bool sameTimestamp = false)
    {
        const string userId = "regression-user";
        var conversationId = Guid.NewGuid();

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
                seedDb.ConversationMessages.Add(new ConversationMessage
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
                });
            }

            await seedDb.SaveChangesAsync();
        }

        // A fresh context prevents EF's tracked seed entities from affecting the test.
        await using var db = new CompanionDbContext(options);
        using var client = new CapturingChatClient();
        var service = new ChatServices(client, db, new ChatOptions());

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

        // Assert: persona first, followed by exactly m06 through m25.
        var sent = Assert.IsType<ChatMessage[]>(client.CapturedMessages);
        var persona = Assert.Single(sent, m => m.Role == ChatRole.System);
        Assert.Same(persona, sent[0]);
        Assert.Contains("You are Test Companion, the user's friend.", persona.Text);

        var nonSystemMessages = sent.Where(m => m.Role != ChatRole.System).ToArray();
        Assert.Equal(20, nonSystemMessages.Length);
        Assert.Equal("m06", nonSystemMessages[0].Text);
        Assert.Equal("m25", nonSystemMessages[^1].Text);
        Assert.Equal(ChatRole.User, nonSystemMessages[^1].Role);
        Assert.Single(sent, m => m.Text == "m25");
        Assert.Equal(
            Enumerable.Range(6, 20).Select(number => $"m{number:00}"),
            nonSystemMessages.Select(m => m.Text));
    }

    // Replaces the real model: captures input and returns a fixed assistant reply.
    private sealed class CapturingChatClient : IChatClient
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
            yield return new ChatResponseUpdate(ChatRole.Assistant, "reply");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
