public class ConversationListItem
{
    public Guid Id { get; set; }
    public Guid CompanionId { get; set; }
    public string CompanionName { get; set; } = string.Empty;
    public string? LastMessage { get; set; }
    public DateTime? LastMessageAt { get; set; }
    public DateTime CreatedAt { get; set; }
}