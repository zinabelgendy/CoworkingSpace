using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>A front-desk shift with its cash drawer count.</summary>
public class Shift : WorkspaceRecord
{
    [Required, MaxLength(120)] public required string PersonName { get; set; }
    public required DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    [Money, Precision(18, 4)] public decimal OpeningCash { get; set; }
    [Money, Precision(18, 4)] public decimal? ClosingCash { get; set; }
    [Money, Precision(18, 4)] public decimal? ExpectedCash { get; set; }
}
