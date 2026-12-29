using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace CoWorkingSpace.Api.Features.Visitors.Account;

/// <summary>
/// Reads "Authorization: Visitor fsv_…". A way in of its own: it never opens
/// anything of a workspace owner, and an owner's login never opens anything
/// here.
/// </summary>
public sealed class VisitorAuth(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    VisitorSessions sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Visitor";
    const string SessionClaim = "visitor_session";
    const string VisitorClaim = "visitor_id";

    /// <summary>The token of a request, or null when it has none.</summary>
    public static string? TokenOf(HttpRequest request) =>
        request.Headers.Authorization.ToString() is { } header
        && header.StartsWith(SchemeName + " ", StringComparison.OrdinalIgnoreCase)
            ? header[(SchemeName.Length + 1)..].Trim()
            : null;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (TokenOf(Request) is not { } token) return AuthenticateResult.NoResult();
        if (await sessions.FindAsync(token, Context.RequestAborted) is not { } who)
            return AuthenticateResult.Fail("This phone has to start again.");
        // Not the usual "name identifier" claim: that one means an owner here.
        List<Claim> claims = [new(SessionClaim, who.SessionId.ToString())];
        if (who.VisitorId is { } visitor) claims.Add(new(VisitorClaim, visitor.ToString()));
        return AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName));
    }

    public static VisitorIdentity IdentityOf(ClaimsPrincipal user) => new(
        Guid.Parse(user.FindFirstValue(SessionClaim)!),
        Guid.TryParse(user.FindFirstValue(VisitorClaim), out var visitor) ? visitor : null);
}
