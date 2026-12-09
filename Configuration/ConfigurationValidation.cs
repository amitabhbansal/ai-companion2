public static class ConfigurationValidation
{
    // Called once in Program.cs, before services or workers start.
    public static void ValidateMemoryConfiguration(this IConfiguration configuration)
    {
        var errors = new List<string>();
        var collection = configuration["Memory:CollectionName"] ?? "companion_messages_embeddinggemma_v1";
        if (string.IsNullOrWhiteSpace(collection))
            errors.Add("Memory:CollectionName is required.");

        CheckRange("Memory:Dimensions", 768, 1, 4096);
        int allowed = CheckRange("Memory:Retrieval:MaxAllowedResults", 10, 1, 100);
        CheckRange("Memory:Retrieval:MaxResults", 3, 1, allowed);
        CheckRange("Memory:Retrieval:TimeoutSeconds", 10, 1, 3600);
        CheckRange("Memory:Indexing:MaxAttempts", 5, 1, 100);
        CheckRange("Memory:Indexing:PollIntervalSeconds", 5, 1, 3600);
        int timeout = CheckRange("Memory:Indexing:ProcessingTimeoutSeconds", 60, 1, 86400);
        int reservation = CheckRange("Memory:Indexing:LockDurationSeconds", 120, 1, 172800);
        if (reservation <= timeout)
            errors.Add("Memory:Indexing:LockDurationSeconds must exceed ProcessingTimeoutSeconds.");
        int initialDelay = CheckRange("Memory:Indexing:InitialRetryDelaySeconds", 10, 1, 86400);
        CheckRange("Memory:Indexing:MaxRetryDelaySeconds", 300, initialDelay, 86400);

        var endpoint = configuration["Ollama:Endpoint"] ?? "http://localhost:11434";
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https"))
            errors.Add("Ollama:Endpoint must be an absolute HTTP(S) URL.");
        if (string.IsNullOrWhiteSpace(configuration["Ollama:Model"] ?? "qwen3:8b"))
            errors.Add("Ollama:Model is required.");
        if (string.IsNullOrWhiteSpace(configuration["Ollama:EmbeddingModel"] ?? "embeddinggemma"))
            errors.Add("Ollama:EmbeddingModel is required.");

        if (errors.Count > 0)
            throw new InvalidOperationException("Invalid configuration: " + string.Join(" ", errors));

        int CheckRange(string key, int defaultValue, int minimum, int maximum)
        {
            int value = configuration.GetValue<int>(key, defaultValue);
            if (value < minimum || value > maximum)
                errors.Add($"{key} must be between {minimum} and {maximum}.");
            return value;
        }
    }
}
