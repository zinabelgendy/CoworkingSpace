using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>The Flatseat prices and offers running today, for the website and the app.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/plans")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
public class PlansController(PlanPricing pricing) : ControllerBase
{
    [HttpGet]
    public Task<List<PlanPriceState>> Get(CancellationToken ct) => pricing.ForOwnersAsync(ct);
}

/// <summary>
/// The admin sets the prices and offers. Workspaces keep what they pay, or
/// asked for, until they renew.
/// </summary>
[ApiController]
[Route("api/admin/plans")]
[Authorize(Roles = AdminAccount.Role)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
public class AdminPlansController(PlanPricing pricing, ILogger<AdminPlansController> logger) : ControllerBase
{
    [HttpGet]
    public Task<List<PlanPriceState>> Get(CancellationToken ct) => pricing.ForAdminAsync(ct);

    [HttpPut]
    public async Task<List<PlanPriceState>> Save(List<SavePlanPriceRequest> prices, CancellationToken ct)
    {
        await pricing.SaveAsync(prices, ct);
        logger.LogWarning("Admin changed the plan prices: {Prices}",
            string.Join(", ", prices.Select(p => $"{p.Plan} {p.Billing} {p.Price} -{p.SalePercent}% +{p.FreeMonths} free")));
        return await pricing.ForAdminAsync(ct);
    }
}
