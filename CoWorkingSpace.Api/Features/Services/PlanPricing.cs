using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Services;

/// <summary>
/// The Flatseat prices and offers: read by everyone, changed by the admin.
/// A change never touches what a workspace already pays or asked for.
/// </summary>
public class PlanPricing(AppDbContext db, TimeProvider time)
{
    DateOnly Today => SubscriptionRules.Today(time.GetUtcNow());

    Task<List<PlanPrice>> AllAsync(CancellationToken ct) =>
        db.PlanPrices.AsNoTracking().OrderBy(p => p.Plan).ThenBy(p => p.Billing).ToListAsync(ct);

    /// <summary>What can be asked for today: only offers still running.</summary>
    public async Task<List<PlanPriceState>> ForOwnersAsync(CancellationToken ct)
    {
        var today = Today;
        return (await AllAsync(ct)).Select(p =>
        {
            var free = p.FreeMonthsOn(today);
            var sale = p.SalePercentOn(today);
            return new PlanPriceState(p.Plan, p.Billing, p.Price, free, free > 0 || sale > 0 ? p.OfferEndsOn : null,
                sale, p.PriceOn(today));
        }).ToList();
    }

    /// <summary>As the admin set them, ended offers too.</summary>
    public async Task<List<PlanPriceState>> ForAdminAsync(CancellationToken ct) =>
        (await AllAsync(ct)).Select(p => new PlanPriceState(p.Plan, p.Billing, p.Price, p.FreeMonths, p.OfferEndsOn,
                p.SalePercent, p.PriceOn(Today)))
            .ToList();

    /// <summary>One payment of a plan started today, a running sale taken off.</summary>
    public async Task<decimal> TodayAsync(SubscriptionPlan plan, SubscriptionBilling billing, CancellationToken ct) =>
        (await OfAsync(plan, billing, ct)).PriceOn(Today);

    public async Task<PlanPrice> OfAsync(SubscriptionPlan plan, SubscriptionBilling billing, CancellationToken ct) =>
        await db.PlanPrices.AsNoTracking().FirstOrDefaultAsync(p => p.Plan == plan && p.Billing == billing, ct)
        ?? throw new BadHttpRequestException("This plan has no price yet.");

    public async Task SaveAsync(IReadOnlyList<SavePlanPriceRequest> prices, CancellationToken ct)
    {
        if (prices.Any(p => p.Plan == SubscriptionPlan.Free))
            throw new BadHttpRequestException("The free plan has no price.");
        if (prices.GroupBy(p => (p.Plan, p.Billing)).Any(g => g.Count() > 1))
            throw new BadHttpRequestException("Each plan and way of paying once.");
        if (prices.Any(p => (p.FreeMonths > 0 || p.SalePercent > 0) && p.OfferEndsOn < Today))
            throw new BadHttpRequestException("An offer can't end before today.");

        var saved = await db.PlanPrices.ToDictionaryAsync(p => (p.Plan, p.Billing), ct);
        var now = time.GetUtcNow();
        foreach (var req in prices)
        {
            var key = (req.Plan!.Value, req.Billing!.Value);
            if (!saved.TryGetValue(key, out var price))
                db.PlanPrices.Add(price = new PlanPrice { Plan = key.Item1, Billing = key.Item2 });
            price.Price = req.Price!.Value;
            price.FreeMonths = req.FreeMonths;
            price.SalePercent = req.SalePercent;
            price.OfferEndsOn = req.FreeMonths > 0 || req.SalePercent > 0 ? req.OfferEndsOn : null;
            price.UpdatedAt = now;
        }
        await db.SaveChangesAsync(ct);
    }
}
