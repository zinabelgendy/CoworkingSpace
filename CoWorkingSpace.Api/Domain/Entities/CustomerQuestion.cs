using System.ComponentModel.DataAnnotations;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>A question the front desk asks customers at check-in or check-out.</summary>
public class CustomerQuestion : WorkspaceRecord
{
    // Empty while the owner is still writing it (the app never asks a
    // question without text), so not [Required].
    [MaxLength(300)] public string Prompt { get; set; } = "";
    public QuestionType Type { get; set; } = QuestionType.MultipleChoice;
    [MaxItems(50)] public List<string> Options { get; set; } = [];
    public QuestionTiming Timing { get; set; } = QuestionTiming.CheckIn;
    public bool Required { get; set; }
    [Range(0, 10000)] public int Order { get; set; }
    public bool AllowsOther { get; set; }
    public bool EveryVisit { get; set; }
}

public class QuestionResponse : WorkspaceRecord
{
    [Required, MaxLength(64)] public required string QuestionId { get; set; }
    [Required, MaxLength(2000)] public required string Answer { get; set; }
    public required DateTimeOffset AnsweredAt { get; set; }
    [MaxLength(64)] public string? CustomerId { get; set; }
    [MaxLength(64)] public string? VisitId { get; set; }
}
