using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.Security.Claims;
using static CoWorkingSpace.Api.Domain.Enum;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using CoWorkingSpace.Api.Features.Services;

namespace CoWorkingSpace.Api.Controllers;

[ApiController]
[Route("api/workspace")]
[Authorize(Roles = "Owner")]
public class WorkspaceController(
    AppDbContext db,
    LocationCatalog locationCatalog,
    ICurrentWorkspace workspace,
    IMemoryCache cache,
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

        return await Add(req, mainId: null);
    }

    /// <summary>
    /// The owner's places, the main one first, each with its day so far.
    /// The day starts at <paramref name="today"/>: midnight where they are.
    /// </summary>
    [HttpGet("branches")]
    public async Task<ActionResult<List<BranchSummary>>> Branches([FromQuery, BindRequired] DateTimeOffset today, CancellationToken ct)
    {
        var mainId = await workspace.MainIdAsync();
        var mine = db.Workspaces.AsNoTracking().Where(w => w.Id == mainId || w.MainWorkspaceId == mainId);
        var rows = await mine
            .OrderBy(w => w.MainWorkspaceId != null).ThenBy(w => w.Id)
            .Select(w => new
            {
                w.Id, w.Name, w.Area, w.Currency, w.StateId, w.CityId, w.CountryId, w.MainWorkspaceId, w.BlockedAt,
                InsideNow = db.Visits.Count(v => v.WorkspaceId == w.Id && v.CheckedOutAt == null),
                VisitsToday = db.Visits.Count(v => v.WorkspaceId == w.Id && v.CheckedInAt >= today),
                // What the app calls money in: cash put in the drawer isn't earned.
                MoneyInToday = db.MoneyEntries
                    .Where(m => m.WorkspaceId == w.Id && m.OccurredAt >= today && m.Currency == w.Currency &&
                                m.Kind == MoneyEntryKind.Income && !m.FromDrawer)
                    .Sum(m => (decimal?)m.Amount) ?? 0,
            })
            .ToListAsync(ct);
        var setups = await SetupBasics.In(db).Where(s => mine.Any(w => w.Id == s.WorkspaceId))
            .ToDictionaryAsync(s => s.WorkspaceId, ct);
        return rows.Select(w =>
        {
            var setup = setups.GetValueOrDefault(w.Id);
            var (_, state, city) = locationCatalog.NamesOf(w.CountryId, w.StateId, w.CityId);
            return new BranchSummary(
                w.Id, w.Name,
                SetupBasics.Text(setup?.City) ?? city ?? state,
                SetupBasics.Text(setup?.Area) ?? SetupBasics.Text(w.Area),
                w.MainWorkspaceId is null, w.BlockedAt is not null, w.Currency,
                w.InsideNow, w.VisitsToday, w.MoneyInToday);
        }).ToList();
    }

    /// <summary>Adds a branch: the same details as at sign-up, on the plan they already have.</summary>
    [HttpPost("branches")]
    public async Task<IActionResult> AddBranch(CreateWorkspaceRequest req)
    {
        await workspace.RequirePlanAsync(SubscriptionPlan.Pro);
        var mainId = await workspace.MainIdAsync();
        if (await AddedWithAsync(mainId, req.AddKey) is { } added)
            return Ok(new { Id = added });
        try
        {
            return await Add(req, mainId);
        }
        catch (DbUpdateException) when (req.AddKey is not null)
        {
            // The same add, saved a moment earlier by the other try.
            if (await AddedWithAsync(mainId, req.AddKey) is { } same)
                return Ok(new { Id = same });
            throw;
        }
    }

    /// <summary>
    /// Deletes one of the owner's branches with everything saved in it, on
    /// any plan. The main workspace stays: it carries the plan and login.
    /// </summary>
    [HttpDelete("branches/{id:int}")]
    public async Task<IActionResult> DeleteBranch(int id, CancellationToken ct)
    {
        var mainId = await workspace.MainIdAsync();
        if (!await db.Workspaces.AnyAsync(w => w.Id == id && w.MainWorkspaceId == mainId, ct))
            return NotFound("This branch no longer exists.");
        await using (var all = await db.Database.BeginTransactionAsync(ct))
        {
            await db.DeleteWorkspacesAsync([id], ct);
            await all.CommitAsync(ct);
        }
        cache.Remove(CurrentWorkspace.CacheKey(UserId));
        return NoContent();
    }

    /// <summary>The branch an earlier try with this key already added.</summary>
    Task<int?> AddedWithAsync(int mainId, Guid? key) => key is null
        ? Task.FromResult<int?>(null)
        : db.Workspaces.AsNoTracking()
            .Where(w => w.MainWorkspaceId == mainId && w.AddKey == key)
            .Select(w => (int?)w.Id)
            .FirstOrDefaultAsync();

    async Task<IActionResult> Add(CreateWorkspaceRequest req, int? mainId)
    {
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
            OwnerUserId = UserId,
            MainWorkspaceId = mainId,
            AddKey = mainId is null ? null : req.AddKey
        };
        if (locationCatalog.TryGetCurrency(req.CountryId, out var currency))
            ws.Currency = currency;

        // One transaction: a failure must not leave a workspace without its
        // owner or hours (the owner could not retry: "Workspace already exists").
        await using var tx = await db.Database.BeginTransactionAsync();
        if (mainId is { } main)
        {
            // One branch add at a time for an owner: two sent at once can't
            // both pass the limit, and a retry finds what the first one added.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT Id FROM Workspaces WITH (UPDLOCK, HOLDLOCK) WHERE Id = {main}");
            if (await AddedWithAsync(main, req.AddKey) is { } same)
                return Ok(new { Id = same });
            if (await db.Workspaces.CountAsync(w => w.MainWorkspaceId == main) >= InputLimits.Branches)
                return Conflict($"You can have {InputLimits.Branches + 1} places: the main one and {InputLimits.Branches} branches. Contact us to add more.");
        }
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
        cache.Remove(CurrentWorkspace.CacheKey(UserId));
        return Ok(new { ws.Id });
    }

    [HttpPut]    // wizard step 1 and Settings → Workspace
    public async Task<IActionResult> Update(UpdateWorkspaceRequest req)
    {
        var owner = await users.FindByIdAsync(UserId);
        if (owner is null || !owner.EmailConfirmed)
            return StatusCode(StatusCodes.Status403Forbidden, "Confirm your email before updating a workspace.");

        var ws = await ShownAsync();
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
        var ws = await ShownAsync();
        return ws is null ? NotFound("Create your workspace first.") : Ok(ws);
    }

    async Task<Workspace?> ShownAsync() =>
        await workspace.FindIdAsync() is { } id
            ? await db.Workspaces.Include(w => w.OpeningHours).FirstOrDefaultAsync(w => w.Id == id)
            : null;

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
