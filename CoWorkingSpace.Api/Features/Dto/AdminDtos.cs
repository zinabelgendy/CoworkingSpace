using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Dto;

/// <summary>
/// One workspace as the admin sees it in the list. With MainWorkspaceId it is
/// a branch: the plan is that workspace's.
/// </summary>
public record AdminWorkspace(
    int Id,
    string Name,
    string OwnerName,
    string? OwnerEmail,
    string Phone,
    string PhoneCode,
    string Location,
    DateTimeOffset CreatedAt,
    int Customers,
    DateTimeOffset? LastVisitAt,
    SubscriptionPlan Plan,
    SubscriptionBilling? Billing,
    DateOnly? SubscribedOn,
    DateOnly? PaidUntil,
    SubscriptionPlan? RequestedPlan,
    SubscriptionBilling? RequestedBilling,
    DateTimeOffset? RequestedAt,
    DateTimeOffset? BlockedAt,
    string? BlockNote,
    int? MainWorkspaceId,
    decimal? PaidPrice,
    decimal? RequestedPrice,
    int? RequestedFreeMonths,
    bool LeftOut);

/// <summary>
/// What one workspace pays, as the admin corrects it. PaidPrice: one payment;
/// null: today's price. LeftOut: not in the money numbers and the graph.
/// </summary>
public record IncomeCorrection(
    [Required] int? Id, [Range(0, 1_000_000)] decimal? PaidPrice, bool LeftOut);

/// <summary>The plan a workspace was on from At until its next one.</summary>
public record AdminPlanChange(
    int WorkspaceId, DateTimeOffset At, SubscriptionPlan Plan, SubscriptionBilling? Billing,
    decimal? PaidPrice, DateOnly? PaidUntil);

/// <summary>
/// What staff recorded about a workspace's customers: the same rows the
/// workspace's own app loads, without its other money, stock and shifts.
/// </summary>
public record AdminWorkspaceRecords(
    List<Customer> Customers,
    List<Visit> Visits,
    List<Booking> Bookings,
    List<MoneyEntry> MoneyEntries,
    List<CustomerQuestion> Questions,
    List<QuestionResponse> QuestionResponses,
    List<ChangeLogEntry> ChangeLog,
    JsonNode? Setup);

/// <summary>
/// Only Plan counts for the free plan. Without SubscribedOn, a new plan
/// starts today and the same plan keeps its day. The same plan and way of
/// paying keep their price; another one is at today's price.
/// </summary>
public record ChangePlanRequest(
    [Required] SubscriptionPlan? Plan, SubscriptionBilling? Billing,
    DateOnly? SubscribedOn, DateOnly? PaidUntil);

/// <summary>Note: why, for the admin only.</summary>
public record BlockWorkspaceRequest(
    [Required] bool? Blocked, [MaxLength(AdminLimits.Note)] string? Note);

/// <summary>
/// Undo: a workspace's plan, what its owner asked for and its block, as they
/// were before an admin change, put back as they were.
/// </summary>
public record RestoreWorkspaceRequest(
    [Required] SubscriptionPlan? Plan, SubscriptionBilling? Billing,
    DateOnly? SubscribedOn, DateOnly? PaidUntil,
    [Range(0, 1_000_000)] decimal? PaidPrice,
    SubscriptionPlan? RequestedPlan, SubscriptionBilling? RequestedBilling, DateTimeOffset? RequestedAt,
    [Range(0, 1_000_000)] decimal? RequestedPrice, [Range(0, 24)] int? RequestedFreeMonths,
    DateTimeOffset? BlockedAt, [MaxLength(AdminLimits.Note)] string? BlockNote);

/// <summary>Name: typed by the admin, so the wrong workspace is never deleted.</summary>
public record DeleteWorkspaceRequest(string? Name);

public static class AdminLimits
{
    public const int Note = 300;
}

/// <summary>
/// A plan an owner waits for. Renews: the plan they have and that still runs,
/// so enabling it starts the day after PaidUntil.
/// </summary>
public record AdminPlanRequest(
    int Id, string Name, SubscriptionPlan RequestedPlan, SubscriptionBilling? RequestedBilling, DateTimeOffset RequestedAt,
    int? RequestedFreeMonths = null, bool Renews = false, DateOnly? PaidUntil = null);

/// <summary>
/// Someone who confirmed their email but hasn't finished the first-time
/// setup. Step: the setup step they reached, 1 to 6; 1 is the workspace's
/// details, so there is no workspace yet. Started: their first login (the
/// confirm link logs them in); last seen: their last login or setup save.
/// UserId: their account, for deleting it.
/// </summary>
public record AdminUnfinishedSetup(
    string UserId, string Email, string? Name, int Step, int? WorkspaceId, string? WorkspaceName,
    string? Phone, string? PhoneCode, DateTimeOffset? StartedAt, DateTimeOffset? LastSeenAt);

/// <summary>Deleting an unfinished account: its email, as the admin saw it.</summary>
public record DeleteUnfinishedRequest(string? Email);
