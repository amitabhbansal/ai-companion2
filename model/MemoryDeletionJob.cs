// Independent outbox record: must survive conversation/message cascade deletion.
public class MemoryDeletionJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string CollectionName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public int Attempts { get; set; }
    public Guid? LockedBy { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? LastError { get; set; }
}
