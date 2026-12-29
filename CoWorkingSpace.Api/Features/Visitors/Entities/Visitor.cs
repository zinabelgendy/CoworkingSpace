using System.ComponentModel.DataAnnotations;

namespace CoWorkingSpace.Api.Features.Visitors.Entities;

/// <summary>
/// Someone who signed in to the visitor app with their mobile number. Not an
/// <see cref="Domain.Entities.ApplicationUser"/>: those are workspace owners,
/// and the two never share a login.
/// </summary>
public class Visitor
{
    public Guid Id { get; set; }
    /// <summary>"01225550000"</summary>
    [MaxLength(11)] public string Phone { get; set; } = "";
    /// <summary>Null until they told us (rule 14.2).</summary>
    [MaxLength(120)] public string? Name { get; set; }
    /// <summary>Null until they were asked (rule 15.1).</summary>
    public bool? WantsReminders { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// A phone with the visitor app. It is a guest's until they enter a code;
/// booking works without one (rule 14.1).
/// </summary>
public class VisitorSession
{
    public Guid Id { get; set; }
    /// <summary>The token itself is only on the phone: a copy of this table opens nothing.</summary>
    [MaxLength(32)] public byte[] TokenHash { get; set; } = [];
    /// <summary>Null for a guest.</summary>
    public Guid? VisitorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>A sign-in code that was sent.</summary>
public class LoginCode
{
    public Guid Id { get; set; }
    [MaxLength(11)] public string Phone { get; set; } = "";
    [MaxLength(32)] public byte[] CodeHash { get; set; } = [];
    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    /// <summary>Counted for the number, so a new code doesn't give new guesses.</summary>
    public int WrongTries { get; set; }
    public DateTimeOffset? BlockedUntil { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>A saved workspace. Works without an account (rule 14.8), so it belongs to a visitor or to a phone.</summary>
public class SavedWorkspace
{
    public long Id { get; set; }
    public Guid? VisitorId { get; set; }
    public Guid? SessionId { get; set; }
    public int WorkspaceId { get; set; }
}
