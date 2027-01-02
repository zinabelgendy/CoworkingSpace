using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Account;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Places;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Bookings;

/// <summary>What happens to the money when days are cancelled: a full refund or none (rule 3.8). In piastres.</summary>
public sealed record CancelTerms(IReadOnlyList<BookedDay> Days, int Refund, int Paid)
{
    public bool IsInTime => Days.All(day => day.RefundUntil is not null);

    public static CancelTerms For(MyBooking booking, DateTime? day)
    {
        var days = booking.Days.Where(one => !one.IsOver && (day is null || one.Time.Start == day)).ToList();
        return new(days, days.Where(one => one.RefundUntil is not null).Sum(one => one.Row.Price), days.Sum(one => one.Row.Price));
    }
}

public abstract record CancelAnswer
{
    public sealed record Cancelled(MyBooking Booking, int Refund) : CancelAnswer;

    /// <summary>The deadline passed while the question was open. Nothing was cancelled: ask again (rule 4.2).</summary>
    public sealed record TermsChanged(CancelTerms Terms) : CancelAnswer;
}

/// <summary>A new time or number of people for one day of a booking (rule 5.1).</summary>
/// <param name="Day">The start of the day being changed.</param>
public sealed record ChangeRequest(DateTime Day, DateTime Start, int People);

/// <param name="IsSame">Nothing is different yet, so there is nothing to save (rule 5.6).</param>
/// <param name="IsInTime">False once the deadline passed (rule 5.9).</param>
public sealed record ChangeQuote(bool IsFree, bool IsSame, bool IsInTime);

public abstract record ChangeAnswer
{
    public sealed record Changed(MyBooking Booking) : ChangeAnswer;

    /// <summary>The new time is full. The old booking stays as it is (rule 5.7).</summary>
    public sealed record Taken : ChangeAnswer;

    public sealed record TooLate : ChangeAnswer;
}

/// <summary>The bookings of one visitor. Nobody can open someone else's, not even with its id.</summary>
public class MyBookings(AppDbContext db, ListedPlaces places, PlaceFinder finder, FrontDesk frontDesk, TimeProvider time)
{
    /// <summary>In their account, or booked as a guest on this phone (rule 14.6).</summary>
    public static IQueryable<AppBooking> Of(AppDbContext db, VisitorIdentity who) => db.AppBookings.Where(booking =>
        booking.SessionId == who.SessionId || (who.VisitorId != null && booking.VisitorId == who.VisitorId));

    /// <summary>The newest 200, soonest first.</summary>
    public async Task<IReadOnlyList<MyBooking>> ListAsync(VisitorIdentity who, CancellationToken ct) =>
        await ShowAsync(await Of(db, who).AsNoTracking().Include(booking => booking.Days)
            .OrderByDescending(booking => booking.BookedAt).Take(200).ToListAsync(ct), ct);

    public async Task<MyBooking?> FindAsync(VisitorIdentity who, string id, CancellationToken ct) =>
        (await ShowAsync(await Of(db, who).AsNoTracking().Include(booking => booking.Days)
            .Where(booking => booking.PublicId == id).ToListAsync(ct), ct)).FirstOrDefault();

    /// <summary>Cancels every day that is left, or only <paramref name="day"/>, if that still gives back what they agreed to.</summary>
    public async Task<CancelAnswer?> CancelAsync(
        VisitorIdentity who, string id, DateTime? day, int agreedRefund, bool agreedInTime, CancellationToken ct)
    {
        if (await WhereAsync(who, id, ct) is not { } where) return null;
        return await frontDesk.SaveAsync(where.WorkspaceId, changed => db.LockedAsync<CancelAnswer?>([DbLocks.Booking(id)], async () =>
        {
            if (await FindAsync(who, id, ct) is not { } booking) return null;
            // A second tap finds nothing left to cancel, so there is only
            // ever one refund (rule 4.12).
            var terms = CancelTerms.For(booking, day);
            if (terms.Days.Count > 0 && (terms.Refund < agreedRefund || (agreedInTime && !terms.IsInTime)))
                return new CancelAnswer.TermsChanged(terms);

            var now = time.GetUtcNow();
            foreach (var one in terms.Days)
            {
                changed.Bookings.Add(one.Row.BookingId);
                // Only if staff didn't check them in or cancel it meanwhile.
                var cancelled = await Desk(booking.Booking, one.Row)
                    .Where(b => b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Reserved)
                    .ExecuteUpdateAsync(b => b
                        .SetProperty(x => x.Status, BookingStatus.Cancelled).SetProperty(x => x.UpdatedAt, now), ct);
                if (cancelled > 0)
                    await db.Set<AppBookingDay>().Where(row => row.Id == one.Row.Id)
                        .ExecuteUpdateAsync(row => row.SetProperty(x => x.CancelledAt, now), ct);
            }
            return new CancelAnswer.Cancelled((await FindAsync(who, id, ct))!, terms.Refund);
        }, ct), ct);
    }

    /// <summary>What a change would mean. Only free visits can be booked, so there is no price yet.</summary>
    public async Task<ChangeQuote?> QuoteAsync(
        VisitorIdentity who, string id, ChangeRequest request, CancellationToken ct)
    {
        if (await FindAsync(who, id, ct) is not { } booking) return null;
        var day = DayAt(booking, request.Day);
        var isSame = day.Time.Start == request.Start && booking.Booking.People == request.People;
        return new(isSame || await IsFreeAsync(booking, day, request, ct), isSame, day.RefundUntil is not null);
    }

    public async Task<ChangeAnswer?> ChangeAsync(
        VisitorIdentity who, string id, ChangeRequest request, CancellationToken ct)
    {
        if (await WhereAsync(who, id, ct) is not { } where) return null;
        return await frontDesk.SaveAsync(where.WorkspaceId, changed => db.LockedAsync<ChangeAnswer?>(
            [DbLocks.Booking(id), DbLocks.Space(where.SpaceListingId)], async () =>
        {
            var booking = (await FindAsync(who, id, ct))!;
            var quote = (await QuoteAsync(who, id, request, ct))!;
            if (!quote.IsInTime) return new ChangeAnswer.TooLate();
            if (!quote.IsFree) return new ChangeAnswer.Taken();
            if (quote.IsSame) return new ChangeAnswer.Changed(booking);

            var day = DayAt(booking, request.Day).Row;
            var starts = CairoTime.ToInstant(request.Start);
            var ends = CairoTime.ToInstant(request.Start + VisitorRules.RoomTourLasts);
            var now = time.GetUtcNow();
            changed.Bookings.Add(day.BookingId);
            await Desk(booking.Booking, day).ExecuteUpdateAsync(b => b
                .SetProperty(x => x.StartsAt, starts.ToUniversalTime()).SetProperty(x => x.EndsAt, ends.ToUniversalTime())
                .SetProperty(x => x.People, request.People).SetProperty(x => x.UpdatedAt, now), ct);
            await db.Set<AppBookingDay>().Where(row => row.Id == day.Id).ExecuteUpdateAsync(row => row
                .SetProperty(x => x.StartsAt, starts).SetProperty(x => x.EndsAt, ends), ct);
            await db.AppBookings.Where(b => b.Id == booking.Booking.Id)
                .ExecuteUpdateAsync(b => b.SetProperty(x => x.People, request.People), ct);
            return new ChangeAnswer.Changed((await FindAsync(who, id, ct))!);
        }, ct), ct);
    }

    sealed record BookedAt(int WorkspaceId, int SpaceListingId);

    /// <summary>The workspace and the space of one of their bookings, to know whose turn and which lock to wait for.</summary>
    Task<BookedAt?> WhereAsync(VisitorIdentity who, string id, CancellationToken ct) =>
        Of(db, who).Where(b => b.PublicId == id)
            .Select(b => new BookedAt(b.WorkspaceId, b.SpaceListingId)).FirstOrDefaultAsync(ct);

    async Task<bool> IsFreeAsync(MyBooking booking, BookedDay day, ChangeRequest request, CancellationToken ct)
    {
        if (booking.SpaceId is null || await places.FindSpaceNowAsync(booking.SpaceId, ct) is not var (place, space)) return false;
        RoomTours.Check(space, request.Start, request.People, time.Now());
        var visit = RoomTours.TimeOf(request.Start);
        // Its own time doesn't count as taken.
        var calendar = await finder.CalendarAsync(
            [place], [request.Start.Day()], new(BookingIds: [day.Row.BookingId]), ct);
        return visit.Start > calendar.Now && calendar.IsFree(place, space, visit, request.People);
    }

    static BookedDay DayAt(MyBooking booking, DateTime start) =>
        booking.Days.FirstOrDefault(day => day.Time.Start == start)
        ?? throw new BadHttpRequestException("This booking has no visit at that time.", StatusCodes.Status409Conflict);

    IQueryable<Booking> Desk(AppBooking booking, AppBookingDay day) =>
        db.Bookings.Where(b => b.WorkspaceId == booking.WorkspaceId && b.Id == day.BookingId);

    /// <summary>Bookings as they are at the front desk now.</summary>
    public async Task<IReadOnlyList<MyBooking>> ShowAsync(IReadOnlyList<AppBooking> bookings, CancellationToken ct)
    {
        if (bookings.Count == 0) return [];
        var workspaces = bookings.Select(b => b.WorkspaceId).Distinct().ToList();
        var rows = bookings.SelectMany(b => b.Days).Select(day => day.BookingId).ToList();
        var spaces = bookings.Select(b => b.SpaceListingId).Distinct().ToList();

        var desk = await db.Bookings.AsNoTracking()
            .Where(b => workspaces.Contains(b.WorkspaceId) && rows.Contains(b.Id))
            .ToDictionaryAsync(b => (b.WorkspaceId, b.Id), ct);
        var listings = await db.Listings.AsNoTracking().Where(l => workspaces.Contains(l.WorkspaceId))
            .Select(l => new { l.WorkspaceId, l.PublicId, l.Phone }).ToDictionaryAsync(l => l.WorkspaceId, ct);
        var spaceIds = await db.SpaceListings.AsNoTracking().Where(s => spaces.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.PublicId, ct);

        var now = time.Now();
        return [.. bookings.Select(booking =>
        {
            var listing = listings.GetValueOrDefault(booking.WorkspaceId);
            return new MyBooking(
                booking,
                [.. booking.Days
                    .Select(day => BookedDay.Of(booking, day, desk.GetValueOrDefault((booking.WorkspaceId, day.BookingId)), now))
                    .OrderBy(day => day.Time.Start)],
                listing?.PublicId, listing?.Phone, spaceIds.GetValueOrDefault(booking.SpaceListingId));
        }).OrderBy(booking => booking.Days.Count > 0 ? booking.Days[0].Time.Start : DateTime.MaxValue)];
    }
}
