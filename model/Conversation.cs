public class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<ConversationMessage> Messages { get; set; } = new List<ConversationMessage>();
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
}