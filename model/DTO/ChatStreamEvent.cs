public class ChatStreamEvent
{
    public string Name { get; set; } = string.Empty;
    public Guid? ConversationId { get; set; }
    public string? Text { get; set; }
}