using Microsoft.EntityFrameworkCore;
public class CompanionService : ICompanionService
{
    private readonly CompanionDbContext _db;
    private readonly string _collectionName;
    public CompanionService(CompanionDbContext db, IConfiguration configuration)
    {
        _db = db;
        _collectionName = configuration["Memory:CollectionName"] ?? "companion_messages_embeddinggemma_v1";
    }
    
    public async Task<CompanionResponse> CreateAsync(
        CreateCompanionRequest request,
        string userId)
    {
        // Ownership comes from the authenticated caller, never from request JSON.
        Companion companion = new Companion
        {
            UserId = userId,
            Name = request.Name,
            RelationshipType = request.RelationshipType,
            Personality = request.Personality,
            CommunicationStyle = request.CommunicationStyle
        };
        _db.Companions.Add(companion);
        await _db.SaveChangesAsync();
        return new CompanionResponse
        {
            Id = companion.Id,
            Name = companion.Name,
            RelationshipType = companion.RelationshipType,
            Personality = companion.Personality,
            CommunicationStyle = companion.CommunicationStyle,
            CreatedAt = companion.CreatedAt
        };
    }

    public async Task<List<CompanionResponse>> GetAllAsync(string userId)
    {
        return await _db.Companions
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new CompanionResponse
            {
                Id = c.Id,
                Name = c.Name,
                RelationshipType = c.RelationshipType,
                Personality = c.Personality,
                CommunicationStyle = c.CommunicationStyle,
                CreatedAt = c.CreatedAt
            })
            .ToListAsync();
    }

    public async Task<CompanionResponse> UpdateAsync(Guid companionId, CreateCompanionRequest request, string userId)
    {
        var companion = await _db.Companions
            .FirstOrDefaultAsync(c => c.Id == companionId && c.UserId == userId);

        if (companion == null)
        {
            throw new KeyNotFoundException("Companion not found.");
        }

        // This entity is tracked, so SaveChanges detects these edits without Update().
        companion.Name = request.Name;
        companion.RelationshipType = request.RelationshipType;
        companion.Personality = request.Personality;
        companion.CommunicationStyle = request.CommunicationStyle;

        await _db.SaveChangesAsync();

        return new CompanionResponse
        {
            Id = companion.Id,
            Name = companion.Name,
            RelationshipType = companion.RelationshipType,
            Personality = companion.Personality,
            CommunicationStyle = companion.CommunicationStyle,
            CreatedAt = companion.CreatedAt
        };
    }

    public async Task DeleteAsync(Guid companionId, string userId)
    {
        var companion = await _db.Companions
            .FirstOrDefaultAsync(c => c.Id == companionId && c.UserId == userId);

        if (companion == null)
        {
            throw new KeyNotFoundException("Companion not found.");
        }
        // Load children before marking the parent deleted so EF can order the deletes.
        var conversations = await _db.Conversations
            .Where(c => c.CompanionId == companion.Id)
            .ToListAsync();

        // SQL Server cascades each conversation deletion to its messages.
        await ManagedMemoryLifecycle.InvalidateAsync(_db, companion,
            conversations.Select(c => c.Id).ToArray(), deleteCompanion: true);
        foreach (var conversation in conversations)
            _db.QueueMemoryDeletion(conversation, _collectionName);
        _db.Conversations.RemoveRange(conversations);
        _db.Companions.Remove(companion);

        // One save commits the related deletions together in a transaction.
        await _db.SaveChangesAsync();
    }
}
