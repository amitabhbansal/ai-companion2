using System.ComponentModel.DataAnnotations;
public class CreateCompanionRequest
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public string RelationshipType { get; set; } = string.Empty;
    [Required]
    public string Personality { get; set; } = string.Empty;
    [Required]
    public string CommunicationStyle { get; set; } = string.Empty;
}