using Microsoft.Extensions.AI;
using Qdrant.Client;
using Qdrant.Client.Grpc;
public class MessageMemoryService : IMessageMemoryService, IMemoryDeletionService
{
    private readonly IEmbeddingGenerator<string, Embedding<float>>
        _embeddingGenerator;

    private readonly QdrantClient _qdrantClient;
    private readonly string _collectionName;
    private readonly int _dimensions;
    private readonly string _embeddingModel;

    public MessageMemoryService(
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
    }

    public async Task IndexMessageAsync(
    ConversationMessage message,
    string userId,
    CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.Content);

        // 1. Message content ki embedding banao.
        var embeddings = await _embeddingGenerator.GenerateAsync(
            [message.Content],
            cancellationToken: cancellationToken);

        float[] vector = embeddings[0].Vector.ToArray();

        if (vector.Length != _dimensions)
        {
            throw new InvalidOperationException(
                $"Expected {_dimensions} dimensions, received {vector.Length}.");
        }

        // 2. SQL message ki same ID se Qdrant point banao.
        var point = new PointStruct
        {
            Id = message.Id,
            Vectors = vector,
            Payload =
            {
                ["userId"] = userId,
                ["conversationId"] = message.ConversationId.ToString(),
                ["role"] = message.Role,
                ["createdAt"] = message.CreatedAt.ToString("O"),
                ["model"] = _embeddingModel
            }
        };

        // 3. Point insert/update karo.
        await _qdrantClient.UpsertAsync(
            collectionName: _collectionName,
            points: new[] { point },
            wait: true,
            ordering: WriteOrderingType.Strong,
            cancellationToken: cancellationToken);
    }

    public async Task DeleteConversationAsync(
        string collectionName, string userId, Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        // No model filter: remove every vector version belonging to this thread.
        await _qdrantClient.DeleteAsync(
            collectionName: collectionName,
            filter: new Filter
            {
                Must =
                {
                    Conditions.MatchKeyword("userId", userId),
                    Conditions.MatchKeyword("conversationId", conversationId.ToString())
                }
            },
            wait: true,
            ordering: WriteOrderingType.Strong,
            cancellationToken: cancellationToken);
    }
}
