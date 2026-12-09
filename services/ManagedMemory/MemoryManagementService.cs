using Microsoft.EntityFrameworkCore;

public class MemoryManagementService(CompanionDbContext db)
{
    public async Task<List<MemoryView>> ListAsync(string userId, Guid companionId, Guid? conversationId,
        CancellationToken ct)
    {
        await OwnedCompanionAsync(userId, companionId, ct);
        if (conversationId.HasValue && !await db.Conversations.AnyAsync(c => c.Id == conversationId &&
            c.UserId == userId && c.CompanionId == companionId, ct)) throw new KeyNotFoundException();
        var rows = await db.ManagedMemories.AsNoTracking().Include(m => m.Revisions).ThenInclude(r => r.Sources)
            .Where(m => m.UserId == userId && m.CompanionId == companionId && !m.IsDeleted && !m.IsSuppressed &&
                ((m.Scope == MemoryScopes.Companion && m.ScopeId == companionId) ||
                 (conversationId.HasValue && m.Scope == MemoryScopes.Conversation && m.ScopeId == conversationId)))
            .OrderBy(m => m.Scope).ThenByDescending(m => m.UpdatedAt).ToListAsync(ct);
        return rows.Select(View).ToList();
    }

    public async Task<MemoryView> EditAsync(string userId, Guid companionId, Guid id, string text,
        int version, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Trim().Length > 500)
            throw new ArgumentException("Memory must contain between 1 and 500 characters.");
        var companion = await OwnedCompanionAsync(userId, companionId, ct);
        var memory = await OwnedMemoryAsync(userId, companionId, id, version, ct);
        companion.MemoryStateVersion++;
        memory.Text = text.Trim();
        memory.Version++;
        memory.UpdatedAt = memory.LastSourceAt = DateTime.UtcNow;
        memory.LastSourceId = Guid.Empty;
        // An explicit edit is the user's own assertion, independent of old chat evidence.
        db.MemoryRevisions.Add(new MemoryRevision
        {
            MemoryId = id, Version = memory.Version, Text = memory.Text, IsManual = true,
            SourceCreatedAt = memory.LastSourceAt, SourceMessageId = Guid.Empty
        });
        db.QueueMemoryVector(memory);
        await db.SaveChangesAsync(ct);
        return View(memory);
    }

    public async Task ForgetAsync(string userId, Guid companionId, Guid id, int version, CancellationToken ct)
    {
        var companion = await OwnedCompanionAsync(userId, companionId, ct);
        var memory = await OwnedMemoryAsync(userId, companionId, id, version, ct);
        companion.MemoryStateVersion++;
        memory.Version++;
        memory.Text = "";
        memory.IsDeleted = memory.IsSuppressed = true;
        memory.UpdatedAt = DateTime.UtcNow;
        foreach (var revision in memory.Revisions) { revision.Text = ""; revision.IsValid = false; }
        db.QueueMemoryVector(memory);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Companion> OwnedCompanionAsync(string userId, Guid companionId, CancellationToken ct)
        => await db.Companions.SingleOrDefaultAsync(c => c.Id == companionId && c.UserId == userId, ct)
            ?? throw new KeyNotFoundException("Companion not found.");

    private async Task<ManagedMemory> OwnedMemoryAsync(string userId, Guid companionId, Guid id,
        int version, CancellationToken ct)
    {
        var memory = await db.ManagedMemories.Include(m => m.Revisions).ThenInclude(r => r.Sources)
            .SingleOrDefaultAsync(m => m.Id == id && m.UserId == userId && m.CompanionId == companionId &&
                !m.IsDeleted && !m.IsSuppressed, ct) ?? throw new KeyNotFoundException("Memory not found.");
        if (memory.Version != version) throw new DbUpdateConcurrencyException("Memory changed. Refresh and try again.");
        return memory;
    }

    private static MemoryView View(ManagedMemory m) => new(m.Id, m.Scope, m.Category, m.Text, m.Version,
        m.UpdatedAt, m.Revisions.Where(r => r.IsValid).OrderByDescending(r => r.Version).FirstOrDefault()?
            .Sources.Select(s => new MemorySourceView(s.ConversationId, s.MessageId)).Distinct().ToList() ?? []);
}
