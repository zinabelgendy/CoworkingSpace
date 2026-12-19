using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Dto;

/// <summary>
/// The owner's own plan. Running: false on the free plan and once the last
/// paid day is over. PaidPrice: one payment, theirs until they renew.
/// Requested: what they asked us for and don't have yet, at the price and
/// free months of the day they asked.
/// </summary>
public record SubscriptionState(
    SubscriptionPlan Plan,
    SubscriptionBilling? Billing,
    DateOnly? PaidUntil,
    bool Running,
    SubscriptionPlan? RequestedPlan,
    SubscriptionBilling? RequestedBilling,
    decimal? PaidPrice = null,
    decimal? RequestedPrice = null,
    int? RequestedFreeMonths = null);

public record RequestPlanRequest(
    [Required] SubscriptionPlan? Plan, [Required] SubscriptionBilling? Billing);
