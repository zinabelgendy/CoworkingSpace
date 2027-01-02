using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CoWorkingSpace.Api.Features.Services;

/// <summary>
/// Logins kept on the server. The browser gets the login token in an
/// HttpOnly cookie (page scripts cannot read it). Each token names its
/// session, and a request is only accepted while that session is active,
/// so logout and password reset really end it.
/// </summary>
public class AuthSessions(AppDbContext db, IMemoryCache cache, TimeProvider time, TokenService tokens, IConfiguration config)
{
    public const string CookieName = "gridos_session";
    public const string SessionClaim = "gridos_sid";

    /// <summary>Set on requests whose login came from the cookie (see the CSRF check).</summary>
    public const string CookieAuthItem = "gridos-cookie-auth";

    /// <summary>Header the app (and Swagger) sends; a page on another site cannot.</summary>
    public const string CsrfHeader = "X-Requested-With";
    public const string CsrfValue = "GridOS";

    static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(1);

    public async Task<(string Token, DateTimeOffset ExpiresAt)> StartAsync(
        ApplicationUser user, IList<string> roles, string? deviceId, string? userAgent)
    {
        var now = time.GetUtcNow();
        // The admin sees every workspace: a forgotten login ends sooner.
        var expires = now.AddHours(roles.Contains(AdminAccount.Role)
            ? config.GetValue("Admin:SessionHours", 4)
            : config.GetValue("Jwt:ExpiryHours", 12));

        // Old sessions of this owner are no longer needed.
        await db.UserSessions.Where(s => s.UserId == user.Id && (s.ExpiresAt < now || s.RevokedAt != null))
            .ExecuteDeleteAsync();

        var session = new UserSession
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            DeviceId = deviceId,
            UserAgent = userAgent is { Length: > 256 } ? userAgent[..256] : userAgent,
            CreatedAt = now,
            ExpiresAt = expires,
        };
        db.UserSessions.Add(session);
        await db.SaveChangesAsync();
        return (tokens.Create(user, roles, session.Id, expires), expires);
    }

    /// <summary>
    /// Makes this login a front desk computer's, or renews it: 30 days from
    /// now. Null when the login has ended meanwhile: an ended one never
    /// comes back.
    /// </summary>
    public async Task<(string Token, DateTimeOffset ExpiresAt)?> KeepFrontDeskAsync(
        ApplicationUser user, IList<string> roles, Guid sessionId, int workspaceId, string? deviceId)
    {
        var now = time.GetUtcNow();
        var expires = now.AddDays(config.GetValue("Auth:FrontDeskDays", 30));
        var kept = await db.UserSessions
            .Where(s => s.Id == sessionId && s.UserId == user.Id && s.RevokedAt == null && s.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.ExpiresAt, expires)
                .SetProperty(x => x.FrontDeskSeenAt, now)
                .SetProperty(x => x.FrontDeskWorkspaceId, workspaceId));
        if (kept == 0) return null;

        // The same browser logged in again: its login from before is not
        // another computer.
        if (deviceId is not null)
        {
            var before = await FrontDesks(user.Id)
                .Where(s => s.DeviceId == deviceId && s.Id != sessionId).Select(s => s.Id).ToListAsync();
            foreach (var id in before) await RevokeAsync(id);
        }
        return (tokens.Create(user, roles, sessionId, expires), expires);
    }

    /// <summary>
    /// The owner made this computer just theirs: its login ends as a new one
    /// would, never later than it already did. Null when it isn't a front
    /// desk (any more), so asking twice changes nothing.
    /// </summary>
    public async Task<(string Token, DateTimeOffset ExpiresAt)?> StopFrontDeskAsync(
        ApplicationUser user, IList<string> roles, Guid sessionId)
    {
        var ends = await FrontDesks(user.Id).Where(s => s.Id == sessionId)
            .Select(s => (DateTimeOffset?)s.ExpiresAt).FirstOrDefaultAsync();
        if (ends is not { } before) return null;
        var expires = time.GetUtcNow().AddHours(config.GetValue("Jwt:ExpiryHours", 12));
        if (before < expires) expires = before;
        await db.UserSessions.Where(s => s.Id == sessionId && s.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.ExpiresAt, expires)
                .SetProperty(x => x.FrontDeskSeenAt, (DateTimeOffset?)null)
                .SetProperty(x => x.FrontDeskWorkspaceId, (int?)null));
        return (tokens.Create(user, roles, sessionId, expires), expires);
    }

    /// <summary>The owner's front desk computers that are signed in.</summary>
    public IQueryable<UserSession> FrontDesks(string userId)
    {
        var now = time.GetUtcNow();
        return db.UserSessions.AsNoTracking().Where(s =>
            s.UserId == userId && s.FrontDeskSeenAt != null && s.RevokedAt == null && s.ExpiresAt > now);
    }

    public async Task<bool> IsActiveAsync(Guid sessionId)
    {
        var key = Key(sessionId);
        if (cache.TryGetValue(key, out bool active)) return active;
        var now = time.GetUtcNow();
        active = await db.UserSessions.AsNoTracking()
            .AnyAsync(s => s.Id == sessionId && s.RevokedAt == null && s.ExpiresAt > now);
        cache.Set(key, active, CacheFor);
        return active;
    }

    public async Task RevokeAsync(Guid sessionId)
    {
        await db.UserSessions.Where(s => s.Id == sessionId && s.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, time.GetUtcNow()));
        cache.Remove(Key(sessionId));
    }

    /// <summary>Logs the owner out on every device.</summary>
    public async Task RevokeAllAsync(string userId)
    {
        var ids = await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAt == null)
            .Select(s => s.Id).ToListAsync();
        await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, time.GetUtcNow()));
        foreach (var id in ids) cache.Remove(Key(id));
    }

    public void WriteCookie(HttpContext http, string token, DateTimeOffset expires) =>
        http.Response.Cookies.Append(CookieName, token, Options(http, expires));

    public void DeleteCookie(HttpContext http) =>
        http.Response.Cookies.Delete(CookieName, Options(http, null));

    CookieOptions Options(HttpContext http, DateTimeOffset? expires) => new()
    {
        HttpOnly = true,                 // page scripts cannot read it
        SameSite = SameSiteMode.Strict,  // never sent by other sites' pages
        Secure = config.GetValue<bool?>("Auth:SecureCookie") ?? http.Request.IsHttps,
        Path = "/api",
        Expires = expires,
        IsEssential = true,
    };

    static string Key(Guid id) => $"session:{id}";
}
