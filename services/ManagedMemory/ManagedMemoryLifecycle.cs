using Microsoft.EntityFrameworkCore;

public static class ManagedMemoryLifecycle
{
    // Caller saves this unit of work together with conversation/companion deletion.
    public static async Task InvalidateAsync(CompanionDbContext db, Companion companion,
        IReadOnlyCollection<Guid> conversationIds, bool deleteCompanion = false)
    {
        companion.MemoryStateVersion++;
        var affected = db.MemorySources.Where(s => conversationIds.Contains(s.ConversationId))
            .Select(s => s.Revision.MemoryId);
        var memories = await db.ManagedMemories
            .Where(m => m.CompanionId == companion.Id &&
                (deleteCompanion || (m.Scope == MemoryScopes.Conversation && conversationIds.Contains(m.ScopeId)) ||
                 affected.Contains(m.Id)))
            .Include(m => m.Revisions).ThenInclude(r => r.Sources).ToListAsync();
        foreach (var memory in memories)
        {
            var removeAll = deleteCompanion ||
                (memory.Scope == MemoryScopes.Conversation && conversationIds.Contains(memory.ScopeId));
            foreach (var revision in memory.Revisions.Where(r => removeAll ||
                r.Sources.Any(s => conversationIds.Contains(s.ConversationId))))
            {
                revision.IsValid = false;
                revision.Text = ""; // Do not retain deleted source information in historical text.
            }
            var remaining = memory.Revisions.Where(r => r.IsValid)
                .OrderByDescending(r => r.Version).FirstOrDefault();
            memory.Version++;
            memory.UpdatedAt = DateTime.UtcNow;
            memory.IsDeleted = removeAll || remaining is null || memory.IsSuppressed;
            memory.Text = memory.IsDeleted ? "" : remaining!.Text;
            if (remaining is not null)
            {
                memory.LastSourceAt = remaining.SourceCreatedAt;
                memory.LastSourceId = remaining.SourceMessageId;
            }
            db.QueueMemoryVector(memory);
        }
    }
}
