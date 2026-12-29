namespace CoWorkingSpace.Api.Features.Visitors.Account;

/// <summary>Who is asking: a phone with the app, and the visitor signed in on it.</summary>
/// <param name="VisitorId">Null for a guest.</param>
public sealed record VisitorIdentity(Guid SessionId, Guid? VisitorId);
