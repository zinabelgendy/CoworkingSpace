using System.Threading.RateLimiting;
using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Features.Visitors.Account;
using Microsoft.AspNetCore.RateLimiting;

namespace CoWorkingSpace.Api.Features.Visitors;

/// <summary>
/// How often the visitor app can ask, with the same buckets as
/// <see cref="RateLimits"/>. Each phone has its own. An address is shared by
/// everyone in a workspace, and by many people of one mobile company, so it
/// gets much more: that one is only there to stop a flood.
/// </summary>
public static class VisitorLimits
{
    /// <summary>A phone that opens the app for the first time: 60 at once for an address, then one every 20 seconds.</summary>
    public const string Start = "visitor-start";

    /// <summary>Searching and suggestions while typing: 30 at once, then 2 a second.</summary>
    public const string Search = "visitor-search";

    /// <summary>Sending a code, which costs money: 20 at once for an address, then one every 3 minutes. Each number has its own limits too.</summary>
    public const string SendCode = "visitor-send-code";

    /// <summary>Entering a code: 20 at once, then one every 10 seconds.</summary>
    public const string EnterCode = "visitor-enter-code";

    /// <summary>Holding a place, which keeps others out: 10 at once, then one every 6 minutes.</summary>
    public const string Hold = "visitor-hold";

    /// <summary>Booking a free visit: 10 at once for an address, then one every 6 minutes.</summary>
    public const string Tour = "visitor-tour";

    public static bool Covers(HttpContext http) => http.Request.Path.StartsWithSegments("/api/visitor");

    /// <summary>Everything one phone asks: 120 at once, then 5 a second.</summary>
    public static PartitionedRateLimiter<HttpContext> PerPhone() => Global(http =>
        PhoneOf(http) is { } phone
            ? RateLimits.Bucket(phone, burst: 120, refill: 5, every: TimeSpan.FromSeconds(1))
            : RateLimitPartition.GetNoLimiter("no phone"));

    /// <summary>Everything from one address: 600 at once, then 50 a second.</summary>
    public static PartitionedRateLimiter<HttpContext> PerAddress() => Global(http =>
        RateLimits.Bucket(AddressOf(http), burst: 600, refill: 50, every: TimeSpan.FromSeconds(1)));

    public static void AddPolicies(RateLimiterOptions o)
    {
        o.AddPolicy(Start, http => RateLimits.Bucket(AddressOf(http), burst: 60, refill: 1, every: TimeSpan.FromSeconds(20)));
        o.AddPolicy(Search, http => RateLimits.Bucket(PhoneOrAddress(http), burst: 30, refill: 2, every: TimeSpan.FromSeconds(1)));
        o.AddPolicy(SendCode, http => RateLimits.Bucket(AddressOf(http), burst: 20, refill: 1, every: TimeSpan.FromMinutes(3)));
        o.AddPolicy(EnterCode, http => RateLimits.Bucket(PhoneOrAddress(http), burst: 20, refill: 1, every: TimeSpan.FromSeconds(10)));
        o.AddPolicy(Hold, http => RateLimits.Bucket(PhoneOrAddress(http), burst: 10, refill: 1, every: TimeSpan.FromMinutes(6)));
        o.AddPolicy(Tour, http => RateLimits.Bucket(AddressOf(http), burst: 10, refill: 1, every: TimeSpan.FromMinutes(6)));
    }

    static PartitionedRateLimiter<HttpContext> Global(Func<HttpContext, RateLimitPartition<string>> bucket) =>
        PartitionedRateLimiter.Create<HttpContext, string>(http =>
            Covers(http) ? bucket(http) : RateLimitPartition.GetNoLimiter("not a visitor"));

    static string? PhoneOf(HttpContext http) =>
        VisitorAuth.TokenOf(http.Request) is { } token ? VisitorSessions.CountingKey(token) : null;

    static string AddressOf(HttpContext http) => $"visitor-ip:{RateLimits.ClientIp(http)}";

    static string PhoneOrAddress(HttpContext http) => PhoneOf(http) ?? AddressOf(http);
}
