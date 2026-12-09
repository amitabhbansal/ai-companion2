using Microsoft.Extensions.Configuration;
using Xunit;

public class MemoryConfigurationTests
{
    [Theory]
    [InlineData("Memory:CollectionName", "")]
    [InlineData("Memory:Dimensions", "0")]
    [InlineData("Memory:Retrieval:MaxResults", "11")]
    [InlineData("Memory:Retrieval:TimeoutSeconds", "0")]
    [InlineData("Memory:Indexing:MaxAttempts", "0")]
    [InlineData("Memory:Indexing:PollIntervalSeconds", "0")]
    [InlineData("Memory:Indexing:LockDurationSeconds", "60")]
    [InlineData("Memory:Indexing:MaxRetryDelaySeconds", "1")]
    [InlineData("Ollama:EmbeddingModel", "")]
    [InlineData("Ollama:Endpoint", "not-a-url")]
    public void InvalidConfiguration_IsRejectedByStartupCheck(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { [key] = value }).Build();
        var error = Assert.Throws<InvalidOperationException>(
            () => configuration.ValidateMemoryConfiguration());
        Assert.Contains(key, error.Message);
    }

    [Fact]
    public void ValidCustomConfiguration_PassesStartupCheck()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Memory:CollectionName"] = "test-memory-v2",
                ["Memory:Dimensions"] = "384",
                ["Memory:Retrieval:MaxResults"] = "2",
                ["Memory:Indexing:MaxAttempts"] = "3",
                ["Memory:Indexing:InitialRetryDelaySeconds"] = "20",
                ["Ollama:EmbeddingModel"] = "test-embedding-model"
            }).Build();
        configuration.ValidateMemoryConfiguration();
    }
}
