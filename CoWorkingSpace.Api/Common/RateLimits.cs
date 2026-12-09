using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace CoWorkingSpace.Api.Common;

/// Per-IP request limits for the auth endpoints.
public static class RateLimits
{
    /// Endpoints that send an email (register, resend, forgot password):
    /// 5 per 10 minutes, so nobody can flood an inbox.
    public const string AuthEmail = "auth-email";

    /// Login and reset password: 20 per minute.
    public const string AuthLogin = "auth-login";

    public static IServiceCollection AddAuthRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(AuthEmail, http => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(http),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10) }));
            o.AddPolicy(AuthLogin, http => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(http),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
            o.OnRejected = async (context, ct) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
                await context.HttpContext.Response.WriteAsync(
                    "Too many requests. Wait a few minutes and try again.", ct);
            };
        });

    static string ClientKey(HttpContext http) =>
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
