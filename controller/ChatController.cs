using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using System.Text.Json;
using System.Security.Claims;
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ChatController : ControllerBase
{
    private readonly IChatServices _chatServices;
    private readonly ILogger<ChatController> _logger;

    public ChatController(
        IChatServices chatServices,
        ILogger<ChatController> logger)
    {
        _chatServices = chatServices;
        _logger = logger;
    }
    [HttpPost]
    public async Task<IActionResult> Chat(ChatRequest request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }
        try
        {
            var response = await _chatServices.GetResponseAsync(request, userId);
            return Ok(response);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }   
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("conversations/{conversationId:guid}")]
    public async Task<IActionResult> GetConversationById(Guid conversationId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }
        try
        {
            var response = await _chatServices.GetConversationByIdAsync(conversationId, userId);
            return Ok(response);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }

    [HttpGet("conversations")]
    public async Task<IActionResult> GetAllConversations()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }
        var conversations = await _chatServices.GetAllConversationsAsync(userId);
        return Ok(conversations);
    }

    [HttpDelete("conversations/{conversationId:guid}")]
    public async Task<IActionResult> DeleteConversation(Guid conversationId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        try
        {
            await _chatServices.DeleteConversationAsync(conversationId, userId);
            return NoContent();     
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }
    [HttpPost("stream")]
    public async Task StreamChat(
    ChatRequest request,
    CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        // SSE keeps the response open and sends named events as text becomes available.
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers["X-Accel-Buffering"] = "no";

        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        try
        {
            await foreach (var streamEvent in _chatServices.StreamResponseAsync(
                request, userId, cancellationToken))
            {
                var json = JsonSerializer.Serialize(streamEvent, jsonOptions);

                await Response.WriteAsync(
                    $"event: {streamEvent.Name}\ndata: {json}\n\n",
                    cancellationToken);

                // Send this frame now instead of waiting for the full reply.
                await Response.Body.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // The client stopped or disconnected.
        }
        catch (KeyNotFoundException exception)
        {
            await WriteStreamFailureAsync(404, exception.Message);
        }
        catch (ArgumentException exception)
        {
            await WriteStreamFailureAsync(400, exception.Message);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Streaming chat failed.");

            if (!cancellationToken.IsCancellationRequested)
            {
                await WriteStreamFailureAsync(
                    StatusCodes.Status500InternalServerError,
                    "The reply could not be completed. Please try again.");
            }
        }
    }

    private async Task WriteStreamFailureAsync(int status, string message)
    {
        // Before the first frame we can set an HTTP error; afterward send an SSE error event.
        if (!Response.HasStarted)
        {
            Response.StatusCode = status;
            Response.ContentType = "application/json";

            await Response.WriteAsJsonAsync(new { message });
            return;
        }

        var json = JsonSerializer.Serialize(new { message });

        await Response.WriteAsync($"event: error\ndata: {json}\n\n");
        await Response.Body.FlushAsync();
    }
}