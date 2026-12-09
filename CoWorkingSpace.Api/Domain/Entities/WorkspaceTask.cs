using System.ComponentModel.DataAnnotations;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>A to-do for the team, one-off or repeating.</summary>
public class WorkspaceTask : WorkspaceRecord
{
    [Required, MaxLength(200)] public required string Title { get; set; }
    [MaxLength(2000)] public string? Description { get; set; }
    [MaxLength(64)] public string? AssignedToId { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public TaskRepeat Repeat { get; set; } = TaskRepeat.None;
    public DateTimeOffset? CompletedAt { get; set; }
    public bool IsRequired { get; set; }
    [MaxLength(120)] public string? CompletedBy { get; set; }
    [MaxLength(500)] public string? BlockedReason { get; set; }
    [MaxLength(120)] public string? BlockedBy { get; set; }
    public DateTimeOffset? BlockedAt { get; set; }
}
