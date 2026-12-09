using CoWorkingSpace.Api.Common;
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

        if (string.IsNullOrWhiteSpace(req.OwnerName))
            return BadRequest("Owner name is required.");
        if (req.OwnerName.Trim().Length > InputLimits.Name)
            return BadRequest($"Owner name can be at most {InputLimits.Name} characters.");

        var error = ValidateDetails(req.WorkspaceName, req.Phone, req.PhoneCode, req.Area,
                        req.CountryId, req.StateId, req.CityId, req.OpeningHours);
        if (error is not null)
            return BadRequest(error);

        var ws = new Workspace
        {
            Name = req.WorkspaceName.Trim(),
            Phone = req.Phone.Trim(),
            PhoneCode = req.PhoneCode.Trim(),
            CountryId = req.CountryId,
            StateId = req.StateId,
            CityId = req.CityId,
            Area = req.Area?.Trim(),
            EveryDaySameHours = req.EveryDaySameHours,
            Open24Hours = req.Open24Hours,
            OwnerUserId = UserId
        };
        if (locationCatalog.TryGetCurrency(req.CountryId, out var currency))
            ws.Currency = currency;

        // One transaction: a failure must not leave a workspace without its
        // owner or hours (the owner could not retry: "Workspace already exists").
        await using var tx = await db.Database.BeginTransactionAsync();
        db.Workspaces.Add(ws);
        await db.SaveChangesAsync();

        db.Staff.Add(new Staff
        {
            WorkspaceId = ws.Id,
            Name = req.OwnerName.Trim(),
            Role = StaffRole.Owner,
            UserId = UserId
        });
        ws.OpeningHours = ToEntities(ws.Id, req.OpeningHours);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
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
        if (ws is null) return NotFound("Create your workspace first.");

        var error = ValidateDetails(req.Name, req.Phone, req.PhoneCode, req.Area,
                        req.CountryId, req.StateId, req.CityId, req.OpeningHours);
        if (error is not null)
            return BadRequest(error);

        ws.Name = req.Name.Trim(); ws.Phone = req.Phone.Trim(); ws.PhoneCode = req.PhoneCode.Trim();
        ws.CountryId = req.CountryId; ws.StateId = req.StateId; ws.CityId = req.CityId;
        ws.Area = req.Area?.Trim();
        ws.EveryDaySameHours = req.EveryDaySameHours;
        ws.Open24Hours = req.Open24Hours;
        if (locationCatalog.TryGetCurrency(req.CountryId, out var currency))
            ws.Currency = currency;

        db.OpeningHours.RemoveRange(ws.OpeningHours);
        ws.OpeningHours = ToEntities(ws.Id, req.OpeningHours);

        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var ws = await db.Workspaces.Include(w => w.OpeningHours)
            .FirstOrDefaultAsync(w => w.OwnerUserId == UserId);
        return ws is null ? NotFound("Create your workspace first.") : Ok(ws);
    }

    string? ValidateDetails(string? name, string? phone, string? phoneCode, string? area,
        int countryId, int stateId, int? cityId, List<OpeningHourDto>? hours)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(phone))
            return "Workspace name and phone are required.";
        if (name.Trim().Length > InputLimits.Name)
            return $"Workspace name can be at most {InputLimits.Name} characters.";
        if (phone.Trim().Length > InputLimits.Phone)
            return $"Phone can be at most {InputLimits.Phone} characters.";
        if ((phoneCode?.Trim().Length ?? 0) > InputLimits.PhoneCode)
            return $"Phone code can be at most {InputLimits.PhoneCode} characters.";
        if ((area?.Trim().Length ?? 0) > InputLimits.Area)
            return $"Area can be at most {InputLimits.Area} characters.";

        if (!locationCatalog.TryGetCountryId(stateId, out var stateCountryId) || stateCountryId != countryId)
            return "State ID was not found in the selected country.";
        if (cityId.HasValue && !locationCatalog.ContainsCity(stateId, cityId.Value))
            return "City ID was not found in the selected state.";

        return ValidateOpeningHours(hours ?? []);
    }

    // ClosesAt earlier than OpensAt is allowed: it means closing after midnight.
    static string? ValidateOpeningHours(List<OpeningHourDto> hours)
    {
        if (hours.Any(h => !System.Enum.IsDefined(h.Day)))
            return "Opening hours contain an invalid day.";
        if (hours.GroupBy(h => h.Day).Any(g => g.Count() > 1))
            return "Each day can only appear once in opening hours.";
        if (hours.Any(h => !h.IsClosed && h.OpensAt == h.ClosesAt))
            return "Opening and closing times cannot be the same on an open day.";
        return null;
    }

    static List<OpeningHour> ToEntities(int workspaceId, List<OpeningHourDto> hours) =>
        hours.Select(h => new OpeningHour
        {
            WorkspaceId = workspaceId,
            Day = h.Day,
            IsClosed = h.IsClosed,
            OpensAt = h.OpensAt,
            ClosesAt = h.ClosesAt
        }).ToList();
}
