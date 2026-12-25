using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// What a Flatseat plan costs for one way of paying, and the offer on it.
/// The admin sets these. A workspace keeps the price and offer it asked
/// with until it renews (see <see cref="Workspace.RequestPlan"/>).
/// </summary>
[PrimaryKey(nameof(Plan), nameof(Billing))]
public class PlanPrice
{
    public SubscriptionPlan Plan { get; set; }
    public SubscriptionBilling Billing { get; set; }

    /// <summary>One payment, in EGP.</summary>
    public decimal Price { get; set; }

    /// <summary>Months given free on top of the paid ones; 0: no offer.</summary>
    public int FreeMonths { get; set; }

    /// <summary>Percent off <see cref="Price"/> while a sale runs; 0: no sale.</summary>
    public int SalePercent { get; set; }

    /// <summary>The last day of the sale and the free months; null: until the admin ends it.</summary>
    public DateOnly? OfferEndsOn { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    bool OfferRunsOn(DateOnly today) => !(OfferEndsOn < today);

    /// <summary>The percent off someone asking on <paramref name="today"/> gets.</summary>
    public int SalePercentOn(DateOnly today) => SalePercent > 0 && OfferRunsOn(today) ? SalePercent : 0;

    /// <summary>One payment asked for on <paramref name="today"/>: a sale's is in whole pounds.</summary>
    public decimal PriceOn(DateOnly today) => SalePercentOn(today) is > 0 and var percent
        ? Math.Max(1, Math.Round(Price * (100 - percent) / 100, 0, MidpointRounding.AwayFromZero))
        : Price;

    /// <summary>The free months someone asking on <paramref name="today"/> gets.</summary>
    public int FreeMonthsOn(DateOnly today) => FreeMonths > 0 && OfferRunsOn(today) ? FreeMonths : 0;

    /// <summary>The prices on the website before the admin changed any.</summary>
    public static readonly PlanPrice[] Defaults =
    [
        new() { Plan = SubscriptionPlan.Plus, Billing = SubscriptionBilling.Monthly, Price = 999 },
        new() { Plan = SubscriptionPlan.Plus, Billing = SubscriptionBilling.Yearly, Price = 9990 },
        new() { Plan = SubscriptionPlan.Pro, Billing = SubscriptionBilling.Monthly, Price = 1999 },
        new() { Plan = SubscriptionPlan.Pro, Billing = SubscriptionBilling.Yearly, Price = 19990 },
    ];
}
