using System.Security.Claims;

namespace CoWorkingSpace.Api.Common;

/// <summary>
/// Keeps two workspaces apart in one browser. All its tabs share one login
/// cookie: when another owner logs in in a second tab, the first tab still
/// shows the first owner's workspace, and its changes would be saved into
/// the second one. The app says which account it is showing (X-GridOS-Account);
/// when that isn't the account of the login, nothing is read or written.
///
/// It only ever refuses: the workspace itself always comes from the login.
/// </summary>
public sealed class AccountGuard(RequestDelegate next)
{
    public const string Header = "X-GridOS-Account";

    public async Task InvokeAsync(HttpContext context)
    {
        var shown = context.Request.Headers[Header].ToString();
        var loggedIn = context.User.FindFirstValue(ClaimTypes.Email);
        if (shown.Length > 0 && loggedIn is not null &&
            !context.Request.Path.StartsWithSegments("/api/auth") &&
            !string.Equals(Uri.UnescapeDataString(shown).Trim(), loggedIn, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(
                "Another account logged in in this browser. Log in again to continue.");
            return;
        }
        await next(context);
    }
}
