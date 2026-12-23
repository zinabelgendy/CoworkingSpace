namespace CoWorkingSpace.Api.Features.Dto
{
    public record RegisterRequest(string Email, string Password);
    public record LoginRequest(string Email, string Password);
    public record EmailRequest(string Email);
    public record ResetPasswordRequest(string Email, string Token, string NewPassword);
    public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
    public record GoogleLoginRequest(string IdToken);
    public record ConfirmEmailRequest(string UserId, string Token);

    /// <summary>
    /// SignedIn: the link confirmed the email just now and started a login
    /// (cookie set), so the app continues straight to workspace setup. An
    /// email confirmed before is not signed in again by the same link.
    /// </summary>
    public record ConfirmEmailResponse(string Email, bool SignedIn, DateTimeOffset? ExpiresAt, string? UserId = null);

    /// <summary>
    /// Login result. The login itself is only the HttpOnly cookie set with
    /// this answer: the token is never in the body, where a script injected
    /// into the page could read it and use it from anywhere as a Bearer header.
    /// IsAdmin: open the admin page (the server checks every request anyway).
    /// UserId: the account's own id, so the app's analytics can tell one owner
    /// from another without their email; null for the admin.
    /// </summary>
    public record AuthResponse(string Email, DateTimeOffset ExpiresAt, bool IsAdmin, string? UserId = null);

    /// <summary>
    /// Google sign-in result (the cookie only, like <see cref="AuthResponse"/>).
    /// IsNewAccount: the account was created by this sign-in (go to workspace setup).
    /// </summary>
    public record GoogleAuthResponse(string Email, DateTimeOffset ExpiresAt, bool IsNewAccount, string? UserId = null);

    public record MeResponse(string Email, IEnumerable<string> Roles, DateTimeOffset? ExpiresAt, string? UserId = null);
}
