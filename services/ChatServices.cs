using System.Diagnostics;
using Microsoft.Extensions.AI;
using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Runtime.CompilerServices;
public class ChatServices : IChatServices
{
    private readonly IChatClient _chatClient;
    private readonly CompanionDbContext _db;
    private readonly ChatOptions _chatOptions;
    public ChatServices(
        IChatClient chatClient,
        CompanionDbContext db,
        ChatOptions chatOptions)
    {
        _chatClient = chatClient;
        _db = db;
        _chatOptions = chatOptions;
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
                Companion = companion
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
            Content = request.Message
        };

        // Add explicitly: these messages have IDs already, but they are new database rows.
        _db.ConversationMessages.Add(userMessage);
        // Record the submitted message even if model generation later fails.
        await _db.SaveChangesAsync(cancellationToken);

        // Fetch only the newest 20 previous non-system messages.
        var recentMessages = await _db.ConversationMessages
            .AsNoTracking()
            .Where(m =>
                m.ConversationId == conversationId &&
                m.Role != "system" &&
                m.Id != userMessage.Id)
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(20)
            .ToListAsync(cancellationToken);

        // Present that history to the model in chronological order.
        var messages = recentMessages
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .Select(m => new ChatMessage(new ChatRole(m.Role), m.Content))
            .ToList();

        // The current turn was excluded from the query; include it exactly once.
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

        _db.Conversations.Remove(conversation);
        await _db.SaveChangesAsync();
    }
}