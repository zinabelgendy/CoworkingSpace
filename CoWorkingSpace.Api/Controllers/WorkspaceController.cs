using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using static CoWorkingSpace.Api.Domain.Enum;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Services;

namespace CoWorkingSpace.Api.Controllers;

[ApiController]
[Route("api/workspace")]
[Authorize(Roles = "Owner")]
public class WorkspaceController(
    AppDbContext db,
    LocationCatalog locationCatalog,
    UserManager<ApplicationUser> users) : ControllerBase
{
    string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpPost]   // "Almost there" screen
    public async Task<IActionResult> Create(CreateWorkspaceRequest req)
    {
        var owner = await users.FindByIdAsync(UserId);
        if (owner is null || !owner.EmailConfirmed)
            return StatusCode(StatusCodes.Status403Forbidden, "Confirm your email before creating a workspace.");

        if (await db.Workspaces.AnyAsync(w => w.OwnerUserId == UserId))
            return Conflict("Workspace already exists.");

        if (string.IsNullOrWhiteSpace(req.WorkspaceName) || string.IsNullOrWhiteSpace(req.Phone))
            return BadRequest("Workspace name and phone are required.");

        if (!locationCatalog.TryGetCountryId(req.StateId, out var countryId) || countryId != req.CountryId)
            return BadRequest("State ID was not found in the selected country.");
        if(req.CityId.HasValue)
            if (!locationCatalog.ContainsCity(req.StateId, req.CityId.Value))
                return BadRequest("City ID was not found in the selected state.");

        var ws = new Workspace
        {
            Name = req.WorkspaceName,
            Phone = req.Phone,
            PhoneCode = req.PhoneCode,
            CountryId = req.CountryId,
            StateId = req.StateId,
            CityId = req.CityId,
            Area = req.Area,
            EveryDaySameHours = req.EveryDaySameHours,
            Open24Hours = req.Open24Hours,
            OwnerUserId = UserId
        };
        db.Workspaces.Add(ws);
        await db.SaveChangesAsync();

        db.Staff.Add(new Staff
        {
            WorkspaceId = ws.Id,
            Name = req.OwnerName,
            Role = StaffRole.Owner,
            UserId = UserId
        });
        ws.OpeningHours = req.OpeningHours.Select(h => new OpeningHour
        {
            WorkspaceId = ws.Id,
            Day = h.Day,
            IsClosed = h.IsClosed,
            OpensAt = h.OpensAt,
            ClosesAt = h.ClosesAt
        }).ToList();

        await db.SaveChangesAsync();
        return Ok(new { ws.Id });
    }

    [HttpPut]    // wizard step 1 and Settings → Workspace
    public async Task<IActionResult> Update(UpdateWorkspaceRequest req)
    {
        var owner = await users.FindByIdAsync(UserId);
        if (owner is null || !owner.EmailConfirmed)
            return StatusCode(StatusCodes.Status403Forbidden, "Confirm your email before updating a workspace.");

        var ws = await db.Workspaces.Include(w => w.OpeningHours)
            .FirstOrDefaultAsync(w => w.OwnerUserId == UserId);
        if (ws is null) return NotFound();

        if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Phone))
            return BadRequest("Name and phone are required.");

        if (!locationCatalog.TryGetCountryId(req.StateId, out var countryId) || countryId != req.CountryId)
            return BadRequest("State ID was not found in the selected country.");
        if (req.CityId.HasValue)
            if (!locationCatalog.ContainsCity(req.StateId, req.CityId.Value))
                return BadRequest("City ID was not found in the selected state.");

        ws.Name = req.Name; ws.Phone = req.Phone; ws.PhoneCode = req.PhoneCode;
        ws.CountryId = req.CountryId; ws.StateId = req.StateId; ws.CityId = req.CityId;
        ws.Area = req.Area;
        ws.EveryDaySameHours = req.EveryDaySameHours;
        ws.Open24Hours = req.Open24Hours;
        ws.Currency = countryId == LocationCatalog.EgyptCountryId ? "EGP" : ws.Currency;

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
