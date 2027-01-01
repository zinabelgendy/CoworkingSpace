using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// A change staff made to a visit or a booking (a time, the place, the total),
/// kept for the owner: who, when, what, the price before and after, and why.
/// </summary>
public class ChangeLogEntry : WorkspaceRecord
{
    public required DateTimeOffset At { get; set; }

    /// <summary>"timeChanged", "editActive"… A name, so a newer app can add kinds.</summary>
    [Required, MaxLength(40), RegularExpression("^[A-Za-z]+$")]
    public required string Kind { get; set; }

    /// <summary>Who was on shift, as written on the shift.</summary>
    [MaxLength(120)] public string By { get; set; } = "";
    [MaxLength(64)] public string? ShiftId { get; set; }

    [MaxLength(64)] public string? VisitId { get; set; }
    [MaxLength(64)] public string? BookingId { get; set; }
    [MaxLength(64)] public string? CustomerId { get; set; }

    [MaxItems(20)] public List<ChangedField> Fields { get; set; } = [];

    [Money, Precision(18, 4)] public decimal? PriceBefore { get; set; }
    [Money, Precision(18, 4)] public decimal? PriceAfter { get; set; }

    /// <summary>Which reason was picked ("waited"), or that it was typed.</summary>
    [MaxLength(40)] public string? ReasonCode { get; set; }
    [MaxLength(500)] public string? Reason { get; set; }
}

/// <summary>One thing that changed: what it was and what it is now.</summary>
public class ChangedField
{
    [Required, MaxLength(40)] public string Name { get; set; } = "";
    [MaxLength(300)] public string Before { get; set; } = "";
    [MaxLength(300)] public string After { get; set; } = "";
}
