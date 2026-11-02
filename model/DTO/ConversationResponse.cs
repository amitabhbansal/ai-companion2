public class ConversationResponse
{
    public Guid Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<MessageResponse> Messages { get; set; } = new();
}