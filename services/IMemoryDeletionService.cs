public interface IMemoryDeletionService
{
    Task DeleteConversationAsync(
        string collectionName, string userId, Guid conversationId,
        CancellationToken cancellationToken = default);
}
