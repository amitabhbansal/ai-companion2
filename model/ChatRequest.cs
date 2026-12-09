using System.ComponentModel.DataAnnotations;
public class ChatRequest
{
    public bool? UseCompanionMemory { get; set; }
        public Guid ConversationId { get; set; }
        [Required]
        [StringLength(4000)]
        public string Message { get; set; } =  string.Empty;
        public Guid? CompanionId { get; set; }
}
