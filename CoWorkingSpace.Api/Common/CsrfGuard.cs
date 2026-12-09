using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Mvc;

namespace CoWorkingSpace.Api.Common;

/// <summary>
/// Cookie logins are sent by the browser automatically, so a page on another
/// site could try to make the owner's browser change data (CSRF). Besides the
/// SameSite=Strict cookie, every change made with the cookie must carry
/// "X-Requested-With: GridOS": another site cannot add that header without
/// passing the CORS check, which only allows our own app.
/// </summary>
public sealed class CsrfGuard(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problems)
    {
        var method = context.Request.Method;
        var changesData = !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method));
        if (changesData &&
            context.Items.ContainsKey(AuthSessions.CookieAuthItem) &&
            context.Request.Headers[AuthSessions.CsrfHeader] != AuthSessions.CsrfValue)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await problems.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Request blocked",
                    Detail = $"Send the header {AuthSessions.CsrfHeader}: {AuthSessions.CsrfValue}.",
                },
            });
            return;
        }
        await next(context);
    }
}
