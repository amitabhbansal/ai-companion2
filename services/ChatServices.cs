using System.Diagnostics;
using Microsoft.Extensions.AI;
using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Runtime.CompilerServices;
using System.Data.SqlTypes;
public class ChatServices : IChatServices
{
    private readonly IChatClient _chatClient;
    private readonly IMessageMemorySearchService _memorySearch;
    private readonly CompanionDbContext _db;
    private readonly ChatOptions _chatOptions;
    private readonly ILogger<ChatServices> _logger;
    private readonly int _recallLimit;
    private readonly int _searchTimeoutSeconds;
    private readonly string _collectionName;
    private readonly IManagedMemoryContext? _managedMemory;
    private readonly bool _managedEnabled;
    public ChatServices(
    IChatClient chatClient,
    CompanionDbContext db,
    ChatOptions chatOptions,
    ILogger<ChatServices> logger,
    IMessageMemorySearchService memorySearch,
    IConfiguration configuration,
    IManagedMemoryContext? managedMemory = null)
    {
        _chatClient = chatClient;
        _db = db;
        _chatOptions = chatOptions;
        _logger = logger;
        _memorySearch = memorySearch;
        _recallLimit = configuration.GetValue<int>("Memory:Retrieval:MaxResults", 3);
        _searchTimeoutSeconds = configuration.GetValue<int>("Memory:Retrieval:TimeoutSeconds", 10);
        _collectionName = configuration["Memory:CollectionName"] ?? "companion_messages_embeddinggemma_v1";
        _managedMemory = managedMemory;
        _managedEnabled = configuration.GetValue("Memory:Managed:Enabled", true);
    }
    // Both chat endpoints share ownership checks, user-message saving, and prompt preparation.
    private async Task<(Conversation Conversation, List<ChatMessage> Messages)> PrepareTurnAsync(
        ChatRequest request,
        string userId,
        CancellationToken cancellationToken = default)
    { 
        Conversation conversation;
        if(request.ConversationId == Guid.Empty)
        {
            // A new thread needs a companion owned by the signed-in user.
            if (request.CompanionId is null)
            {
                throw new ArgumentException(
                    "CompanionId is required when starting a conversation.");
            }

            var companion = await _db.Companions
                .SingleOrDefaultAsync(c =>
                    c.Id == request.CompanionId && c.UserId == userId,
                    cancellationToken)
                ?? throw new KeyNotFoundException("Companion not found.");

            conversation = new Conversation
            {
                UserId = userId,
                CompanionId = companion.Id,
                Companion = companion,
                UseCompanionMemory = request.UseCompanionMemory ?? true
            };

            _db.Conversations.Add(conversation);
        }
        else 
        {
            // Filter by owner as well as ID so another user cannot access this thread.
            conversation = await _db.Conversations
                .Include(c => c.Companion)
                .SingleOrDefaultAsync(
                    c => c.Id == request.ConversationId && c.UserId == userId,
                    cancellationToken)
                ?? throw new KeyNotFoundException("Conversation not found.");
            if (request.UseCompanionMemory.HasValue)
                conversation.UseCompanionMemory = request.UseCompanionMemory.Value;
        }
        
        // IDs help locate a request in traces; message text stays out of these tags.
        Activity.Current?
            .SetTag("conversation.id", conversation.Id)
            .SetTag("companion.id", conversation.CompanionId);

        var conversationId = conversation.Id;
        var userMessage = new ConversationMessage
        {
            ConversationId = conversationId,
            Role = "user",
            Content = request.Message,
            AllowCompanionMemory = conversation.UseCompanionMemory
        };

        // Add explicitly: these messages have IDs already, but they are new database rows.
        _db.ConversationMessages.Add(userMessage);
        // Create job to index the message in qdrant asynchronously, without blocking the user request.
        _db.MessageIndexingJobs.Add(new MessageIndexingJob
        {
            MessageId = userMessage.Id,
            Message = userMessage
        });
        if (_managedEnabled)
            _db.ManagedMemoryJobs.Add(new ManagedMemoryJob
            {
                CompanionId = conversation.CompanionId, SourceMessageId = userMessage.Id,
                SourceMessage = userMessage
            });
        // Record the submitted message even if model generation later fails.
        await _db.SaveChangesAsync(cancellationToken);

        // Fetch only the newest 19 previous non-system messages.
        var recentMessages = await _db.ConversationMessages
            .AsNoTracking()
            .Where(m =>
                m.ConversationId == conversationId &&
                m.Role != "system" &&
                m.Id != userMessage.Id)
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(19)
            .ToListAsync(cancellationToken);

        // Present that history to the model in chronological order.
        recentMessages.Reverse();

        // Recent history aur current turn ko semantic search se exclude karo.
        var excludedIds = recentMessages
            .Select(m => m.Id)
            .Append(userMessage.Id)
            .ToArray();

        IReadOnlyList<Guid> recalledIds = Array.Empty<Guid>();

        // Short conversations ke liye older-memory search skip karo.
        var hasStructuredConversationMemory = _managedMemory is not null && _managedEnabled &&
            await _db.ManagedMemories.AnyAsync(m => m.UserId == userId &&
                m.CompanionId == conversation.CompanionId && m.Scope == MemoryScopes.Conversation &&
                m.ScopeId == conversationId && !m.IsDeleted && !m.IsSuppressed, cancellationToken);
        // Legacy raw recall is a fallback. Do not mix obsolete source wording with
        // an updated structured fact when this conversation already has managed memory.
        if (recentMessages.Count == 19 && !hasStructuredConversationMemory)
        {
            using var searchTimeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            searchTimeout.CancelAfter(TimeSpan.FromSeconds(_searchTimeoutSeconds));

            try
            {
                recalledIds = await _memorySearch.SearchAsync(
                    query: request.Message,
                    userId: userId,
                    conversationId: conversationId,
                    excludedMessageIds: excludedIds,
                    limit: _recallLimit,
                    cancellationToken: searchTimeout.Token);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                // Actual request cancel hui hai.
                throw;
            }
            catch (Exception ex)
            {
                // Search unavailable/slow ho toh existing chat continue kare.
                _logger.LogWarning(
                    "Memory search unavailable for conversation {ConversationId}. " +
                    "Failure type: {FailureType}. Using recent history.",
                    conversationId,
                    ex.GetType().Name);
            }
        }

        // Qdrant returns candidate IDs. SQL remains authoritative for message data
        // and ownership before recalled messages enter model input.
        var recalledMessages = new List<ConversationMessage>();

        if (recalledIds.Count > 0 && recentMessages.Count > 0)
        {
            var candidateIds = recalledIds.Distinct().Take(_recallLimit).ToArray();
            var oldestRecent = recentMessages[0];

            recalledMessages = await _db.ConversationMessages
                .AsNoTracking()
                .Where(m =>
                    candidateIds.Contains(m.Id) &&
                    m.ConversationId == conversationId &&
                    !excludedIds.Contains(m.Id) &&
                    (m.Role == "user" || m.Role == "assistant") &&
                    m.CreatedAt <= oldestRecent.CreatedAt)
                .Where(m => _db.Conversations.Any(c =>
                    c.Id == m.ConversationId && c.UserId == userId))
                .OrderBy(m => m.CreatedAt)
                .ThenBy(m => m.Id)
                .Take(_recallLimit)
                .ToListAsync(cancellationToken);

            // At tied timestamps use SQL Server's GUID order, not Guid.CompareTo.
            recalledMessages.RemoveAll(m =>
                m.CreatedAt == oldestRecent.CreatedAt &&
                new SqlGuid(m.Id).CompareTo(new SqlGuid(oldestRecent.Id)) >= 0);
        }

        // Both lists are chronological; every recalled message is older than
        // the recent window. Current turn and persona are added exactly once below.
        var messages = recalledMessages
            .Concat(recentMessages)
            .Select(m => new ChatMessage(new ChatRole(m.Role), m.Content))
            .ToList();

        messages.Add(new ChatMessage(ChatRole.User, userMessage.Content));
        // Rebuild from current settings each turn; do not store duplicate system messages.
        var systemPrompt = $"""
            You are {conversation.Companion.Name}, the user's {conversation.Companion.RelationshipType}.

            Personality:
            {conversation.Companion.Personality}

            Communication style:
            {conversation.Companion.CommunicationStyle}

            Stay consistent with these settings.
            Respond naturally and conversationally.
            """;
        messages.Insert(0, new ChatMessage(ChatRole.System, systemPrompt));
        if (_managedMemory is not null && _managedEnabled)
        {
            try
            {
                var reference = await _managedMemory.GetContextAsync(request.Message, userId,
                    conversation.CompanionId, conversationId, conversation.UseCompanionMemory, cancellationToken);
                if (reference is not null)
                    messages.Insert(1, new ChatMessage(ChatRole.User, reference));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                _logger.LogWarning("Managed memory unavailable. Failure type: {FailureType}.", ex.GetType().Name);
            }
        }
        return (conversation, messages);
    }

    public async Task<ChatReply> GetResponseAsync(ChatRequest req, string userId)
    {
        var (conversation, messages) = await PrepareTurnAsync(req, userId);
        var conversationId = conversation.Id;

        ChatResponse response = await _chatClient.GetResponseAsync(messages, _chatOptions);
        var assistantMessage = new ConversationMessage
        {
            ConversationId = conversationId,
            Role = "assistant",
            Content = response.Text ?? string.Empty
        };

        // Explicitly mark this message as new so EF inserts it.
        _db.ConversationMessages.Add(assistantMessage);
        // Create job to index the assistant's message in qdrant asynchronously, without blocking the user request.
        if (!string.IsNullOrWhiteSpace(assistantMessage.Content))
        {
            _db.MessageIndexingJobs.Add(new MessageIndexingJob
            {
                MessageId = assistantMessage.Id,
                Message = assistantMessage
            });
        }
        await _db.SaveChangesAsync();
        ChatReply reply = new ChatReply
        {
            Message = response.Text ?? string.Empty,
            ConversationId = conversationId
        };
        return reply;
    }

   public async IAsyncEnumerable<ChatStreamEvent> StreamResponseAsync(
    ChatRequest request,
    string userId,
    [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (conversation, messages) = await PrepareTurnAsync(request, userId, cancellationToken);
        var conversationId = conversation.Id;
        yield return new ChatStreamEvent
        {
            Name = "start",
            ConversationId = conversationId
        };

        // Collect the same chunks we send, so the saved reply matches the streamed answer.
        var reply = new StringBuilder();
        bool generationCompleted = false;
        try
        {
            await foreach (var update in _chatClient.GetStreamingResponseAsync(
                messages, _chatOptions, cancellationToken))
            {
                var text = update.Text;

                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                reply.Append(text);
                yield return new ChatStreamEvent
                {
                    Name = "delta",
                    Text = text
                };
            }
            generationCompleted = true;
        }
        finally
        {
            // Also save partial text when generation is cancelled or the consumer stops reading.
            if (reply.Length > 0)
            {
                var assistantMessage = new ConversationMessage
                {
                    ConversationId = conversationId,
                    Role = "assistant",
                    Content = reply.ToString()
                };

                _db.ConversationMessages.Add(assistantMessage);
                if (generationCompleted &&
                !string.IsNullOrWhiteSpace(assistantMessage.Content))
                {
                    _db.MessageIndexingJobs.Add(new MessageIndexingJob
                    {
                        MessageId = assistantMessage.Id,
                        Message = assistantMessage
                    });
                }
                // The request token may be cancelled; saving generated text must still finish.
                await _db.SaveChangesAsync(CancellationToken.None);
            }
        }
        // Reaching here means generation and the final save completed without an exception.
        yield return new ChatStreamEvent
        {
            Name = "done",
            ConversationId = conversationId
        };
    }

    public async Task<List<ConversationListItem>> GetAllConversationsAsync(string userId)
    {
        // Project in SQL: return sidebar fields without loading complete message histories.
        return await _db.Conversations
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .Select(c => new ConversationListItem
            {
                Id = c.Id,
                CompanionId = c.CompanionId,
                CompanionName = c.Companion.Name,
                CreatedAt = c.CreatedAt,
                LastMessage = c.Messages
                    .OrderByDescending(m => m.CreatedAt)
                    .ThenByDescending(m => m.Id)
                    .Select(m => m.Content)
                    .FirstOrDefault(),
                LastMessageAt = c.Messages
                    .OrderByDescending(m => m.CreatedAt)
                    .ThenByDescending(m => m.Id)
                    .Select(m => (DateTime?)m.CreatedAt)
                    .FirstOrDefault()
            })
            // Threads with recent messages come first; empty threads use their creation time.
            .OrderByDescending(c => c.LastMessageAt ?? c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .ToListAsync();
    }

    public async Task<ConversationResponse> GetConversationByIdAsync(Guid conversationId, string userId)
    {
        var conversation = await _db.Conversations
            .AsNoTracking()
            .Include(c => c.Messages)
            .Include(c => c.Companion)
            .SingleOrDefaultAsync(c => c.Id == conversationId && c.UserId == userId)
            ?? throw new KeyNotFoundException("Conversation not found.");

        return new ConversationResponse
        {
            UseCompanionMemory = conversation.UseCompanionMemory,
            Id = conversation.Id,
            CompanionId = conversation.CompanionId,
            CompanionName = conversation.Companion.Name,
            CreatedAt = conversation.CreatedAt,
            Messages = conversation.Messages
                .OrderBy(m => m.CreatedAt)
                .Select(m => new MessageResponse
            {
                Id = m.Id,
                Role = m.Role,
                Content = m.Content,
                CreatedAt = m.CreatedAt
            }).ToList()
        };
    }

    public async Task DeleteConversationAsync(Guid conversationId, string userId)
    {
        var conversation = await _db.Conversations
            .SingleOrDefaultAsync(c => c.Id == conversationId && c.UserId == userId)
            ?? throw new KeyNotFoundException("Conversation not found.");

        var companion = await _db.Companions.SingleAsync(c => c.Id == conversation.CompanionId && c.UserId == userId);
        await ManagedMemoryLifecycle.InvalidateAsync(_db, companion, [conversation.Id]);
        _db.QueueMemoryDeletion(conversation, _collectionName);
        _db.Conversations.Remove(conversation);
        await _db.SaveChangesAsync();
    }
}
