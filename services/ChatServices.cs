using Microsoft.Extensions.AI;
using Microsoft.EntityFrameworkCore;
public class ChatServices : IChatServices
{
    private readonly IChatClient _chatClient;
    private readonly CompanionDbContext _db;
    public ChatServices(IChatClient chatClient, CompanionDbContext db)
    {
        _chatClient = chatClient;
        _db = db;
    }
    public async Task<ChatReply> GetResponseAsync(ChatRequest req, string userId)
    {
        Conversation conversation;
        if(req.ConversationId == Guid.Empty)
        {
            //create a new conversation
            conversation = new Conversation
            {
                UserId = userId
            };
            _db.Conversations.Add(conversation);
        }
        else 
        {
            //load the existing conversation with its messages
            conversation = await _db.Conversations
                .Include(c => c.Messages)
                .SingleOrDefaultAsync(c => c.Id == req.ConversationId && c.UserId == userId)
                ?? throw new KeyNotFoundException("Conversation not found.");
        }
        
        var conversationId = conversation.Id;
        var userMessage = new ConversationMessage
        {
            ConversationId = conversationId,
            Role = "user",
            Content = req.Message
        };

        _db.ConversationMessages.Add(userMessage);
        await _db.SaveChangesAsync();

        var options = new ChatOptions
        {
            RawRepresentationFactory = _ =>
                new OllamaSharp.Models.Chat.ChatRequest
                {
                    Think = false
                }
        };
        //fetching the messages from the coversation in order
        var messages = conversation.Messages
            .OrderBy(m => m.CreatedAt)
            .Select(m => new ChatMessage(new ChatRole(m.Role), m.Content))
            .ToList();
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