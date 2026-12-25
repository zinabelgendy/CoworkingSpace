using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Dto;

/// <summary>
/// A Flatseat plan's price for one way of paying. For owners and the
/// website, FreeMonths and SalePercent are the offer running today (0 when
/// none); the admin sees the offer as set, also once it ended. Price is
/// always the full one, SalePrice what is paid today.
/// </summary>
public record PlanPriceState(
    SubscriptionPlan Plan, SubscriptionBilling Billing, decimal Price, int FreeMonths, DateOnly? OfferEndsOn,
    int SalePercent, decimal SalePrice);

/// <summary>One price and its offer, as the admin sets them.</summary>
public record SavePlanPriceRequest(
    [Required] SubscriptionPlan? Plan,
    [Required] SubscriptionBilling? Billing,
    [Required, Range(1, PlanPriceLimits.Price)] decimal? Price,
    [Range(0, PlanPriceLimits.FreeMonths)] int FreeMonths,
    DateOnly? OfferEndsOn,
    [Range(0, PlanPriceLimits.SalePercent)] int SalePercent = 0);

public static class PlanPriceLimits
{
    public const int Price = 1_000_000;
    public const int FreeMonths = 24;
    public const int SalePercent = 90;
}
