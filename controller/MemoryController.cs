using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public record EditMemoryRequest([Required, StringLength(500, MinimumLength = 1)] string Text,
    [Range(1, int.MaxValue)] int Version);

[ApiController, Authorize, Route("api/companions/{companionId:guid}/memories")]
public class MemoryController(MemoryManagementService memories) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> List(Guid companionId, Guid? conversationId, CancellationToken ct)
        => Execute(async user => Ok(await memories.ListAsync(user, companionId, conversationId, ct)));

    [HttpPut("{memoryId:guid}")]
    public Task<IActionResult> Edit(Guid companionId, Guid memoryId, EditMemoryRequest request, CancellationToken ct)
        => Execute(async user => Ok(await memories.EditAsync(user, companionId, memoryId, request.Text, request.Version, ct)));

    [HttpDelete("{memoryId:guid}")]
    public Task<IActionResult> Forget(Guid companionId, Guid memoryId, [FromQuery, Range(1, int.MaxValue)] int version,
        CancellationToken ct) => Execute(async user =>
        { await memories.ForgetAsync(user, companionId, memoryId, version, ct); return NoContent(); });

    private async Task<IActionResult> Execute(Func<string, Task<IActionResult>> action)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user is null) return Unauthorized();
        try { return await action(user); }
        catch (KeyNotFoundException) { return NotFound(new { message = "Memory or companion not found." }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "Memory changed. Refresh and try again." }); }
    }
}
