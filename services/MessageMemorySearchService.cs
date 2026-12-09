using Microsoft.Extensions.AI;
using Qdrant.Client;
using Qdrant.Client.Grpc;
public class MessageMemorySearchService : IMessageMemorySearchService
{
    private readonly IEmbeddingGenerator<string, Embedding<float>>
        _embeddingGenerator;

    private readonly QdrantClient _qdrantClient;
    private readonly string _collectionName;
    private readonly int _dimensions;
    private readonly int _maxResults;
    private readonly int _maxAllowedResults;
    private readonly string _embeddingModel;

    public MessageMemorySearchService(
        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
        QdrantClient qdrantClient,
        IConfiguration configuration)
    {
        _embeddingGenerator = embeddingGenerator;
        _qdrantClient = qdrantClient;
        _collectionName = configuration["Memory:CollectionName"]
            ?? "companion_messages_embeddinggemma_v1";
        _dimensions = configuration.GetValue<int>("Memory:Dimensions", 768);
        _embeddingModel = configuration["Ollama:EmbeddingModel"] ?? "embeddinggemma";
        _maxResults = configuration.GetValue<int>("Memory:Retrieval:MaxResults", 3);
        _maxAllowedResults = configuration.GetValue<int>("Memory:Retrieval:MaxAllowedResults", 10);
    }

    public async Task<IReadOnlyList<Guid>> SearchAsync(
        string query,
        string userId,
        Guid conversationId,
        IReadOnlyCollection<Guid> excludedMessageIds,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(excludedMessageIds);

        if (conversationId == Guid.Empty)
            throw new ArgumentException("Conversation ID is required.");

        int resultLimit = limit ?? _maxResults;
        if (resultLimit < 1 || resultLimit > _maxAllowedResults)
            throw new ArgumentOutOfRangeException(nameof(limit));

        // 1. Current query ki embedding banao.
        var embeddings = await _embeddingGenerator.GenerateAsync(
            [query],
            cancellationToken: cancellationToken);

        float[] vector = embeddings[0].Vector.ToArray();

        if (vector.Length != _dimensions)
        {
            throw new InvalidOperationException(
                $"Expected {_dimensions} dimensions, received {vector.Length}.");
        }

        // 2. Search ko current user/conversation tak restrict karo.
        var filter = new Filter
        {
            Must =
            {
                Conditions.MatchKeyword("userId", userId),
                Conditions.MatchKeyword(
                    "conversationId", conversationId.ToString()),
                Conditions.MatchKeyword("model", _embeddingModel)
            }
        };

        // 3. Recent history aur current turn ko search se exclude karo.
        if (excludedMessageIds.Count > 0)
        {
            filter.MustNot.Add(
                Conditions.HasId(excludedMessageIds.ToArray()));
        }

        // 4. Ranking aur exclusions Qdrant ke andar apply honge.
        var results = await _qdrantClient.QueryAsync(
            collectionName: _collectionName,
            query: vector,
            filter: filter,
            limit: (ulong)resultLimit,
            payloadSelector: false,
            vectorsSelector: false,
            cancellationToken: cancellationToken);

        // 5. SQL se original messages fetch karne ke liye IDs return karo.
        return results
            .Select(result => Guid.Parse(result.Id.Uuid))
            .Distinct()
            .ToArray();
    }
}