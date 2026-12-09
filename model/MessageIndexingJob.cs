public class MessageIndexingJob
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid MessageId { get; set; }

    public ConversationMessage Message { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int Attempts { get; set; }

    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;

    public DateTime? CompletedAt { get; set; }

    public DateTime? FailedAt { get; set; }

    public string? LastError { get; set; }
    public Guid? LockedBy { get; set; }

    public DateTime? LockedUntil { get; set; }
}