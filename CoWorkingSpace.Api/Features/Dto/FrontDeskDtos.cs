namespace CoWorkingSpace.Api.Features.Dto;

/// <summary>A front desk computer that is signed in to the owner's account.</summary>
/// <param name="WorkspaceId">The place it shows.</param>
/// <param name="ThisOne">The computer asking.</param>
public record FrontDeskComputer(
    Guid Id, int? WorkspaceId, string? UserAgent, DateTimeOffset SignedInAt, DateTimeOffset LastSeenAt, bool ThisOne);
