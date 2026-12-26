namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// One login on one device. The login cookie carries its id, so logging
/// out (or resetting the password) ends it on the server too.
/// </summary>
public class UserSession
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = "";
    public string? DeviceId { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>
    /// The login of a front desk computer: it lasts longer and is renewed
    /// while the app is open there, as staff only have PINs. The last time
    /// it was renewed; null for every other login.
    /// </summary>
    public DateTimeOffset? FrontDeskSeenAt { get; set; }

    /// <summary>The place (main workspace or branch) that front desk shows.</summary>
    public int? FrontDeskWorkspaceId { get; set; }
}
