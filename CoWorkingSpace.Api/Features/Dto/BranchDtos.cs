namespace CoWorkingSpace.Api.Features.Dto;

/// <summary>One of the owner's places, and how it is doing right now.</summary>
public record BranchSummary(
    int Id,
    string Name,
    string? City,
    string? Area,
    bool IsMain,
    bool IsBlocked,
    string Currency,
    int InsideNow,
    int VisitsToday,
    decimal MoneyInToday);
