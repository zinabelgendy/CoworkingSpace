using System.Security.Claims;
using System.Text.Json.Nodes;
using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using static CoWorkingSpace.Api.Data.SetupBasics;
using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>
/// Every workspace and its subscription, for the admin only (see
/// <see cref="AdminAccount"/>). A workspace's records can be read here or
/// deleted with the whole workspace, never changed.
/// </summary>
[ApiController]
[Route("api/admin/workspaces")]
[Authorize(Roles = AdminAccount.Role)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
public class AdminController(
    AppDbContext db,
    LocationCatalog locations,
    IMemoryCache cache,
    AuthSessions sessions,
    PlanPricing pricing,
    TimeProvider time,
    ILogger<AdminController> logger) : ControllerBase
{
    string AdminId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<List<AdminWorkspace>> List(CancellationToken ct) => await Load(null, ct);

    /// <summary>
    /// The plans owners asked for, newest first. Small, because an open admin
    /// page asks every few seconds.
    /// </summary>
    [HttpGet("requests")]
    public async Task<List<AdminPlanRequest>> Requests(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var waiting = await db.Workspaces.AsNoTracking()
            .Where(w => w.RequestedPlan != null)
            .OrderByDescending(w => w.RequestedAt)
            .Select(w => new { w.Id, w.Name, w.RequestedPlan, w.RequestedBilling, w.RequestedAt, w.RequestedFreeMonths,
                w.SubscriptionPlan, w.PaidUntil })
            .ToListAsync(ct);
        return [.. waiting.Select(w =>
        {
            var renews = Workspace.Renews(w.RequestedPlan!.Value, w.SubscriptionPlan, w.PaidUntil, now);
            return new AdminPlanRequest(w.Id, w.Name, w.RequestedPlan.Value, w.RequestedBilling, w.RequestedAt!.Value,
                w.RequestedFreeMonths, renews, renews ? w.PaidUntil : null);
        })];
    }

    /// <summary>Everything staff recorded about this workspace's customers.</summary>
    [HttpGet("{id:int}/records")]
    public async Task<ActionResult<AdminWorkspaceRecords>> Records(int id, CancellationToken ct)
    {
        if (!await db.Workspaces.AnyAsync(w => w.Id == id, ct)) return Missing();
        logger.LogInformation("Admin {AdminId} opened the customers of workspace {WorkspaceId}", AdminId, id);
        var setup = await db.WorkspaceSetups.AsNoTracking()
            .Where(s => s.WorkspaceId == id).Select(s => s.Document).FirstOrDefaultAsync(ct);
        return new AdminWorkspaceRecords(
            await Of(db.Customers, id).ToListAsync(ct),
            await Of(db.Visits, id).ToListAsync(ct),
            await Of(db.Bookings, id).ToListAsync(ct),
            await Of(db.MoneyEntries, id).Where(m => m.CustomerId != null).ToListAsync(ct),
            await Of(db.Questions, id).ToListAsync(ct),
            await Of(db.QuestionResponses, id).ToListAsync(ct),
            setup is null ? null : WithoutPins(JsonNode.Parse(setup)));
    }

    [HttpPut("{id:int}/plan")]
    public async Task<ActionResult<AdminWorkspace>> ChangePlan(int id, ChangePlanRequest req, CancellationToken ct)
    {
        var workspace = await db.Workspaces.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (workspace is null) return Missing();
        if (workspace.MainWorkspaceId is not null)
            return Problem(statusCode: 400, title: "A branch is on the plan of its main workspace. Change it there.");
        var paid = req.Plan != SubscriptionPlan.Free;
        var billing = paid ? req.Billing ?? SubscriptionBilling.Monthly : (SubscriptionBilling?)null;
        var kept = workspace.SubscriptionPlan == req.Plan ? workspace.SubscribedOn : null;
        // Their price stays while plan and way of paying stay.
        var samePrice = workspace.SubscriptionPlan == req.Plan && workspace.SubscriptionBilling == billing;
        workspace.PaidPrice = !paid ? null
            : samePrice && workspace.PaidPrice is { } price ? price
            : (await pricing.OfAsync(req.Plan!.Value, billing!.Value, ct)).Price;
        workspace.SubscribedOn = paid
            ? req.SubscribedOn ?? kept ?? SubscriptionRules.Today(time.GetUtcNow())
            : null;
        workspace.SubscriptionPlan = req.Plan!.Value;
        workspace.SubscriptionBilling = billing;
        workspace.PaidUntil = paid ? req.PaidUntil : null;
        workspace.ForgetRequest();
        await db.SaveChangesAsync(ct);
        cache.Remove(CurrentWorkspace.CacheKey(workspace.OwnerUserId));
        logger.LogWarning("Admin {AdminId} changed workspace {WorkspaceId} to plan {Plan}, {Billing}, paid until {PaidUntil}",
            AdminId, id, workspace.SubscriptionPlan, workspace.SubscriptionBilling, workspace.PaidUntil);
        return (await Load(id, ct)).Single();
    }

    /// <summary>
    /// Turns on the plan the owner asked for, at the price and free months of
    /// the day they asked: monthly with one month free runs two months.
    /// Renewing the plan that still runs adds to its last day.
    /// </summary>
    [HttpPost("{id:int}/enable")]
    public async Task<ActionResult<AdminWorkspace>> Enable(int id, CancellationToken ct)
    {
        var workspace = await db.Workspaces.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (workspace is null) return Missing();
        if (workspace.RequestedPlan is not { } plan)
            return Problem(statusCode: 409, title: "This workspace isn't asking for a plan now.");
        // Asked before prices were kept: today's price.
        workspace.RequestedPrice ??= (await pricing.OfAsync(
            plan, workspace.RequestedBilling ?? SubscriptionBilling.Monthly, ct)).Price;
        workspace.EnableRequestedPlan(time.GetUtcNow());
        await db.SaveChangesAsync(ct);
        cache.Remove(CurrentWorkspace.CacheKey(workspace.OwnerUserId));
        logger.LogWarning("Admin {AdminId} enabled plan {Plan}, {Billing} for workspace {WorkspaceId}, paid until {PaidUntil}",
            AdminId, workspace.SubscriptionPlan, workspace.SubscriptionBilling, id, workspace.PaidUntil);
        return (await Load(id, ct)).Single();
    }

    /// <summary>
    /// Undo of a plan change, an enable, a block or an unblock: puts back the
    /// plan, what the owner asked for and the block as the admin saw them.
    /// </summary>
    [HttpPut("{id:int}/restore")]
    public async Task<ActionResult<AdminWorkspace>> Restore(int id, RestoreWorkspaceRequest req, CancellationToken ct)
    {
        var workspace = await db.Workspaces.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (workspace is null) return Missing();
        if (req.RequestedPlan == SubscriptionPlan.Free)
            return Problem(statusCode: 400, title: "Nobody asks for the free plan.");
        var now = time.GetUtcNow();
        workspace.Restore(
            (req.Plan!.Value, req.Billing, req.SubscribedOn, req.PaidUntil, req.PaidPrice),
            req.RequestedPlan is { } asked
                ? (asked, req.RequestedBilling, req.RequestedAt ?? now, req.RequestedPrice, req.RequestedFreeMonths)
                : null,
            req.BlockedAt is { } blockedAt
                ? (blockedAt, string.IsNullOrWhiteSpace(req.BlockNote) ? null : req.BlockNote.Trim())
                : null);
        await db.SaveChangesAsync(ct);
        cache.Remove(CurrentWorkspace.CacheKey(workspace.OwnerUserId));
        logger.LogWarning("Admin {AdminId} undid a change of workspace {WorkspaceId}: plan {Plan}, paid until {PaidUntil}, {Blocked}",
            AdminId, id, workspace.SubscriptionPlan, workspace.PaidUntil, workspace.BlockedAt is null ? "open" : "blocked");
        return (await Load(id, ct)).Single();
    }

    /// <summary>
    /// Blocks the workspace on all its devices, or opens it again, its
    /// branches with it. Nothing in it is deleted.
    /// </summary>
    [HttpPut("{id:int}/block")]
    public async Task<ActionResult<AdminWorkspace>> Block(int id, BlockWorkspaceRequest req, CancellationToken ct)
    {
        var workspace = await db.Workspaces.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (workspace is null) return Missing();
        var blocked = req.Blocked!.Value;
        workspace.BlockedAt = blocked ? workspace.BlockedAt ?? time.GetUtcNow() : null;
        workspace.BlockNote = blocked && !string.IsNullOrWhiteSpace(req.Note) ? req.Note.Trim() : null;
        await db.SaveChangesAsync(ct);
        cache.Remove(CurrentWorkspace.CacheKey(workspace.OwnerUserId));
        logger.LogWarning("Admin {AdminId} {Action} workspace {WorkspaceId}",
            AdminId, blocked ? "blocked" : "unblocked", id);
        return (await Load(id, ct)).Single();
    }

    /// <summary>
    /// Deletes the workspace with its branches, everything saved in them and
    /// its owner's login. A branch goes alone: the owner keeps the rest. All
    /// of it or nothing, and it can't be undone.
    /// </summary>
    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id, DeleteWorkspaceRequest req, CancellationToken ct)
    {
        var workspace = await db.Workspaces.AsNoTracking()
            .Where(w => w.Id == id).Select(w => new { w.Name, w.OwnerUserId, w.MainWorkspaceId }).FirstOrDefaultAsync(ct);
        if (workspace is null) return Missing();
        if (!string.Equals(req.Name?.Trim(), workspace.Name.Trim(), StringComparison.OrdinalIgnoreCase))
            return Problem(statusCode: 400, title: "The name you typed isn't this workspace's name.");

        // Logged out first, so no device writes into it meanwhile.
        var owner = workspace.OwnerUserId;
        var isBranch = workspace.MainWorkspaceId is not null;
        if (!isBranch) await sessions.RevokeAllAsync(owner);
        await using (var all = await db.Database.BeginTransactionAsync(ct))
        {
            var gone = await db.Workspaces.Where(w => w.Id == id || w.MainWorkspaceId == id)
                .Select(w => w.Id).ToListAsync(ct);
            await db.DeleteWorkspacesAsync(gone, ct);
            if (!isBranch) await DeleteLoginAsync(owner, ct);
            await all.CommitAsync(ct);
        }
        cache.Remove(CurrentWorkspace.CacheKey(owner));
        logger.LogWarning("Admin {AdminId} deleted workspace {WorkspaceId} and all its data", AdminId, id);
        return NoContent();
    }

    /// <summary>The owner's account, unless it is the admin's. Their email can sign up again.</summary>
    async Task DeleteLoginAsync(string userId, CancellationToken ct)
    {
        var isAdmin = await db.UserRoles.AnyAsync(
            r => r.UserId == userId && db.Roles.Any(role => role.Id == r.RoleId && role.Name == AdminAccount.Role), ct);
        if (isAdmin) return;
        await db.UserRoles.Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserClaims.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserLogins.Where(l => l.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(ct); // with their sessions
    }

    ObjectResult Missing() => Problem(statusCode: 404, title: "This workspace no longer exists.");

    static IQueryable<T> Of<T>(DbSet<T> set, int workspaceId) where T : WorkspaceRecord =>
        set.AsNoTracking().Where(r => r.WorkspaceId == workspaceId);

    /// <summary>Newest first; only <paramref name="id"/> when given.</summary>
    async Task<List<AdminWorkspace>> Load(int? id, CancellationToken ct)
    {
        var rows = await db.Workspaces.AsNoTracking()
            .Where(w => id == null || w.Id == id)
            .OrderByDescending(w => w.CreatedAt)
            .Select(w => new
            {
                Workspace = w,
                OwnerEmail = db.Users.Where(u => u.Id == w.OwnerUserId).Select(u => u.Email).FirstOrDefault(),
                OwnerName = db.Staff.Where(s => s.WorkspaceId == w.Id && s.Role == StaffRole.Owner)
                    .Select(s => s.Name).FirstOrDefault(),
                Customers = db.Customers.Count(c => c.WorkspaceId == w.Id),
                LastVisitAt = db.Visits.Where(v => v.WorkspaceId == w.Id)
                    .Max(v => (DateTimeOffset?)v.CheckedInAt),
            })
            .ToListAsync(ct);

        var setups = await SetupBasics.In(db).Where(s => id == null || s.WorkspaceId == id)
            .ToDictionaryAsync(s => s.WorkspaceId, ct);

        return rows.Select(row =>
        {
            var w = row.Workspace;
            var setup = setups.GetValueOrDefault(w.Id);
            return new AdminWorkspace(
                w.Id, w.Name,
                Text(setup?.OwnerName) ?? row.OwnerName ?? "",
                row.OwnerEmail, w.Phone, w.PhoneCode,
                Location(w, setup),
                new DateTimeOffset(DateTime.SpecifyKind(w.CreatedAt, DateTimeKind.Utc)),
                row.Customers, row.LastVisitAt,
                w.SubscriptionPlan, w.SubscriptionBilling, w.SubscribedOn, w.PaidUntil,
                w.RequestedPlan, w.RequestedBilling, w.RequestedAt,
                w.BlockedAt, w.BlockNote, w.MainWorkspaceId,
                w.PaidPrice, w.RequestedPrice, w.RequestedFreeMonths);
        }).ToList();
    }

    /// <summary>"Dokki, Giza, Egypt".</summary>
    string Location(Workspace w, SetupBasics? setup)
    {
        var (country, state, city) = locations.NamesOf(w.CountryId, w.StateId, w.CityId);
        string?[] parts = [Text(setup?.Area) ?? Text(w.Area), Text(setup?.City) ?? city ?? state, country];
        return string.Join(", ", parts.Where(p => p is not null).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The setup without its PIN hashes: nobody but the workspace needs them.</summary>
    static JsonNode? WithoutPins(JsonNode? node)
    {
        if (node is JsonObject item)
        {
            foreach (var name in item.Select(p => p.Key).ToList())
                if (name.EndsWith("PinHash", StringComparison.OrdinalIgnoreCase)) item.Remove(name);
                else WithoutPins(item[name]);
        }
        else if (node is JsonArray list)
            foreach (var child in list) WithoutPins(child);
        return node;
    }
}
