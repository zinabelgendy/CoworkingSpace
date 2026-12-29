using System.Security.Cryptography;
using System.Text;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Visitors.Bookings;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Account;

/// <summary>
/// Sends a sign-in code by SMS or WhatsApp. Which company is chosen later
/// (rule 14.3): write one class with this and register it in
/// <see cref="VisitorFeature"/>.
/// </summary>
public interface ICodeSender
{
    Task SendAsync(string phone, string code, CancellationToken ct);
}

public abstract record SendAnswer
{
    /// <param name="NextAt">When another one can be sent (rule 14.4).</param>
    public sealed record Sent(DateTimeOffset NextAt) : SendAnswer;

    /// <summary>Nothing was sent: this number got too many, or had too many wrong tries.</summary>
    public sealed record TooMany(DateTimeOffset Until) : SendAnswer;
}

public enum CodeResult { Right, Wrong, Blocked }

/// <param name="Until">When they can try again after <see cref="CodeResult.Blocked"/>.</param>
public sealed record CodeCheck(CodeResult Result, DateTimeOffset? Until = null);

/// <summary>
/// Makes and checks sign-in codes. A code is 6 digits, so guessing is what
/// has to be stopped: 5 wrong tries and the number waits 10 minutes, and a
/// new code doesn't give new tries (rule 14.5).
/// </summary>
public class LoginCodes(
    AppDbContext db, IEnumerable<ICodeSender> senders, VisitorOptions options, IConfiguration config,
    TimeProvider time, ILogger<LoginCodes> logger)
{
    static readonly TimeSpan WrongTriesCountFor = TimeSpan.FromHours(1);

    /// <param name="phone">Already cleaned.</param>
    public async Task<SendAnswer> SendAsync(string phone, CancellationToken ct)
    {
        var sender = senders.FirstOrDefault();
        if (sender is null && options.TestCode is null) throw NotNow("Signing in isn't ready yet.");

        var (answer, code) = await db.LockedAsync([DbLocks.Phone(phone)], async () => await MakeAsync(phone, ct), ct);
        // Outside the transaction: a slow message company must not keep the
        // database waiting. If it fails, they ask again after 30 seconds.
        if (code is not null && options.TestCode is null) await sender!.SendAsync(phone, code, ct);
        return answer;
    }

    async Task<(SendAnswer Answer, string? Code)> MakeAsync(string phone, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var today = await db.LoginCodes.AsNoTracking().Where(c => c.Phone == phone && c.SentAt > now.AddDays(-1))
            .OrderByDescending(c => c.SentAt).ToListAsync(ct);
        var last = today.FirstOrDefault();
        if (last?.BlockedUntil > now) return (new SendAnswer.TooMany(last.BlockedUntil.Value), null);
        // Every code costs money: the last one is still on its way.
        if (last?.SentAt + VisitorRules.SendCodeAgainAfter is { } next && next > now) return (new SendAnswer.Sent(next), null);

        var lastHour = today.Where(c => c.SentAt > now.AddHours(-1)).ToList();
        if (today.Count >= VisitorRules.CodesPerDay) return (new SendAnswer.TooMany(today[^1].SentAt.AddDays(1)), null);
        if (lastHour.Count >= VisitorRules.CodesPerHour) return (new SendAnswer.TooMany(lastHour[^1].SentAt.AddHours(1)), null);
        await CheckDayTotalAsync(now, ct);

        var code = options.TestCode ?? RandomNumberGenerator.GetString("0123456789", VisitorRules.CodeLength);
        db.LoginCodes.Add(new()
        {
            Id = Guid.NewGuid(), Phone = phone, CodeHash = HashOf(phone, code), SentAt = now,
            ExpiresAt = now + VisitorRules.CodeLasts,
            WrongTries = last is not null && last.SentAt > now - WrongTriesCountFor ? last.WrongTries : 0,
        });
        await db.SaveChangesAsync(ct);
        await db.LoginCodes.Where(c => c.SentAt < now.AddDays(-2)).Take(100).ExecuteDeleteAsync(ct);
        return (new SendAnswer.Sent(now + VisitorRules.SendCodeAgainAfter), code);
    }

    /// <summary>
    /// Checks a code and uses it up. Call it inside the lock of the number
    /// (<see cref="DbLocks.Phone"/>), so tries sent at once are still counted
    /// one by one.
    /// </summary>
    public async Task<CodeCheck> CheckAsync(string phone, string code, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var last = await db.LoginCodes.Where(c => c.Phone == phone).OrderByDescending(c => c.SentAt).FirstOrDefaultAsync(ct);
        if (last?.BlockedUntil > now) return new(CodeResult.Blocked, last.BlockedUntil);
        // Nothing to guess: no code, or it is used or over.
        if (last is null || last.UsedAt is not null || last.ExpiresAt <= now) return new(CodeResult.Wrong);

        if (CryptographicOperations.FixedTimeEquals(last.CodeHash, HashOf(phone, code)))
        {
            last.UsedAt = now;
            last.WrongTries = 0;
            await db.SaveChangesAsync(ct);
            return new(CodeResult.Right);
        }
        if (++last.WrongTries >= VisitorRules.WrongCodesAllowed)
        {
            last.WrongTries = 0;
            last.BlockedUntil = now + VisitorRules.WaitAfterWrongCodes;
            // The code that was being guessed is over too.
            last.ExpiresAt = now;
        }
        await db.SaveChangesAsync(ct);
        return last.BlockedUntil is null ? new(CodeResult.Wrong) : new(CodeResult.Blocked, last.BlockedUntil);
    }

    /// <summary>
    /// Stops the bill, whatever goes wrong: someone asking for codes for
    /// thousands of numbers can cost at most this much in a day.
    /// </summary>
    async Task CheckDayTotalAsync(DateTimeOffset now, CancellationToken ct)
    {
        var sent = await db.LoginCodes.CountAsync(c => c.SentAt > now.AddDays(-1), ct);
        if (sent >= options.CodesPerDay)
        {
            logger.LogError("No more sign-in codes today: {Sent} were sent (Visitors:CodesPerDay).", sent);
            throw NotNow("Too many people are signing in today. You can still book without an account.");
        }
        if (sent == options.CodesPerDay / 2)
            logger.LogWarning("Half of today's sign-in codes are sent: {Sent} of {Most}.", sent, options.CodesPerDay);
    }

    /// <summary>With the server's secret, or the 6 digits could be found from a copy of the table.</summary>
    byte[] HashOf(string phone, string code) => HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(config["Pin:Pepper"]!), Encoding.UTF8.GetBytes($"visitor-code:{phone}:{code}"));

    static BadHttpRequestException NotNow(string why) => new(why, StatusCodes.Status503ServiceUnavailable);
}
