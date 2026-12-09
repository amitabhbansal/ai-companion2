public class Conversation
{
    public bool UseCompanionMemory { get; set; } = true;
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid CompanionId { get; set; }
    public Companion Companion { get; set; } = null!;
    public List<ConversationMessage> Messages { get; set; } = new List<ConversationMessage>();
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
}
