public record MemoryEvidence(Guid MessageId, string Quote);
public record MemoryOperation(string Action, string Scope, string Category, string Key,
    string Text, Guid? MemoryId, List<MemoryEvidence> Evidence);
public record ExtractionPlan(List<MemoryOperation> Operations);
public record ExtractionMessage(Guid Id, string Role, string Content, bool AllowCompanionMemory);
public record ExistingMemory(Guid Id, string Scope, string Category, string Key, string Text,
    int Version, bool IsSuppressed);
public record ExtractionInput(Guid TriggerId, bool AllowCompanionMemory,
    IReadOnlyList<ExtractionMessage> Messages, IReadOnlyList<ExistingMemory> Memories);
public record MemoryCandidate(Guid Id, int Version, float Score);
public record MemoryView(Guid Id, string Scope, string Category, string Text, int Version,
    DateTime UpdatedAt, IReadOnlyList<MemorySourceView> Sources);
public record MemorySourceView(Guid ConversationId, Guid MessageId);

public interface IMemoryExtractor
{
    Task<ExtractionPlan> ExtractAsync(ExtractionInput input, CancellationToken cancellationToken);
}
public interface IManagedMemoryVectors
{
    Task WriteAsync(ManagedMemory memory, CancellationToken cancellationToken);
    Task<IReadOnlyList<MemoryCandidate>> SearchAsync(string query, string userId,
        Guid companionId, Guid conversationId, int limit, CancellationToken cancellationToken);
}
public interface IManagedMemoryContext
{
    Task<string?> GetContextAsync(string query, string userId, Guid companionId,
        Guid conversationId, bool useCompanionMemory, CancellationToken cancellationToken);
}
