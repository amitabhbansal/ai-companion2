using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ChatController : ControllerBase
{
    private readonly IChatServices _chatServices;
    public ChatController(IChatServices chatServices)
    {
        _chatServices = chatServices;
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
}