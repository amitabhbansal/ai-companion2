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
    public DbSet<ManagedMemory> ManagedMemories { get; set; }
    public DbSet<MemoryRevision> MemoryRevisions { get; set; }
    public DbSet<MemorySource> MemorySources { get; set; }
    public DbSet<ManagedMemoryJob> ManagedMemoryJobs { get; set; }

    public void QueueMemoryVector(ManagedMemory memory) => ManagedMemoryJobs.Add(new ManagedMemoryJob
    {
        Kind = "index", CompanionId = memory.CompanionId,
        MemoryId = memory.Id, TargetVersion = memory.Version
    });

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
        builder.Entity<Companion>().Property(c => c.MemoryStateVersion).IsConcurrencyToken();
        builder.Entity<ManagedMemory>(m =>
        {
            m.Property(x => x.UserId).HasMaxLength(450);
            m.Property(x => x.Scope).HasMaxLength(20);
            m.Property(x => x.Category).HasMaxLength(60);
            m.Property(x => x.Key).HasMaxLength(100);
            m.Property(x => x.Text).HasMaxLength(1000);
            m.Property(x => x.Version).IsConcurrencyToken();
            m.HasIndex(x => new { x.CompanionId, x.Scope, x.ScopeId, x.Key }).IsUnique();
        });
        builder.Entity<MemoryRevision>(r =>
        {
            r.Property(x => x.Text).HasMaxLength(1000);
            r.HasOne(x => x.Memory).WithMany(x => x.Revisions)
                .HasForeignKey(x => x.MemoryId).OnDelete(DeleteBehavior.Cascade);
            r.HasIndex(x => new { x.MemoryId, x.Version }).IsUnique();
        });
        builder.Entity<MemorySource>(s =>
        {
            s.HasOne(x => x.Revision).WithMany(x => x.Sources)
                .HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Cascade);
            s.HasIndex(x => new { x.RevisionId, x.MessageId }).IsUnique();
            s.HasIndex(x => x.ConversationId);
        });
        builder.Entity<ManagedMemoryJob>(j =>
        {
            j.Property(x => x.Kind).HasMaxLength(12);
            j.Property(x => x.LastError).HasMaxLength(2000);
            j.HasOne(x => x.SourceMessage).WithMany().HasForeignKey(x => x.SourceMessageId)
                .OnDelete(DeleteBehavior.Cascade);
            j.HasIndex(x => x.SourceMessageId).IsUnique().HasFilter("[SourceMessageId] IS NOT NULL");
            j.HasIndex(x => new { x.MemoryId, x.TargetVersion }).IsUnique()
                .HasFilter("[MemoryId] IS NOT NULL");
            j.HasIndex(x => new { x.NextAttemptAt, x.Id })
                .HasFilter("[CompletedAt] IS NULL AND [FailedAt] IS NULL");
        });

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
