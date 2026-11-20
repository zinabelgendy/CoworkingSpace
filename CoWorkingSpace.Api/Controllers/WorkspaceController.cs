using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using static CoWorkingSpace.Api.Domain.Enum;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Controllers;

[ApiController]
[Route("api/workspace")]
[Authorize(Roles = "Owner")]
public class WorkspaceController(AppDbContext db) : ControllerBase
{
    string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpPost]   // "Almost there" screen
    public async Task<IActionResult> Create(CreateWorkspaceRequest req)
    {
        if (await db.Workspaces.AnyAsync(w => w.OwnerUserId == UserId))
            return Conflict("Workspace already exists.");

        var ws = new Workspace { Name = req.WorkspaceName, OwnerUserId = UserId };
        db.Workspaces.Add(ws);
        await db.SaveChangesAsync();

        db.Staff.Add(new Staff
        {
            WorkspaceId = ws.Id,
            Name = req.OwnerName,
            Role = StaffRole.Owner,
            UserId = UserId
        });
        await db.SaveChangesAsync();
        return Ok(new { ws.Id });
    }

    [HttpPut]    // wizard step 1 and Settings → Workspace
    public async Task<IActionResult> Update(UpdateWorkspaceRequest req)
    {
        var ws = await db.Workspaces.Include(w => w.OpeningHours)
            .FirstOrDefaultAsync(w => w.OwnerUserId == UserId);
        if (ws is null) return NotFound();

        if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Phone))
            return BadRequest("Name and phone are required.");

        ws.Name = req.Name; ws.Phone = req.Phone; ws.PhoneCode = req.PhoneCode;
        ws.Country = req.Country; ws.City = req.City; ws.Area = req.Area;
        ws.Open24Hours = req.Open24Hours;
        ws.Currency = req.Country == "Egypt" ? "EGP" : ws.Currency;

        db.OpeningHours.RemoveRange(ws.OpeningHours);
        ws.OpeningHours = req.OpeningHours.Select(h => new OpeningHour
        {
            WorkspaceId = ws.Id,
            Day = h.Day,
            IsClosed = h.IsClosed,
            OpensAt = h.OpensAt,
            ClosesAt = h.ClosesAt
        }).ToList();

        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet]
    public async Task<IActionResult> Get() =>
        Ok(await db.Workspaces.Include(w => w.OpeningHours)
            .FirstOrDefaultAsync(w => w.OwnerUserId == UserId));
}