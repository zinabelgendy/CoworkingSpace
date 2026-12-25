using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using CoWorkingSpace.Api.Features.Dto;

namespace CoWorkingSpace.Api.Domain.Entities;

public class Workspace
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";          // only our team sees it
    public string PhoneCode { get; set; } = "+20";
    public int? CountryId { get; set; }
    public int? StateId { get; set; }
    public int? CityId { get; set; }
    public string? Area { get; set; }                // becomes the branch name
    public string Currency { get; set; } = "EGP";    // set from the country
    public bool Open24Hours { get; set; }
    public bool EveryDaySameHours { get; set; }

    public string OwnerUserId { get; set; } = "";    // the Identity user who created it
    /// <summary>
    /// The workspace this is a branch of; null for a main one. A branch has
    /// its own records and settings, and lives on the main one's plan.
    /// </summary>
    [JsonIgnore] public int? MainWorkspaceId { get; set; }
    /// <summary>The key the app sent when it added this branch.</summary>
    [JsonIgnore] public Guid? AddKey { get; set; }
    public bool SetupCompleted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // What they pay us, and whether they may use the app. Only the admin
    // changes these; the owner reads their plan at /api/subscription.
    [JsonIgnore] public SubscriptionPlan SubscriptionPlan { get; set; }
    [JsonIgnore] public SubscriptionBilling? SubscriptionBilling { get; set; }
    /// <summary>The day they took the plan they are on; null on the free plan.</summary>
    [JsonIgnore] public DateOnly? SubscribedOn { get; set; }
    [JsonIgnore] public DateOnly? PaidUntil { get; set; }
    /// <summary>One payment of the plan they are on, kept until they renew.</summary>
    [JsonIgnore] public decimal? PaidPrice { get; set; }
    /// <summary>
    /// Left out of the admin's money numbers and graph: a test workspace, or
    /// one that doesn't really pay.
    /// </summary>
    [JsonIgnore] public bool LeftOutOfIncome { get; set; }
    /// <summary>The plan the owner asked for, until the admin enables one.</summary>
    [JsonIgnore] public SubscriptionPlan? RequestedPlan { get; set; }
    [JsonIgnore] public SubscriptionBilling? RequestedBilling { get; set; }
    [JsonIgnore] public DateTimeOffset? RequestedAt { get; set; }
    /// <summary>The price and free months when they asked: theirs even if the admin changes them.</summary>
    [JsonIgnore] public decimal? RequestedPrice { get; set; }
    [JsonIgnore] public int? RequestedFreeMonths { get; set; }
    /// <summary>Set while the workspace is blocked.</summary>
    [JsonIgnore] public DateTimeOffset? BlockedAt { get; set; }
    [JsonIgnore, MaxLength(AdminLimits.Note)] public string? BlockNote { get; set; }

    public List<OpeningHour> OpeningHours { get; set; } = [];

    /// <summary>
    /// Asks for <paramref name="price"/>'s plan at its price and offer of
    /// today. Asking again replaces what was asked before.
    /// </summary>
    public void RequestPlan(PlanPrice price, DateTimeOffset now)
    {
        RequestedPlan = price.Plan;
        RequestedBilling = price.Billing;
        var today = SubscriptionRules.Today(now);
        RequestedPrice = price.PriceOn(today);
        RequestedFreeMonths = price.FreeMonthsOn(today);
        RequestedAt = now;
    }

    /// <summary>
    /// Asking for the plan they have while it still runs, monthly or yearly:
    /// the new time starts the day after its last paid day.
    /// </summary>
    public static bool Renews(SubscriptionPlan asked, SubscriptionPlan plan, DateOnly? paidUntil, DateTimeOffset now) =>
        asked == plan && SubscriptionRules.IsRunning(plan, paidUntil, now);

    /// <summary>
    /// Turns on what the owner asked for, at the price and offer they asked
    /// with. It starts today; renewing the plan that still runs starts the
    /// day after its last paid day, so no paid day is lost.
    /// </summary>
    public void EnableRequestedPlan(DateTimeOffset now)
    {
        if (RequestedPlan is not { } plan) throw new InvalidOperationException("Nothing was asked for.");
        var billing = RequestedBilling ?? Entities.SubscriptionBilling.Monthly;
        var today = SubscriptionRules.Today(now);
        var renews = Renews(plan, SubscriptionPlan, PaidUntil, now);
        var from = renews && PaidUntil is { } until ? until : today;
        SubscribedOn = renews ? SubscribedOn ?? today : today;
        SubscriptionPlan = plan;
        SubscriptionBilling = billing;
        PaidPrice = RequestedPrice;
        PaidUntil = SubscriptionRules.PaidUntil(from, billing, RequestedFreeMonths ?? 0);
        ForgetRequest();
    }

    /// <summary>
    /// Undo of an admin change: the plan, what was asked for and the block
    /// exactly as they were. The free plan has no dates or price.
    /// </summary>
    public void Restore(
        (SubscriptionPlan Plan, SubscriptionBilling? Billing, DateOnly? SubscribedOn, DateOnly? PaidUntil, decimal? PaidPrice) paid,
        (SubscriptionPlan Plan, SubscriptionBilling? Billing, DateTimeOffset At, decimal? Price, int? FreeMonths)? asked,
        (DateTimeOffset At, string? Note)? blocked)
    {
        var free = paid.Plan == Entities.SubscriptionPlan.Free;
        SubscriptionPlan = paid.Plan;
        SubscriptionBilling = free ? null : paid.Billing;
        SubscribedOn = free ? null : paid.SubscribedOn;
        PaidUntil = free ? null : paid.PaidUntil;
        PaidPrice = free ? null : paid.PaidPrice;
        ForgetRequest();
        if (asked is { } a)
        {
            RequestedPlan = a.Plan;
            RequestedBilling = a.Billing;
            RequestedAt = a.At;
            RequestedPrice = a.Price;
            RequestedFreeMonths = a.FreeMonths;
        }
        BlockedAt = blocked?.At;
        BlockNote = blocked?.Note;
    }

    /// <summary>Whatever they asked for is answered.</summary>
    public void ForgetRequest()
    {
        RequestedPlan = null;
        RequestedBilling = null;
        RequestedAt = null;
        RequestedPrice = null;
        RequestedFreeMonths = null;
    }
}
