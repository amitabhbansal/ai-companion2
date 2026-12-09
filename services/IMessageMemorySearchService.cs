public interface IMessageMemorySearchService
{
    Task<IReadOnlyList<Guid>> SearchAsync(
        string query,
        string userId,
        Guid conversationId,
        IReadOnlyCollection<Guid> excludedMessageIds,
        int? limit = null,
        CancellationToken cancellationToken = default);
}