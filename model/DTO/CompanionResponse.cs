public class CompanionResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RelationshipType { get; set; } = string.Empty;
    public string Personality { get; set; } = string.Empty;
    public string CommunicationStyle { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}