using System.Data;
using System.Data.SqlTypes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

public class ManagedMemoryProcessor(CompanionDbContext db, IMemoryExtractor extractor,
    IManagedMemoryVectors vectors, IConfiguration configuration, ILogger<ManagedMemoryProcessor> logger)
{
    public async Task ProcessAsync(ManagedMemoryJob job, Guid token, CancellationToken ct)
    {
        if (job.Kind == "index")
        {
            await using var tx = await BeginAsync(ct);
            var memory = await db.ManagedMemories.AsNoTracking().SingleOrDefaultAsync(m => m.Id == job.MemoryId, ct)
                ?? throw new InvalidOperationException("Memory projection is missing.");
            // Read locks order this write before concurrent memory edits/deletion.
            // Always write CURRENT SQL state, even when this is an older projection job.
            await vectors.WriteAsync(memory, ct);
            await CompleteAsync(job.Id, token, ct);
            await tx.CommitAsync(ct);
            return;
        }

        var trigger = await db.ConversationMessages.AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == job.SourceMessageId, ct);
        if (trigger is null || trigger.Role != "user")
            throw new InvalidOperationException("Extraction source is missing or not a user turn.");
        var conversation = await db.Conversations.AsNoTracking()
            .SingleAsync(c => c.Id == trigger.ConversationId, ct);
        var companion = await db.Companions.AsNoTracking()
            .SingleAsync(c => c.Id == conversation.CompanionId && c.UserId == conversation.UserId, ct);
        var messages = await ReadContextAsync(trigger, ct);
        var candidates = await ReadCandidatesAsync(trigger, companion, ct);
        var input = new ExtractionInput(trigger.Id, trigger.AllowCompanionMemory, messages,
            candidates.Select(m => new ExistingMemory(m.Id, m.Scope, m.Category, m.Key, m.Text,
                m.Version, m.IsSuppressed)).ToList());
        var plan = await extractor.ExtractAsync(input, ct);
        Validate(plan, input);

        await using var transaction = await BeginAsync(ct);
        // Optimistic companion-wide gate: an edit/delete/extraction since our snapshot
        // invalidates this model plan. Retry regenerates against fresh state.
        var changed = await db.Companions.Where(c => c.Id == companion.Id && c.UserId == companion.UserId &&
            c.MemoryStateVersion == companion.MemoryStateVersion)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.MemoryStateVersion, c => c.MemoryStateVersion + 1), ct);
        if (changed != 1) throw new DbUpdateConcurrencyException("Memory state changed during extraction.");
        await CompleteAsync(job.Id, token, ct);

        foreach (var op in plan.Operations.Where(o => o.Action != "noop"))
        {
            var scopeId = op.Scope == MemoryScopes.Companion ? companion.Id : conversation.Id;
            var key = op.Scope == MemoryScopes.Companion ? op.Category : op.Key;
            var memory = op.MemoryId is not null
                ? await db.ManagedMemories.Include(m => m.Revisions).ThenInclude(r => r.Sources)
                    .SingleOrDefaultAsync(m => m.Id == op.MemoryId && m.UserId == companion.UserId &&
                        m.CompanionId == companion.Id && m.Scope == op.Scope && m.ScopeId == scopeId, ct)
                : await db.ManagedMemories.Include(m => m.Revisions).ThenInclude(r => r.Sources)
                    .SingleOrDefaultAsync(m => m.CompanionId == companion.Id && m.Scope == op.Scope &&
                        m.ScopeId == scopeId && m.Key == key, ct);
            if (memory is not null && (memory.IsSuppressed ||
                IsOlder(trigger.CreatedAt, trigger.Id, memory.LastSourceAt, memory.LastSourceId))) continue;
            if (memory is not null && (memory.Key != key || memory.Category != op.Category))
                throw new InvalidOperationException("Memory update changed its topic/category.");

            var evidenceIds = op.Evidence.Select(e => e.MessageId).Distinct().ToArray();
            var sourceRows = await db.ConversationMessages.AsNoTracking()
                .Where(m => evidenceIds.Contains(m.Id) && m.Role == "user" &&
                    (op.Scope != MemoryScopes.Companion || m.AllowCompanionMemory))
                .Join(db.Conversations.Where(c => c.UserId == companion.UserId && c.CompanionId == companion.Id),
                    m => m.ConversationId, c => c.Id, (m, c) => m).ToListAsync(ct);
            if (sourceRows.Count != evidenceIds.Length || sourceRows.Any(m => m.ConversationId != conversation.Id))
                throw new InvalidOperationException("Invalid memory evidence ownership or consent.");

            if (memory is not null && !memory.IsDeleted && memory.Text == op.Text.Trim())
            {
                // A newer reaffirmation still advances the ordering watermark. Otherwise
                // an intermediate, delayed correction can overwrite the latest fact.
                // Validate evidence above, but do not re-embed unchanged text.
                memory.LastSourceAt = trigger.CreatedAt;
                memory.LastSourceId = trigger.Id;
                memory.UpdatedAt = DateTime.UtcNow;
                continue;
            }

            if (memory is null)
            {
                memory = new ManagedMemory
                {
                    UserId = companion.UserId, CompanionId = companion.Id, Scope = op.Scope,
                    ScopeId = scopeId, Category = op.Category, Key = key
                };
                db.ManagedMemories.Add(memory);
            }
            var inherited = memory.Revisions.Where(r => r.IsValid).OrderByDescending(r => r.Version)
                .FirstOrDefault()?.Sources.Select(s => (s.MessageId, s.ConversationId)) ?? [];
            var allSources = inherited.Concat(sourceRows.Select(m => (m.Id, m.ConversationId))).Distinct().ToList();
            memory.Text = op.Text.Trim();
            memory.IsDeleted = false;
            memory.Version++;
            memory.UpdatedAt = DateTime.UtcNow;
            memory.LastSourceAt = trigger.CreatedAt;
            memory.LastSourceId = trigger.Id;
            db.MemoryRevisions.Add(new MemoryRevision
            {
                MemoryId = memory.Id, Version = memory.Version, Text = memory.Text,
                SourceCreatedAt = trigger.CreatedAt, SourceMessageId = trigger.Id,
                Sources = allSources.Select(s => new MemorySource
                {
                    MessageId = s.Item1, ConversationId = s.Item2
                }).ToList()
            });
            db.QueueMemoryVector(memory);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginAsync(CancellationToken ct)
        => db.Database.BeginTransactionAsync(db.Database.IsSqlServer()
            ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);

    private async Task CompleteAsync(Guid id, Guid token, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var rows = await db.ManagedMemoryJobs.Where(j => j.Id == id && j.LockedBy == token &&
            j.LockedUntil > now && j.CompletedAt == null && j.FailedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.CompletedAt, (DateTime?)now)
                .SetProperty(j => j.LockedBy, (Guid?)null).SetProperty(j => j.LockedUntil, (DateTime?)null)
                .SetProperty(j => j.LastError, (string?)null), ct);
        if (rows != 1) throw new DbUpdateConcurrencyException("Managed memory job lost ownership.");
    }

    private async Task<List<ExtractionMessage>> ReadContextAsync(ConversationMessage trigger, CancellationToken ct)
    {
        var limit = configuration.GetValue("Memory:Managed:ContextMessageLimit", 20);
        List<ConversationMessage> rows;
        if (db.Database.IsSqlServer())
            rows = await db.ConversationMessages.FromSqlInterpolated($"""
                SELECT TOP ({limit}) * FROM [ConversationMessages]
                WHERE [ConversationId] = {trigger.ConversationId}
                  AND ([CreatedAt] < {trigger.CreatedAt} OR
                       ([CreatedAt] = {trigger.CreatedAt} AND [Id] <= {trigger.Id}))
                ORDER BY [CreatedAt] DESC, [Id] DESC
                """).AsNoTracking().ToListAsync(ct);
        else
            rows = (await db.ConversationMessages.AsNoTracking()
                .Where(m => m.ConversationId == trigger.ConversationId && m.CreatedAt <= trigger.CreatedAt)
                .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(limit * 2).ToListAsync(ct))
                .Where(m => !IsOlder(trigger.CreatedAt, trigger.Id, m.CreatedAt, m.Id)).Take(limit).ToList();
        rows.Reverse();
        var maxCharacters = configuration.GetValue("Memory:Managed:ContextCharacters", 16000);
        while (rows.Count > 1 && rows.Sum(m => m.Content.Length) > maxCharacters) rows.RemoveAt(0);
        if (rows.All(m => m.Id != trigger.Id)) throw new InvalidOperationException("Trigger missing from context.");
        return rows.Select(m => new ExtractionMessage(m.Id, m.Role, m.Content, m.AllowCompanionMemory)).ToList();
    }

    private async Task<List<ManagedMemory>> ReadCandidatesAsync(ConversationMessage trigger,
        Companion companion, CancellationToken ct)
    {
        var limit = configuration.GetValue("Memory:Managed:CandidateLimit", 12);
        // Opt-out excludes the profile from extraction input too. Otherwise the model
        // can mistake a similar profile row for an update target in conversation scope.
        var profile = trigger.AllowCompanionMemory
            ? await db.ManagedMemories.AsNoTracking().Where(m => m.CompanionId == companion.Id &&
                m.UserId == companion.UserId && m.Scope == MemoryScopes.Companion)
                .OrderBy(m => m.Category).Take(MemoryScopes.ProfileCategories.Length).ToListAsync(ct)
            : [];
        var rows = new List<ManagedMemory>();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(configuration.GetValue("Memory:Managed:SearchTimeoutSeconds", 3)));
            var candidates = await vectors.SearchAsync(trigger.Content, companion.UserId, companion.Id,
                trigger.ConversationId, limit, timeout.Token);
            var ids = candidates.Select(c => c.Id).ToArray();
            rows = await db.ManagedMemories.AsNoTracking().Where(m => ids.Contains(m.Id) &&
                m.UserId == companion.UserId && m.CompanionId == companion.Id &&
                m.Scope == MemoryScopes.Conversation && m.ScopeId == trigger.ConversationId && !m.IsDeleted)
                .OrderByDescending(m => m.UpdatedAt).ThenBy(m => m.Id).Take(limit).ToListAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("Extraction candidate search unavailable. Failure type: {FailureType}.", ex.GetType().Name);
        }
        // Bounded recent SQL fallback also includes suppressed topic keys.
        var recent = await db.ManagedMemories.AsNoTracking().Where(m => m.CompanionId == companion.Id &&
            m.UserId == companion.UserId && m.Scope == MemoryScopes.Conversation && m.ScopeId == trigger.ConversationId)
            .OrderByDescending(m => m.UpdatedAt).Take(limit).ToListAsync(ct);
        return rows.Concat(recent).DistinctBy(m => m.Id).Take(limit).Concat(profile).ToList();
    }

    public static void Validate(ExtractionPlan plan, ExtractionInput input)
    {
        if (plan.Operations is null || plan.Operations.Count > 6)
            throw new InvalidOperationException("Invalid extraction operation count.");
        var topics = new HashSet<string>();
        foreach (var op in plan.Operations)
        {
            if (op.Action == "noop") continue;
            if (op.Action is not ("create" or "update") ||
                op.Scope is not (MemoryScopes.Conversation or MemoryScopes.Companion) ||
                string.IsNullOrWhiteSpace(op.Text) || op.Text.Length > 500 ||
                string.IsNullOrWhiteSpace(op.Category) || op.Category.Length > 60 ||
                op.Key is null || !Regex.IsMatch(op.Key, "^[a-z0-9_:-]{1,100}$") ||
                op.Evidence is null || op.Evidence.Count is < 1 or > 8)
                throw new InvalidOperationException("Invalid memory extraction operation.");
            if (Regex.IsMatch(op.Text, @"\b(not (specified|provided|mentioned|stated|known)|unknown|unspecified)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidOperationException("Missing information is not a memory fact.");
            if (op.Scope == MemoryScopes.Companion && (!input.AllowCompanionMemory ||
                !MemoryScopes.ProfileCategories.Contains(op.Category) || op.Key != op.Category))
                throw new InvalidOperationException("Companion memory category/scope is not permitted.");
            if (op.Action == "update" && !input.Memories.Any(m => m.Id == op.MemoryId &&
                m.Scope == op.Scope && m.Category == op.Category && m.Key == op.Key && !m.IsSuppressed))
                throw new InvalidOperationException("Update references an unavailable memory.");
            if (op.Action == "create" && op.MemoryId is not null)
                throw new InvalidOperationException("New memory cannot choose an existing ID.");
            if (!topics.Add(op.Scope + ":" + op.Key))
                throw new InvalidOperationException("Duplicate memory operations in one plan.");
            if (!op.Evidence.Any(e => e.MessageId == input.TriggerId))
                throw new InvalidOperationException("Memory must cite the new user turn.");
            foreach (var evidence in op.Evidence)
            {
                var source = input.Messages.SingleOrDefault(m => m.Id == evidence.MessageId && m.Role == "user");
                if (source is null || string.IsNullOrWhiteSpace(evidence.Quote) || evidence.Quote.Length < 3 ||
                    !source.Content.Contains(evidence.Quote, StringComparison.Ordinal) ||
                    (op.Scope == MemoryScopes.Companion && !source.AllowCompanionMemory))
                    throw new InvalidOperationException("Memory evidence is not a permitted exact user quote.");
            }
        }
    }

    private static bool IsOlder(DateTime time, Guid id, DateTime otherTime, Guid otherId)
        => time < otherTime || (time == otherTime && new SqlGuid(id).CompareTo(new SqlGuid(otherId)) < 0);
}
