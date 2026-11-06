using System.ComponentModel.DataAnnotations;
public class CreateCompanionRequest
{
    [Required]
    [StringLength(30, MinimumLength = 1, ErrorMessage = "Name must be between 1 and 30 characters.")]
    public string Name { get; set; } = string.Empty;
    [Required]
    [StringLength(30, MinimumLength = 1, ErrorMessage = "Relationship type must be between 1 and 30 characters.")]
    public string RelationshipType { get; set; } = string.Empty;
    [Required]
    [StringLength(1000, MinimumLength = 1, ErrorMessage = "Personality must be between 1 and 1000 characters.")]
    public string Personality { get; set; } = string.Empty;
    [Required]
    [StringLength(1000, MinimumLength = 1, ErrorMessage = "Communication style must be between 1 and 1000 characters.")]
    public string CommunicationStyle { get; set; } = string.Empty;
}