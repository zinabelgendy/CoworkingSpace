using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>A one-time or long-term (repeating, pass or package) booking.</summary>
public class Booking : WorkspaceRecord, IValidatableObject
{
    [Required, MaxLength(64)] public required string CustomerId { get; set; }
    public BookingKind Kind { get; set; } = BookingKind.OneTime;
    public required DateTimeOffset StartsAt { get; set; }
    public required DateTimeOffset EndsAt { get; set; }
    public BookingStatus Status { get; set; } = BookingStatus.Confirmed;
    public SpaceType? SpaceType { get; set; }
    [MaxLength(120)] public string? SpaceName { get; set; }
    [MaxLength(2000)] public string? Notes { get; set; }
    [Money, Precision(18, 4)] public decimal Amount { get; set; }
    [Money, Precision(18, 4)] public decimal PaidAmount { get; set; }
    /// <summary>Repeating days, 1 = Monday … 7 = Sunday.</summary>
    [MaxItems(7)] public List<int> Weekdays { get; set; } = [];
    public DateTimeOffset? Until { get; set; }
    [Range(1, 10000)] public int People { get; set; } = 1;
    [MaxItems(100)] public List<Guest> Guests { get; set; } = [];
    [MaxLength(120)] public string? ChargedBy { get; set; }
    [MaxItems(1000)] public List<DateTimeOffset> SkippedDays { get; set; } = [];
    [MaxItems(1000)] public List<DateTimeOffset> Dates { get; set; } = [];
    [Range(1, 3660)] public int? PassDays { get; set; }
    [Range(0, 100000), Precision(9, 2)] public decimal? PackageHours { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (EndsAt < StartsAt)
            yield return new("A booking cannot end before it starts.", [nameof(EndsAt)]);
        if (Weekdays.Any(d => d is < 1 or > 7))
            yield return new("Weekdays go from 1 (Monday) to 7 (Sunday).", [nameof(Weekdays)]);
    }
}
