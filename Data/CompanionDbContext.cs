using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
public class CompanionDbContext : IdentityDbContext<ApplicationUser>
{
    public CompanionDbContext(DbContextOptions<CompanionDbContext> options) : base(options)
    {
    }

    public DbSet<Conversation> Conversations { get; set; }
    public DbSet<ConversationMessage> ConversationMessages { get; set; }
}