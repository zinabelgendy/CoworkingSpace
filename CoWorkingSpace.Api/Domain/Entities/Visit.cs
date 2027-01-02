using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>A check-in at the front desk (walk-in or from a booking).</summary>
public class Visit : WorkspaceRecord, IValidatableObject
{
    [MaxLength(64)] public string? CustomerId { get; set; }
    public required DateTimeOffset CheckedInAt { get; set; }
    public DateTimeOffset? CheckedOutAt { get; set; }
    public SpaceType? SpaceType { get; set; }
    [MaxLength(120)] public string? SpaceName { get; set; }
    [MaxLength(2000)] public string? Notes { get; set; }
    [Money, Precision(18, 4)] public decimal Amount { get; set; }
    [MaxLength(40)] public string? PaymentMethod { get; set; }
    public bool IsPaid { get; set; }
    /// <summary>The part of Amount they left without paying.</summary>
    [Money, Precision(18, 4)] public decimal Owed { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    /// <summary>Until when Amount covers them, when they stay longer than that: the time after it is charged on top.</summary>
    public DateTimeOffset? PriceUntil { get; set; }
    [Range(1, 10000)] public int People { get; set; } = 1;
    public bool CoveredByPlan { get; set; }
    [MaxLength(64)] public string? BookingId { get; set; }
    [MaxLength(120)] public string? PriceLabel { get; set; }

    // Small lists that only make sense inside their visit: stored as JSON
    // columns, read and written together with the visit.
    [MaxItems(100)] public List<Guest> Guests { get; set; } = [];
    [MaxItems(200)] public List<VisitItem> Items { get; set; } = [];
    [MaxItems(100)] public List<SeatMove> Moves { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (CheckedOutAt < CheckedInAt)
            yield return new("Check-out cannot be before check-in.", [nameof(CheckedOutAt)]);
    }
}

public class Guest
{
    [Required, MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(32)] public string? Phone { get; set; }
    [MaxLength(64)] public string? CustomerId { get; set; }
}

public class VisitItem
{
    [MaxLength(64)] public string? ProductId { get; set; }
    [Required, MaxLength(120)] public string Name { get; set; } = "";
    [Money] public decimal Price { get; set; }
    [Range(1, 10000)] public int Quantity { get; set; } = 1;
}

/// <summary>A move to another seat or room during the visit.</summary>
public class SeatMove
{
    [Required, MaxLength(120)] public string From { get; set; } = "";
    [Required, MaxLength(120)] public string To { get; set; } = "";
    public DateTimeOffset At { get; set; }
    [Money] public decimal AmountBefore { get; set; }
    [Money] public decimal AmountAfter { get; set; }
    [Money] public decimal PaidBefore { get; set; }
    [Money] public decimal? EarlierCharge { get; set; }
    [MaxLength(200)] public string? EarlierDetail { get; set; }
    /// <summary>The place they left was on their plan (null: from before this was kept).</summary>
    public bool? WasOnPlan { get; set; }
}
