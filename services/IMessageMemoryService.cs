public interface IMessageMemoryService
{
    Task IndexMessageAsync(
        ConversationMessage message,
        string userId,
        CancellationToken cancellationToken = default);
}