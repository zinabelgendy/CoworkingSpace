using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>Money in or out: payments, expenses, drawer cash moves.</summary>
public class MoneyEntry : WorkspaceRecord
{
    public MoneyEntryKind Kind { get; set; } = MoneyEntryKind.Income;
    [Range(typeof(decimal), "0", "1000000000"), Precision(18, 4)] public decimal Amount { get; set; }
    public required DateTimeOffset OccurredAt { get; set; }
    [Required, StringLength(3, MinimumLength = 3)] public required string Currency { get; set; }
    [MaxLength(500)] public string? Description { get; set; }
    [MaxLength(64)] public string? CustomerId { get; set; }
    [MaxLength(64)] public string? BillId { get; set; }
    /// <summary>The visit or the booking it was paid for.</summary>
    [MaxLength(64)] public string? VisitId { get; set; }
    [MaxLength(64)] public string? BookingId { get; set; }
    [MaxLength(40)] public string? PaymentMethod { get; set; }
    public bool FromDrawer { get; set; }
    [MaxLength(60)] public string? Category { get; set; }
    [MaxLength(64)] public string? ShiftId { get; set; }
    [MaxLength(120)] public string? RecordedBy { get; set; }
    /// <summary>Where the photo is on the device that took it (not uploaded).</summary>
    [MaxLength(2048)] public string? ReceiptPhoto { get; set; }
}
