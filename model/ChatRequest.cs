using System.ComponentModel.DataAnnotations;
public class ChatRequest
{
        public Guid ConversationId { get; set; }
        [Required]
        [StringLength(4000)]
        public string Message { get; set; } =  string.Empty;
        public Guid? CompanionId { get; set; }
}