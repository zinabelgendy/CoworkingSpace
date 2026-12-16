using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>Something to pay (rent, internet …) or to collect from a customer.</summary>
public class Bill : WorkspaceRecord
{
    [MaxLength(64)] public string? CustomerId { get; set; }
    [Range(typeof(decimal), "0", "1000000000"), Precision(18, 4)] public decimal Amount { get; set; }
    [Required, StringLength(3, MinimumLength = 3)] public required string Currency { get; set; }
    [MaxLength(500)] public string Description { get; set; } = "";
    public required DateTimeOffset IssuedAt { get; set; }
    public required DateTimeOffset DueAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public BillFrequency Frequency { get; set; } = BillFrequency.OneTime;
    [Range(typeof(decimal), "0", "1000000000"), Precision(18, 4)] public decimal PaidAmount { get; set; }
    public bool ShowToStaff { get; set; } = true;
    /// <summary>The owner's own words on it: "Second floor", "Meter 2".</summary>
    [MaxLength(500)] public string? Note { get; set; }
}
