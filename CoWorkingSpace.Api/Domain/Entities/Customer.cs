using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

public class Customer : WorkspaceRecord
{
    [Required, MaxLength(120)] public required string Name { get; set; }
    [MaxLength(254), EmailAddress] public string? Email { get; set; }
    [MaxLength(32)] public string? Phone { get; set; }
    [MaxLength(2000)] public string? Notes { get; set; }
    [MaxLength(120)] public string? Profession { get; set; }
    [MaxLength(120)] public string? Area { get; set; }
    [MaxLength(120)] public string? Source { get; set; }
    [MaxLength(120)] public string? Plan { get; set; }
    /// <summary>Credit (positive) or what the customer still owes (negative).</summary>
    [Money, Precision(18, 4)] public decimal Balance { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    [MaxLength(120)] public string? CameWith { get; set; }
}
