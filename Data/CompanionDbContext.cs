using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
public class CompanionDbContext : IdentityDbContext<ApplicationUser>
{
    public CompanionDbContext(DbContextOptions<CompanionDbContext> options) : base(options)
    {
    }

    public DbSet<Conversation> Conversations { get; set; }
    public DbSet<ConversationMessage> ConversationMessages { get; set; }
    public DbSet<Companion> Companions { get; set; }
    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Keep Identity's user, role, and claim table configuration.
        base.OnModelCreating(builder);

        // Avoid multiple SQL Server cascade paths; the service deletes child threads explicitly.
        builder.Entity<Conversation>()
            .HasOne(c => c.Companion)
            .WithMany()
            .HasForeignKey(c => c.CompanionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}