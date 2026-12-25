namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// The plan a workspace was on from <see cref="At"/> until its next row: what
/// the admin's graph of money and plans over time is drawn from. Written with
/// every change of the plan; a corrected price is corrected here too.
/// </summary>
public class PlanChange
{
    public int Id { get; set; }
    public int WorkspaceId { get; set; }
    public DateTimeOffset At { get; set; }
    public SubscriptionPlan Plan { get; set; }
    public SubscriptionBilling? Billing { get; set; }
    public decimal? PaidPrice { get; set; }
    public DateOnly? PaidUntil { get; set; }

    public static PlanChange Of(Workspace w, DateTimeOffset now) => new()
    {
        WorkspaceId = w.Id,
        At = now,
        Plan = w.SubscriptionPlan,
        Billing = w.SubscriptionBilling,
        PaidPrice = w.PaidPrice,
        PaidUntil = w.PaidUntil,
    };
}
