using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>
/// The Flatseat plan of the signed-in owner, for all their branches. They can
/// only ask for one: the admin enables it (see <see cref="AdminController"/>).
/// </summary>
[ApiController]
[Route("api/subscription")]
[Authorize(Roles = "Owner")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
public class SubscriptionController(
    AppDbContext db,
    ICurrentWorkspace workspace,
    PlanPricing pricing,
    TimeProvider time,
    ILogger<SubscriptionController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<SubscriptionState> Get(CancellationToken ct)
    {
        var id = await workspace.MainIdAsync();
        return StateOf(await db.Workspaces.AsNoTracking().SingleAsync(w => w.Id == id, ct));
    }

    /// <summary>
    /// Asks at today's price and offer: they are kept for this owner even if
    /// the admin changes them. Asking again replaces what was asked before.
    /// </summary>
    [HttpPost("request")]
    public async Task<ActionResult<SubscriptionState>> Ask(RequestPlanRequest req, CancellationToken ct)
    {
        if (req.Plan == SubscriptionPlan.Free) return BadRequest("Pick Plus or Pro.");
        var price = await pricing.OfAsync(req.Plan!.Value, req.Billing!.Value, ct);
        var id = await workspace.MainIdAsync();
        var mine = await db.Workspaces.SingleAsync(w => w.Id == id, ct);
        mine.RequestPlan(price, time.GetUtcNow());
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Workspace {WorkspaceId} asked for plan {Plan}, {Billing}", id, req.Plan, req.Billing);
        return StateOf(mine);
    }

    SubscriptionState StateOf(Workspace w) => new(
        w.SubscriptionPlan, w.SubscriptionBilling, w.PaidUntil,
        SubscriptionRules.IsRunning(w.SubscriptionPlan, w.PaidUntil, time.GetUtcNow()),
        w.RequestedPlan, w.RequestedBilling,
        w.PaidPrice, w.RequestedPrice, w.RequestedFreeMonths);
}
