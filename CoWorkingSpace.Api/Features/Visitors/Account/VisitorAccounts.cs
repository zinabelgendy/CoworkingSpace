using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Visitors.Bookings;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Account;

/// <summary>Signing in and out, and what is kept about a visitor.</summary>
public class VisitorAccounts(AppDbContext db, VisitorSessions sessions, LoginCodes codes, TimeProvider time)
{
    /// <summary>Null for a guest.</summary>
    public Task<Visitor?> FindAsync(VisitorIdentity who, CancellationToken ct) => who.VisitorId is null
        ? Task.FromResult<Visitor?>(null)
        : db.Visitors.AsNoTracking().FirstOrDefaultAsync(v => v.Id == who.VisitorId, ct);

    /// <summary>
    /// Whether the code sent to this number was entered on this phone, so a
    /// workspace that calls it reaches them. Nothing is booked without it.
    /// </summary>
    public async Task<bool> HasConfirmedAsync(VisitorIdentity who, string phone, CancellationToken ct) =>
        who.VisitorId is not null && await db.Visitors.AnyAsync(v => v.Id == who.VisitorId && v.Phone == phone, ct);

    /// <summary>
    /// Signs in with a code, which also confirms the number. What they saved
    /// on this phone comes along, and so do visits still to come that an
    /// account with this number left behind when it was deleted. The visitor
    /// is null when the code isn't right.
    /// </summary>
    public async Task<(CodeCheck Check, Visitor? Visitor)> SignInAsync(
        VisitorIdentity who, string phone, string code, CancellationToken ct)
    {
        var answer = await db.LockedAsync([DbLocks.Phone(phone)], async () =>
        {
            var check = await codes.CheckAsync(phone, code, ct);
            if (check.Result != CodeResult.Right) return (check, (Visitor?)null);

            var visitor = await db.Visitors.FirstOrDefaultAsync(v => v.Phone == phone, ct);
            if (visitor is null)
            {
                db.Visitors.Add(visitor = new() { Id = Guid.NewGuid(), Phone = phone, CreatedAt = time.GetUtcNow() });
                await db.SaveChangesAsync(ct);
            }
            // Someone else was signed in on this phone: their bookings go with them.
            await db.AppBookings.Where(b => b.SessionId == who.SessionId && b.VisitorId != null && b.VisitorId != visitor.Id)
                .ExecuteUpdateAsync(b => b.SetProperty(x => x.SessionId, (Guid?)null), ct);
            await db.AppBookings.Where(b => b.VisitorId == null && b.ContactPhone == phone)
                .ExecuteUpdateAsync(b => b.SetProperty(x => x.VisitorId, visitor.Id), ct);
            // Saved in both places: one of them is enough.
            await db.SavedWorkspaces.Where(s => s.SessionId == who.SessionId
                    && db.SavedWorkspaces.Any(other => other.VisitorId == visitor.Id && other.WorkspaceId == s.WorkspaceId))
                .ExecuteDeleteAsync(ct);
            await db.SavedWorkspaces.Where(s => s.SessionId == who.SessionId).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.VisitorId, visitor.Id).SetProperty(x => x.SessionId, (Guid?)null), ct);
            await db.VisitorSessions.Where(s => s.Id == who.SessionId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.VisitorId, visitor.Id), ct);
            return (check, visitor);
        }, ct);
        // Again after it is saved, so no request in between keeps the guest in memory.
        if (answer.Item2 is { } signedIn) await sessions.SetVisitorAsync(who.SessionId, signedIn.Id, ct);
        return answer;
    }

    /// <summary>
    /// Moves the account to another number, with a code sent to that one
    /// (rule 14.12). False when someone else has that number.
    /// </summary>
    public Task<(CodeCheck Check, bool IsFree)> ChangePhoneAsync(
        Guid visitorId, string phone, string code, CancellationToken ct) =>
        db.LockedAsync([DbLocks.Phone(phone)], async () =>
        {
            var check = await codes.CheckAsync(phone, code, ct);
            if (check.Result != CodeResult.Right) return (check, true);
            if (await db.Visitors.AnyAsync(v => v.Phone == phone && v.Id != visitorId, ct)) return (check, false);
            await db.Visitors.Where(v => v.Id == visitorId).ExecuteUpdateAsync(v => v.SetProperty(x => x.Phone, phone), ct);
            return (check, true);
        }, ct);

    /// <summary>Changes only what isn't null.</summary>
    public async Task<Visitor?> UpdateAsync(Guid visitorId, string? name, bool? wantsReminders, CancellationToken ct)
    {
        var visitor = await db.Visitors.FirstOrDefaultAsync(v => v.Id == visitorId, ct);
        if (visitor is null) return null;
        visitor.Name = name ?? visitor.Name;
        visitor.WantsReminders = wantsReminders ?? visitor.WantsReminders;
        await db.SaveChangesAsync(ct);
        return visitor;
    }

    /// <summary>The bookings stay in the account and come back after signing in (rule 14.15).</summary>
    public async Task SignOutAsync(VisitorIdentity who, CancellationToken ct)
    {
        if (who.VisitorId is null) return;
        await db.AppBookings.Where(b => b.SessionId == who.SessionId && b.VisitorId == who.VisitorId)
            .ExecuteUpdateAsync(b => b.SetProperty(x => x.SessionId, (Guid?)null), ct);
        await sessions.SetVisitorAsync(who.SessionId, null, ct);
    }

    /// <summary>
    /// Removes the visitor for good (rule 14.13). Visits still to come stay
    /// valid and stay on this phone; older ones lose the name and number. The
    /// workspace keeps its own customer, like anyone who walked in.
    /// </summary>
    public async Task DeleteAsync(VisitorIdentity who, CancellationToken ct)
    {
        if (await FindAsync(who, ct) is not { } visitor)
        {
            // A guest has no account: only the places saved on this phone.
            await db.SavedWorkspaces.Where(s => s.SessionId == who.SessionId).ExecuteDeleteAsync(ct);
            return;
        }
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var now = time.GetUtcNow();
            var theirs = db.AppBookings.Where(b => b.VisitorId == visitor.Id);
            await theirs.Where(b => b.Days.Any(day => day.EndsAt > now && day.CancelledAt == null)).ExecuteUpdateAsync(b => b
                .SetProperty(x => x.SessionId, who.SessionId).SetProperty(x => x.VisitorId, (Guid?)null), ct);
            await theirs.ExecuteUpdateAsync(b => b
                .SetProperty(x => x.SessionId, (Guid?)null).SetProperty(x => x.VisitorId, (Guid?)null)
                .SetProperty(x => x.ContactName, "").SetProperty(x => x.ContactPhone, ""), ct);
            await db.SavedWorkspaces.Where(s => s.VisitorId == visitor.Id).ExecuteDeleteAsync(ct);
            await db.LoginCodes.Where(c => c.Phone == visitor.Phone && c.UsedAt != null).ExecuteDeleteAsync(ct);
            await sessions.SignOutEverywhereAsync(visitor.Id, ct);
            await db.Visitors.Where(v => v.Id == visitor.Id).ExecuteDeleteAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await sessions.SetVisitorAsync(who.SessionId, null, ct);
    }
}
