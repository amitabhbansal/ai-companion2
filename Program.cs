using Microsoft.Extensions.AI;
using OllamaSharp;
using Microsoft.EntityFrameworkCore;
using Qdrant.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.ValidateMemoryConfiguration();
builder.AddCompanionMonitoring();
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Make timestamps read from SQL Server explicit UTC in API responses.
        options.JsonSerializerOptions.Converters.Add(new UtcDateTimeConverter());
    });

builder.Services.AddDbContext<CompanionDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"))
);

// Identity supplies account endpoints and uses this context to store users.
builder.Services
    .AddIdentityApiEndpoints<ApplicationUser>()
    .AddEntityFrameworkStores<CompanionDbContext>();

builder.Services.AddAuthorization();

var ollama = builder.Configuration.GetSection("Ollama");

builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(
    _ => new OllamaApiClient(
        new Uri(ollama["Endpoint"] ?? "http://localhost:11434"),
        ollama["EmbeddingModel"] ?? "embeddinggemma"));

// Omit the provider-specific option when unset; some models reject a think parameter.
var think = ollama.GetValue<bool?>("Think");
builder.Services.AddSingleton(new ChatOptions
{
    RawRepresentationFactory = think is null
        ? null
        : _ => new OllamaSharp.Models.Chat.ChatRequest { Think = think.Value }
});

builder.Services.AddChatClient(
    new OllamaApiClient(
        new Uri(ollama["Endpoint"] ?? "http://localhost:11434"),
        ollama["Model"] ?? "qwen3:8b"))
    .UseOpenTelemetry(
        sourceName: MonitoringExtensions.AiSourceName,
        // Record timing and usage metadata, not private prompts or generated text.
        configure: telemetry => telemetry.EnableSensitiveData = false);

builder.Services.AddScoped<IChatServices, ChatServices>();

builder.Services.AddScoped<ICompanionService, CompanionService>();

builder.Services.AddSingleton<QdrantClient>(_ =>
    new QdrantClient(
        host: builder.Configuration["Qdrant:Host"] ?? "localhost",
        port: builder.Configuration.GetValue<int>("Qdrant:GrpcPort", 6334)));

builder.Services.AddScoped<IMessageMemoryService, MessageMemoryService>();
builder.Services.AddScoped<IMemoryDeletionService, MessageMemoryService>();

builder.Services.AddHostedService<MessageIndexingWorker>();
builder.Services.AddScoped<IMemoryExtractor, OllamaMemoryExtractor>();
builder.Services.AddSingleton<IManagedMemoryVectors, QdrantManagedMemoryVectors>();
builder.Services.AddScoped<IManagedMemoryContext, ManagedMemoryContext>();
builder.Services.AddScoped<ManagedMemoryProcessor>();
builder.Services.AddScoped<MemoryManagementService>();
builder.Services.AddHostedService<ManagedMemoryWorker>();

builder.Services.AddScoped<
    IMessageMemorySearchService,
    MessageMemorySearchService>();

var app = builder.Build();

app.MapGet("/health", () => new { status = "Healthy"});
app.UseHttpsRedirection();
// First identify the caller, then enforce endpoint access rules.
app.UseAuthentication();
app.UseAuthorization();

app.MapIdentityApi<ApplicationUser>();
app.MapControllers();
app.Run();

