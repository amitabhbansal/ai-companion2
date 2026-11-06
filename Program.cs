using Microsoft.Extensions.AI;
using OllamaSharp;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();

builder.Services.AddDbContext<CompanionDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"))
);

builder.Services
    .AddIdentityApiEndpoints<ApplicationUser>()
    .AddEntityFrameworkStores<CompanionDbContext>();

builder.Services.AddAuthorization();

var ollama = builder.Configuration.GetSection("Ollama");

builder.Services.AddChatClient(
    new OllamaApiClient(
        new Uri(ollama["Endpoint"] ?? "http://localhost:11434"),
        ollama["Model"] ?? "qwen3:8b"));

builder.Services.AddScoped<IChatServices, ChatServices>();

builder.Services.AddScoped<ICompanionService, CompanionService>();
var app = builder.Build();


app.MapGet("/health", () => new { status = "Healthy"});
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapIdentityApi<ApplicationUser>();
app.MapControllers();
app.Run();

