using System.Security.Claims;
using System.Threading.RateLimiting;
using CoWorkingSpace.Api.Features.Visitors;
using Microsoft.AspNetCore.RateLimiting;

namespace CoWorkingSpace.Api.Common;

/// <summary>
/// Request limits, all token buckets: a client has a bucket of tokens, each
/// request takes one, and tokens come back at a steady pace. A short burst
/// (opening the app, sending changes saved while offline) goes straight
/// through; only a client that keeps going too fast is told to wait.
///
/// - Every request: per signed-in owner, else per IP address.
/// - The auth endpoints also have their own small bucket per IP address.
///
/// Needs authentication to run first (to know the owner), and the real
/// client address from the proxy (see Proxy:KnownNetworks).
/// </summary>
public static class RateLimits
{
    /// <summary>
    /// Endpoints that send an email (register, resend, forgot password):
    /// 5, then one more every 2 minutes, so nobody can flood an inbox.
    /// </summary>
    public const string AuthEmail = "auth-email";

    /// <summary>Login, Google, confirm and reset password: 10, then one more every 3 seconds.</summary>
    public const string AuthLogin = "auth-login";

    /// <summary>Connecting WhatsApp and asking for approval: 10, then one more every 30 seconds.</summary>
    public const string WhatsAppSetup = "whatsapp-setup";

    /// <summary>
    /// WhatsApp messages to customers (each can cost the owner money): 30,
    /// then one more every 5 seconds.
    /// </summary>
    public const string WhatsAppSend = "whatsapp-send";

    public static IServiceCollection AddAppRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            var owners = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                // The visitor app has its own (VisitorLimits).
                VisitorLimits.Covers(http) ? RateLimitPartition.GetNoLimiter("visitors")
                : http.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId
                    // One owner's devices together: 300 at once, 20 a second after that.
                    ? Bucket($"user:{userId}", burst: 300, refill: 20, every: TimeSpan.FromSeconds(1))
                    // Not signed in: 60 at once, 5 a second after that.
                    : Bucket($"ip:{ClientIp(http)}", burst: 60, refill: 5, every: TimeSpan.FromSeconds(1)));
            o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                owners, VisitorLimits.PerPhone(), VisitorLimits.PerAddress());
            VisitorLimits.AddPolicies(o);

            o.AddPolicy(AuthEmail, http =>
                Bucket(ClientIp(http), burst: 5, refill: 1, every: TimeSpan.FromMinutes(2)));
            o.AddPolicy(AuthLogin, http =>
                Bucket(ClientIp(http), burst: 10, refill: 1, every: TimeSpan.FromSeconds(3)));

            o.AddPolicy(WhatsAppSetup, http =>
                Bucket(UserOf(http), burst: 10, refill: 1, every: TimeSpan.FromSeconds(30)));
            o.AddPolicy(WhatsAppSend, http =>
                Bucket(UserOf(http), burst: 30, refill: 1, every: TimeSpan.FromSeconds(5)));

            o.OnRejected = async (context, ct) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
                await context.HttpContext.Response.WriteAsync(
                    "Too many requests. Wait a moment and try again.", ct);
            };
        });

    internal static RateLimitPartition<string> Bucket(string key, int burst, int refill, TimeSpan every) =>
        RateLimitPartition.GetTokenBucketLimiter(key, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = burst,
            TokensPerPeriod = refill,
            ReplenishmentPeriod = every,
            QueueLimit = 0, // answer 429 at once; the app waits and retries by itself
        });

    static string UserOf(HttpContext http) =>
        http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ClientIp(http);

    internal static string ClientIp(HttpContext http) =>
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
