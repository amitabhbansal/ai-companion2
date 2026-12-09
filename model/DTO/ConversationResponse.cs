public class ConversationResponse
{
    public bool UseCompanionMemory { get; set; }
    public Guid Id { get; set; }
    public Guid CompanionId { get; set; }
    public string CompanionName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public List<MessageResponse> Messages { get; set; } = new();
}
