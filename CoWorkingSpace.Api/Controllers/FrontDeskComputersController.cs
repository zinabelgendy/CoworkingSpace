using System.Security.Claims;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>
/// Front desk computers stay signed in, as staff only have PINs. The owner
/// sees them all and can sign any of them out. Not under /api/auth, so a tab
/// showing another account is refused (see AccountGuard).
/// </summary>
[ApiController]
[Route("api/front-desk-computers")]
[Authorize(Roles = "Owner")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
public class FrontDeskComputersController(
    UserManager<ApplicationUser> users,
    AuthSessions sessions,
    ICurrentWorkspace workspace,
    ILogger<FrontDeskComputersController> logger) : ControllerBase
{
    string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    Guid? SessionId => Guid.TryParse(User.FindFirstValue(AuthSessions.SessionClaim), out var id) ? id : null;

    /// <summary>
    /// This computer is a front desk: its login lasts 30 days from now. The
    /// app calls this while it is open there.
    /// </summary>
    [HttpPut("this")]
    public async Task<IActionResult> KeepSignedIn()
    {
        var place = await workspace.IdAsync(); // refuses a blocked workspace
        var user = await users.GetUserAsync(User);
        if (user is null || SessionId is not { } id) return Unauthorized();
        var device = Request.Headers["X-Device-Id"].ToString() is { Length: > 0 and <= 64 } d ? d : null;
        var kept = await sessions.KeepFrontDeskAsync(user, await users.GetRolesAsync(user), id, place, device);
        if (kept is not { } login) return Unauthorized("This login has ended. Please log in again.");
        sessions.WriteCookie(HttpContext, login.Token, login.ExpiresAt);
        return NoContent();
    }

    /// <summary>
    /// This computer is not a front desk any more, just the owner's: it stays
    /// signed in, but its login ends as on any other computer.
    /// </summary>
    [HttpDelete("this")]
    public async Task<IActionResult> MakeJustMine()
    {
        var user = await users.GetUserAsync(User);
        if (user is null || SessionId is not { } id) return Unauthorized();
        var login = await sessions.StopFrontDeskAsync(user, await users.GetRolesAsync(user), id);
        if (login is { } shorter) sessions.WriteCookie(HttpContext, shorter.Token, shorter.ExpiresAt);
        return NoContent();
    }

    /// <summary>The front desk computers that are signed in, the last used first.</summary>
    [HttpGet]
    public async Task<IReadOnlyList<FrontDeskComputer>> All(CancellationToken ct)
    {
        var mine = SessionId;
        return await sessions.FrontDesks(UserId)
            .OrderByDescending(s => s.FrontDeskSeenAt)
            .Select(s => new FrontDeskComputer(
                s.Id, s.FrontDeskWorkspaceId, s.UserAgent, s.CreatedAt, s.FrontDeskSeenAt!.Value, s.Id == mine))
            .ToListAsync(ct);
    }

    /// <summary>Signs one of them out, for example a lost computer.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> SignOut(Guid id, CancellationToken ct)
    {
        if (!await sessions.FrontDesks(UserId).AnyAsync(s => s.Id == id, ct)) return NoContent(); // out already
        await sessions.RevokeAsync(id);
        logger.LogInformation("An owner signed out front desk computer {SessionId}", id);
        return NoContent();
    }
}
