using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CoWorkingSpace.Api.Features.Visitors.Account;

/// <summary>
/// Phones with the visitor app. Each gets a long random token the first time
/// it opens, and sends it with every request. The token says nothing by
/// itself, and the database keeps only its hash, so a copy of the database
/// can't sign in as anyone.
/// </summary>
public class VisitorSessions(AppDbContext db, IMemoryCache cache, TimeProvider time)
{
    const string Prefix = "fsv_";
    const int SecretBytes = 32;
    static readonly int TokenLength = Prefix.Length + Base64Url.GetEncodedLength(SecretBytes);

    /// <summary>A phone that isn't used for this long starts again as a guest.</summary>
    static readonly TimeSpan Lasts = TimeSpan.FromDays(180);
    static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(1);

    public async Task<string> StartAsync(CancellationToken ct)
    {
        await ForgetOldAsync(ct);
        var token = Prefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SecretBytes));
        var now = time.GetUtcNow();
        db.VisitorSessions.Add(new()
        {
            Id = Guid.NewGuid(), TokenHash = HashOf(token), CreatedAt = now, LastSeenAt = now, ExpiresAt = now + Lasts,
        });
        await db.SaveChangesAsync(ct);
        return token;
    }

    public async Task<VisitorIdentity?> FindAsync(string token, CancellationToken ct)
    {
        if (!LooksRight(token)) return null;
        var hash = HashOf(token);
        if (cache.TryGetValue(KeyOf(hash), out VisitorIdentity? known)) return known;

        var now = time.GetUtcNow();
        var session = await db.VisitorSessions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TokenHash == hash && s.ExpiresAt > now, ct);
        if (session is null) return null;
        // Once a day is enough to know the phone is still used.
        if (now - session.LastSeenAt > TimeSpan.FromDays(1))
            await db.VisitorSessions.Where(s => s.Id == session.Id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.LastSeenAt, now).SetProperty(x => x.ExpiresAt, now + Lasts), ct);
        return cache.Set(KeyOf(hash), new VisitorIdentity(session.Id, session.VisitorId), CacheFor);
    }

    /// <summary>Puts a visitor on a phone, or with null makes it a guest's again.</summary>
    public async Task SetVisitorAsync(Guid sessionId, Guid? visitorId, CancellationToken ct)
    {
        await db.VisitorSessions.Where(s => s.Id == sessionId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.VisitorId, visitorId), ct);
        await ForgetAsync(s => s.Id == sessionId, ct);
    }

    /// <summary>Signs a visitor out on every phone.</summary>
    public async Task SignOutEverywhereAsync(Guid visitorId, CancellationToken ct)
    {
        var phones = await db.VisitorSessions.Where(s => s.VisitorId == visitorId).Select(s => s.Id).ToListAsync(ct);
        foreach (var id in phones) await SetVisitorAsync(id, null, ct);
    }

    /// <summary>Something short that is the same for every request of one phone, for counting them.</summary>
    public static string? CountingKey(string token) => LooksRight(token) ? Convert.ToHexString(HashOf(token)) : null;

    static bool LooksRight(string token) =>
        token.Length == TokenLength && token.StartsWith(Prefix, StringComparison.Ordinal);

    // The token is random and long, so a plain hash can't be guessed back.
    static byte[] HashOf(string token) => SHA256.HashData(Encoding.ASCII.GetBytes(token));

    static string KeyOf(byte[] hash) => $"visitor-session:{Convert.ToHexString(hash)}";

    async Task ForgetAsync(System.Linq.Expressions.Expression<Func<VisitorSession, bool>> which, CancellationToken ct)
    {
        foreach (var hash in await db.VisitorSessions.Where(which).Select(s => s.TokenHash).ToListAsync(ct))
            cache.Remove(KeyOf(hash));
    }

    /// <summary>Removes phones that weren't used for months, with the places saved on them.</summary>
    async Task ForgetOldAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var old = await db.VisitorSessions.Where(s => s.ExpiresAt < now).OrderBy(s => s.ExpiresAt)
            .Select(s => s.Id).Take(50).ToListAsync(ct);
        if (old.Count == 0) return;
        await db.SavedWorkspaces.Where(s => s.SessionId != null && old.Contains(s.SessionId.Value)).ExecuteDeleteAsync(ct);
        await db.VisitorSessions.Where(s => old.Contains(s.Id)).ExecuteDeleteAsync(ct);
    }
}
