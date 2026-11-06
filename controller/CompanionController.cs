using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

[ApiController]
[Authorize]
[Route("api/companions")]
public class CompanionController : ControllerBase
{
    private readonly ICompanionService _companionService;

    public CompanionController(ICompanionService companionService)
    {
        _companionService = companionService;
    }

    [HttpPost]
    public async Task<IActionResult> CreateCompanion([FromBody] CreateCompanionRequest request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }
       
        var response = await _companionService.CreateAsync(request, userId);
        return Ok(response);
    }

    [HttpGet]
    public async Task<IActionResult> GetAllCompanions()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }

        var response = await _companionService.GetAllAsync(userId);
        return Ok(response);
    }
    [HttpPut("{companionId}")]
    public async Task<IActionResult> UpdateCompanion(Guid companionId,  CreateCompanionRequest request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }
        try
        {
            var response = await _companionService.UpdateAsync(
                companionId, request, userId);

            return Ok(response);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }
    [HttpDelete("{companionId}")]
    public async Task<IActionResult>  DeleteCompanion(Guid companionId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return Unauthorized();
        }
        try
        {
            await _companionService.DeleteAsync(
                companionId, userId);

            return NoContent();
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }
}