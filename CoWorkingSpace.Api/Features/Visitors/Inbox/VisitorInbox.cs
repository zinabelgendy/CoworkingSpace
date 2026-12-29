using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Visitors.Account;
using CoWorkingSpace.Api.Features.Visitors.Bookings;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Inbox;

/// <summary>A message with the booking it is about.</summary>
public sealed record InboxMessage(VisitorMessage Message, AppBooking Booking);

/// <summary>
/// Messages about their bookings (rule 15.3). They are written when someone
/// opens the Inbox, with the time they were due, so nothing has to run in the
/// background. Notifications on the phone come later.
/// </summary>
public class VisitorInbox(AppDbContext db, MyBookings bookings, TimeProvider time)
{
    static readonly TimeSpan DayBefore = TimeSpan.FromHours(24);
    static readonly TimeSpan SameDay = TimeSpan.FromHours(1);

    /// <summary>Newest first.</summary>
    public async Task<IReadOnlyList<InboxMessage>> ListAsync(VisitorIdentity who, CancellationToken ct)
    {
        var mine = await bookings.ListAsync(who, ct);
        if (mine.Count == 0) return [];
        var byId = mine.ToDictionary(one => one.Booking.Id, one => one.Booking);
        var ids = byId.Keys.ToList();
        IQueryable<VisitorMessage> theirs = db.VisitorMessages.AsNoTracking().Where(m => ids.Contains(m.AppBookingId));

        var known = (await theirs.Select(m => new { m.AppBookingId, m.Kind, m.StartsAt }).ToListAsync(ct))
            .Select(m => (m.AppBookingId, m.Kind, m.StartsAt)).ToHashSet();
        var due = mine.SelectMany(Due).Where(m => !known.Contains((m.AppBookingId, m.Kind, m.StartsAt))).ToList();
        if (due.Count > 0) await AddAsync(who, due, ct);

        return [.. (await theirs.OrderByDescending(m => m.SentAt).ToListAsync(ct))
            .Select(m => new InboxMessage(m, byId[m.AppBookingId]))];
    }

    /// <summary>False when it isn't theirs.</summary>
    public async Task<bool> MarkReadAsync(VisitorIdentity who, Guid id, CancellationToken ct)
    {
        var mine = db.VisitorMessages.Where(m => m.Id == id && MyBookings.Of(db, who).Any(b => b.Id == m.AppBookingId));
        await mine.Where(m => m.ReadAt == null)
            .ExecuteUpdateAsync(m => m.SetProperty(x => x.ReadAt, time.GetUtcNow()), ct);
        return await mine.AnyAsync(ct);
    }

    /// <summary>The messages whose time has come.</summary>
    IEnumerable<VisitorMessage> Due(MyBooking booking)
    {
        var now = time.Now();
        foreach (var day in booking.Days)
        {
            if (day.State == DayState.CancelledByWorkspace)
                yield return New(booking, VisitorMessageKind.WorkspaceCancelled, day.Time.Start, now);
            if (day.State != DayState.Upcoming) continue;

            // The day before, or an hour before when it was booked for the
            // same day (rules 15.1 and 15.2).
            var bookedAt = CairoTime.FromInstant(booking.Booking.BookedAt);
            var due = CairoTime.Before(day.Time.Start, bookedAt.Day() == day.Time.Start.Day() ? SameDay : DayBefore);
            if (due < bookedAt) due = bookedAt;
            if (now >= due) yield return New(booking, VisitorMessageKind.Reminder, day.Time.Start, due);
        }
    }

    static VisitorMessage New(MyBooking booking, VisitorMessageKind kind, DateTime start, DateTime sentAt) => new()
    {
        Id = Guid.NewGuid(), AppBookingId = booking.Booking.Id, Kind = kind,
        StartsAt = CairoTime.ToInstant(start), SentAt = CairoTime.ToInstant(sentAt),
    };

    /// <summary>Two phones of one visitor can open the Inbox at once: each message is still added once.</summary>
    Task<bool> AddAsync(VisitorIdentity who, List<VisitorMessage> due, CancellationToken ct) =>
        db.LockedAsync([DbLocks.Inbox(who.VisitorId ?? who.SessionId)], async () =>
        {
            foreach (var message in due)
                if (!await db.VisitorMessages.AnyAsync(m => m.AppBookingId == message.AppBookingId
                        && m.Kind == message.Kind && m.StartsAt == message.StartsAt, ct))
                    db.VisitorMessages.Add(message);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
}
