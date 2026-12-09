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
    public DbSet<MessageIndexingJob> MessageIndexingJobs { get; set; }
    public DbSet<MemoryDeletionJob> MemoryDeletionJobs { get; set; }

    public void QueueMemoryDeletion(Conversation conversation, string collectionName)
    {
        MemoryDeletionJobs.Add(new MemoryDeletionJob
        {
            ConversationId = conversation.Id,
            UserId = conversation.UserId,
            CollectionName = collectionName
        });
    }
    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Keep Identity's user, role, and claim table configuration.
        base.OnModelCreating(builder);

        builder.Entity<MemoryDeletionJob>(job =>
        {
            // Deliberately no foreign keys: cleanup must outlive the deleted records.
            job.Property(j => j.UserId).HasMaxLength(450);
            job.Property(j => j.CollectionName).HasMaxLength(255);
            job.Property(j => j.LastError).HasMaxLength(2000);
            job.HasIndex(j => new { j.NextAttemptAt, j.Id })
                .HasFilter("[CompletedAt] IS NULL");
        });

        // Avoid multiple SQL Server cascade paths; the service deletes child threads explicitly.
        builder.Entity<Conversation>()
            .HasOne(c => c.Companion)
            .WithMany()
            .HasForeignKey(c => c.CompanionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<MessageIndexingJob>(job =>
        {
            job.HasOne(j => j.Message)
                .WithOne()
                .HasForeignKey<MessageIndexingJob>(j => j.MessageId)
                .OnDelete(DeleteBehavior.Cascade);

            job.Property(j => j.LastError)
                .HasMaxLength(2000);

            job.HasIndex(j => new { j.NextAttemptAt, j.Id })
                .HasFilter("[CompletedAt] IS NULL AND [FailedAt] IS NULL");
        });
    }
}
