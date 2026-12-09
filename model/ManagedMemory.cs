public static class MemoryScopes
{
    public const string Conversation = "conversation";
    public const string Companion = "companion";
    public static readonly string[] ProfileCategories =
        ["preferred_name", "language", "communication_style", "professional_background", "learning_preference"];
}

public class ManagedMemory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = "";
    public Guid CompanionId { get; set; }
    public string Scope { get; set; } = MemoryScopes.Conversation;
    public Guid ScopeId { get; set; }
    public string Category { get; set; } = "fact";
    public string Key { get; set; } = "";
    public string Text { get; set; } = "";
    public int Version { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsSuppressed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSourceAt { get; set; }
    public Guid LastSourceId { get; set; }
    public List<MemoryRevision> Revisions { get; set; } = [];
}

public class MemoryRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MemoryId { get; set; }
    public ManagedMemory Memory { get; set; } = null!;
    public int Version { get; set; }
    public string Text { get; set; } = "";
    public bool IsValid { get; set; } = true;
    public bool IsManual { get; set; }
    public DateTime SourceCreatedAt { get; set; }
    public Guid SourceMessageId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<MemorySource> Sources { get; set; } = [];
}

// Provenance survives deletion long enough to invalidate/rebuild the projection.
// No FK to message/conversation: deletion is coordinated in the SQL unit of work.
public class MemorySource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RevisionId { get; set; }
    public MemoryRevision Revision { get; set; } = null!;
    public Guid MessageId { get; set; }
    public Guid ConversationId { get; set; }
}

public class ManagedMemoryJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = "extract";
    public Guid CompanionId { get; set; }
    public Guid? SourceMessageId { get; set; }
    public ConversationMessage? SourceMessage { get; set; }
    public Guid? MemoryId { get; set; }
    public int TargetVersion { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public int Attempts { get; set; }
    public Guid? LockedBy { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? FailedAt { get; set; }
    public string? LastError { get; set; }
}
