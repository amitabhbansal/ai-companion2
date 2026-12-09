using Microsoft.Extensions.AI;
using Qdrant.Client;
using Qdrant.Client.Grpc;

public class QdrantManagedMemoryVectors(QdrantClient client,
    IEmbeddingGenerator<string, Embedding<float>> embeddings, IConfiguration configuration)
    : IManagedMemoryVectors
{
    private readonly string _collection = configuration["Memory:Managed:CollectionName"]
        ?? "companion_managed_memories_v1";
    private readonly int _dimensions = configuration.GetValue("Memory:Dimensions", 768);
    private readonly string _model = configuration["Ollama:EmbeddingModel"] ?? "embeddinggemma";
    private readonly SemaphoreSlim _initialization = new(1);
    private bool _ready;

    private async Task EnsureAsync(CancellationToken ct)
    {
        if (_ready) return;
        await _initialization.WaitAsync(ct);
        try
        {
            if (_ready) return;
            if (!await client.CollectionExistsAsync(_collection, ct))
            {
                try
                {
                    await client.CreateCollectionAsync(_collection,
                        new VectorParams { Size = (ulong)_dimensions, Distance = Distance.Cosine },
                        cancellationToken: ct);
                }
                catch (Grpc.Core.RpcException ex) when (ex.StatusCode == Grpc.Core.StatusCode.AlreadyExists) { }
            }
            var info = await client.GetCollectionInfoAsync(_collection, ct);
            var vector = info.Config.Params.VectorsConfig.Params;
            if (vector is null || vector.Size != (ulong)_dimensions || vector.Distance != Distance.Cosine)
                throw new InvalidOperationException("Managed memory collection configuration mismatch.");
            _ready = true;
        }
        finally { _initialization.Release(); }
    }

    public async Task WriteAsync(ManagedMemory memory, CancellationToken ct)
    {
        await EnsureAsync(ct);
        if (memory.IsDeleted)
        {
            await client.DeleteAsync(_collection, memory.Id, wait: true,
                ordering: WriteOrderingType.Strong, cancellationToken: ct);
            return;
        }
        var generated = await embeddings.GenerateAsync([memory.Text], cancellationToken: ct);
        var vector = generated[0].Vector.ToArray();
        if (vector.Length != _dimensions) throw new InvalidOperationException("Embedding dimensions differ.");
        await client.UpsertAsync(_collection, [new PointStruct
        {
            Id = memory.Id, Vectors = vector,
            Payload =
            {
                ["userId"] = memory.UserId, ["companionId"] = memory.CompanionId.ToString(),
                ["scope"] = memory.Scope, ["scopeId"] = memory.ScopeId.ToString(),
                ["category"] = memory.Category, ["version"] = memory.Version, ["model"] = _model
            }
        }], wait: true, ordering: WriteOrderingType.Strong, cancellationToken: ct);
    }

    public async Task<IReadOnlyList<MemoryCandidate>> SearchAsync(string query, string userId,
        Guid companionId, Guid conversationId, int limit, CancellationToken ct)
    {
        await EnsureAsync(ct);
        var generated = await embeddings.GenerateAsync([query], cancellationToken: ct);
        var vector = generated[0].Vector.ToArray();
        if (vector.Length != _dimensions) throw new InvalidOperationException("Embedding dimensions differ.");
        var result = await client.QueryAsync(_collection, query: vector, filter: new Filter
        {
            Must =
            {
                Conditions.MatchKeyword("userId", userId),
                Conditions.MatchKeyword("companionId", companionId.ToString()),
                Conditions.MatchKeyword("scope", MemoryScopes.Conversation),
                Conditions.MatchKeyword("scopeId", conversationId.ToString()),
                Conditions.MatchKeyword("model", _model)
            }
        }, limit: (ulong)limit, payloadSelector: true, vectorsSelector: false, cancellationToken: ct);
        return result.Select(p => new MemoryCandidate(Guid.Parse(p.Id.Uuid),
            checked((int)p.Payload["version"].IntegerValue), p.Score)).ToList();
    }
}
