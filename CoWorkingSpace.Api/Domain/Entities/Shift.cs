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

    /// <summary>
    /// Closed by the app at the workspace's closing time because nobody
    /// answered "Still here?": its end is a guess, and its drawer wasn't counted.
    /// </summary>
    public bool AutoClosed { get; set; }

    /// <summary>The closing time staff answered "Still working" for; the shift goes on past it.</summary>
    public DateTimeOffset? KeptOpenPast { get; set; }
}
