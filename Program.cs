using Microsoft.Extensions.AI;
using OllamaSharp;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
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

// The reducer API is experimental; suppress its diagnostic only around this registration.
#pragma warning disable MEAI001

builder.Services.AddChatClient(
    new OllamaApiClient(
        new Uri(ollama["Endpoint"] ?? "http://localhost:11434"),
        ollama["Model"] ?? "qwen3:8b"))
    // Keep the system prompt and 20 recent non-system messages; stored history is unchanged.
    .UseChatReducer(new MessageCountingChatReducer(20));

#pragma warning restore MEAI001

builder.Services.AddScoped<IChatServices, ChatServices>();

builder.Services.AddScoped<ICompanionService, CompanionService>();
var app = builder.Build();


app.MapGet("/health", () => new { status = "Healthy"});
app.UseHttpsRedirection();
// First identify the caller, then enforce endpoint access rules.
app.UseAuthentication();
app.UseAuthorization();

app.MapIdentityApi<ApplicationUser>();
app.MapControllers();
app.Run();

