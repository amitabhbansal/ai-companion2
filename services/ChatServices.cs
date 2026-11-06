using Microsoft.Extensions.AI;
using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Runtime.CompilerServices;
public class ChatServices : IChatServices
{
    private readonly IChatClient _chatClient;
    private readonly CompanionDbContext _db;
    public ChatServices(IChatClient chatClient, CompanionDbContext db)
    {
        _chatClient = chatClient;
        _db = db;
    }
    private async Task<(Conversation Conversation, List<ChatMessage> Messages)> PrepareTurnAsync(
        ChatRequest request,
        string userId,
        CancellationToken cancellationToken = default)
    {
        Conversation conversation;
        if(request.ConversationId == Guid.Empty)
        {
            //create a new conversation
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
            //load the existing conversation with its messages
            conversation = await _db.Conversations
                .Include(c => c.Messages)
                .Include(c => c.Companion)
                .SingleOrDefaultAsync(
                    c => c.Id == request.ConversationId && c.UserId == userId,
                    cancellationToken)
                ?? throw new KeyNotFoundException("Conversation not found.");
        }
        
        var conversationId = conversation.Id;
        var userMessage = new ConversationMessage
        {
            ConversationId = conversationId,
            Role = "user",
            Content = request.Message
        };

        _db.ConversationMessages.Add(userMessage);
        await _db.SaveChangesAsync(cancellationToken);

        //fetching the messages from the coversation in order
        var messages = conversation.Messages
            .OrderBy(m => m.CreatedAt)
            .Select(m => new ChatMessage(new ChatRole(m.Role), m.Content))
            .ToList();
        //system prompt to set the context for the chat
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

        var options = new ChatOptions
        {
            RawRepresentationFactory = _ =>
                new OllamaSharp.Models.Chat.ChatRequest
                {
                    Think = false
                }
        };
        //getting the response from the chat client
        ChatResponse response = await _chatClient.GetResponseAsync(messages, options);
        //storing the response in the coversation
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
        var options = new ChatOptions
        {
            RawRepresentationFactory = _ =>
                new OllamaSharp.Models.Chat.ChatRequest
                {
                    Think = false
                }
        };

        var reply = new StringBuilder();

        try
        {
            await foreach (var update in _chatClient.GetStreamingResponseAsync(
                messages, options, cancellationToken))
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
            if (reply.Length > 0)
            {
                var assistantMessage = new ConversationMessage
                {
                    ConversationId = conversationId,
                    Role = "assistant",
                    Content = reply.ToString()
                };

                _db.ConversationMessages.Add(assistantMessage);
                await _db.SaveChangesAsync(CancellationToken.None);
            }
        }
        yield return new ChatStreamEvent
        {
            Name = "done",
            ConversationId = conversationId
        };
    }

    public async Task<List<ConversationListItem>> GetAllConversationsAsync(string userId)
    {
        var conversations = await _db.Conversations
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync();

        return new List<ConversationListItem>(conversations.Select(c => new ConversationListItem
        {
            Id = c.Id,
            CreatedAt = c.CreatedAt
        }));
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