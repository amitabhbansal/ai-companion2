public interface IChatServices
{
    Task<ChatReply> GetResponseAsync(ChatRequest req, string userId);

    Task<ConversationResponse> GetConversationByIdAsync(Guid conversationId, string userId);

    Task<List<ConversationListItem>> GetAllConversationsAsync(string userId);

    Task DeleteConversationAsync(Guid conversationId, string userId);

    IAsyncEnumerable<ChatStreamEvent> StreamResponseAsync(
    ChatRequest request,
    string userId,
    CancellationToken cancellationToken = default);
}