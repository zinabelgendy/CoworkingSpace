using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Account;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Places;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Bookings;

/// <param name="Phone">Already cleaned: "01225550000".</param>
public sealed record RoomTourRequest(string SpaceId, DateTime Start, int People, string Name, string Phone);

public abstract record RoomTourAnswer
{
    public sealed record Booked(MyBooking Booking) : RoomTourAnswer;

    public sealed record Taken(TimeRange? Closest) : RoomTourAnswer;

    /// <summary>They have <see cref="VisitorRules.RoomToursAhead"/> free visits to come already.</summary>
    public sealed record TooMany : RoomTourAnswer;

    /// <summary>The workspace may need to call them, and nobody knows yet if this number is theirs.</summary>
    public sealed record NotConfirmed : RoomTourAnswer;
}

/// <summary>
/// Books a free visit to see a private room (rule 10.1). The front desk gets
/// it as a normal booking of a customer, so staff see it, move it, cancel it
/// and check them in like any other.
/// </summary>
public class RoomTours(
    AppDbContext db, ListedPlaces places, PlaceFinder finder, MyBookings bookings, VisitorAccounts accounts,
    FrontDesk frontDesk, TimeProvider time)
{
    const string Source = "Flatseat app";
    const string Note = "Free visit to see the room, booked in the Flatseat app.\nزيارة مجانية لمشاهدة الغرفة، محجوزة من تطبيق Flatseat.";

    public static TimeRange TimeOf(DateTime start) => new(start, start + VisitorRules.RoomTourLasts);

    /// <summary>What the app never asks for.</summary>
    public static void Check(ListedSpace space, DateTime start, int people, DateTime now)
    {
        if (!space.Kind.IsMonthly()) throw new BadHttpRequestException("Only a private room has free visits.");
        if (people < 1 || people > space.Capacity)
            throw new BadHttpRequestException($"This room is for 1 to {space.Capacity} people.");
        if (start.Day() > SpaceCalendar.LastDay(now))
            throw new BadHttpRequestException($"Book up to {VisitorRules.BookAheadMonths} months ahead.");
    }

    /// <summary>Null when the room doesn't exist (any more).</summary>
    public async Task<RoomTourAnswer?> BookAsync(VisitorIdentity who, RoomTourRequest request, CancellationToken ct)
    {
        if (await places.FindSpaceNowAsync(request.SpaceId, ct) is not var (place, space)) return null;
        Check(space, request.Start, request.People, time.Now());
        if (!await accounts.HasConfirmedAsync(who, request.Phone, ct)) return new RoomTourAnswer.NotConfirmed();

        return await frontDesk.SaveAsync(place.WorkspaceId, changed => db.LockedAsync(
            [DbLocks.Session(who.SessionId), DbLocks.Space(space.ListingId)],
            () => BookIfFreeAsync(who, place, space, request, changed, ct), ct), ct);
    }

    async Task<RoomTourAnswer> BookIfFreeAsync(
        VisitorIdentity who, ListedPlace place, ListedSpace space, RoomTourRequest request, DeskChanges changed, CancellationToken ct)
    {
        var visit = TimeOf(request.Start);
        var starts = CairoTime.ToInstant(visit.Start);
        // Asked again because the first answer got lost: the same booking.
        if (await FindSameAsync(who, space, starts, ct) is { } same) return new RoomTourAnswer.Booked(same);
        if (await CountAheadAsync(who, request.Phone, ct) >= VisitorRules.RoomToursAhead) return new RoomTourAnswer.TooMany();

        var calendar = await finder.CalendarAsync([place], [visit.Start.Day()], NotCounted.Nothing, ct);
        if (visit.Start <= calendar.Now || !calendar.IsFree(place, space, visit, request.People))
            return new RoomTourAnswer.Taken(calendar.ClosestFree(place, space, visit, request.People));

        var customer = await CustomerAsync(place.WorkspaceId, request, changed, ct);
        var ends = CairoTime.ToInstant(visit.End);
        var now = time.GetUtcNow();
        var desk = new Booking
        {
            Id = $"app-{RandomId.New()}", WorkspaceId = place.WorkspaceId, CustomerId = customer.Id, UpdatedAt = now,
            StartsAt = starts.ToUniversalTime(), EndsAt = ends.ToUniversalTime(), SessionChanges = [],
            SpaceType = space.Type, SpaceName = space.Units[0].Name, People = request.People,
            Notes = customer.Name == request.Name ? Note : $"{Note}\n{request.Name}",
        };
        var booking = new AppBooking
        {
            Id = Guid.NewGuid(), Kind = AppBookingKind.RoomTour,
            VisitorId = who.VisitorId, SessionId = who.VisitorId is null ? who.SessionId : null,
            WorkspaceId = place.WorkspaceId, SpaceListingId = space.ListingId,
            WorkspaceName = place.Name, SpaceName = space.Name, SpaceKind = space.Kind,
            People = request.People, ContactName = request.Name, ContactPhone = request.Phone, BookedAt = now,
            Days = [new() { BookingId = desk.Id, StartsAt = starts, EndsAt = ends }],
        };
        changed.Bookings.Add(desk.Id);
        db.Bookings.Add(desk);
        db.AppBookings.Add(booking);
        await db.SaveChangesAsync(ct);
        return new RoomTourAnswer.Booked((await bookings.ShowAsync([booking], ct))[0]);
    }

    async Task<MyBooking?> FindSameAsync(VisitorIdentity who, ListedSpace space, DateTimeOffset starts, CancellationToken ct)
    {
        var same = await MyBookings.Of(db, who).AsNoTracking().Include(b => b.Days)
            .Where(b => b.Kind == AppBookingKind.RoomTour && b.SpaceListingId == space.ListingId
                && b.Days.Any(day => day.StartsAt == starts && day.CancelledAt == null))
            .ToListAsync(ct);
        return (await bookings.ShowAsync(same, ct)).FirstOrDefault(b => b.Days.Any(day => !day.IsOver));
    }

    /// <summary>Their free visits to come, on this phone, in their account or with this number.</summary>
    Task<int> CountAheadAsync(VisitorIdentity who, string phone, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        return db.AppBookings.CountAsync(b => b.Kind == AppBookingKind.RoomTour
            && (b.SessionId == who.SessionId || (who.VisitorId != null && b.VisitorId == who.VisitorId) || b.ContactPhone == phone)
            && b.Days.Any(day => db.Bookings.Any(desk => desk.WorkspaceId == b.WorkspaceId && desk.Id == day.BookingId
                && desk.StartsAt > now && (desk.Status == BookingStatus.Confirmed || desk.Status == BookingStatus.Reserved))), ct);
    }

    /// <summary>The workspace's customer with this number, however staff typed it, or a new one.</summary>
    async Task<Customer> CustomerAsync(int workspaceId, RoomTourRequest request, DeskChanges changed, CancellationToken ct)
    {
        var digits = EgyptianMobile.LastDigits(request.Phone);
        var known = await db.Customers.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && c.Phone != null
                && c.Phone.Replace(" ", "").Replace("-", "").EndsWith(digits))
            .OrderBy(c => c.CreatedAt).FirstOrDefaultAsync(ct);
        if (known is not null) return known;
        var now = time.GetUtcNow();
        var added = new Customer
        {
            Id = $"app-{RandomId.New()}", WorkspaceId = workspaceId, UpdatedAt = now, CreatedAt = now,
            Name = request.Name, Phone = request.Phone, Source = Source,
        };
        changed.Customers.Add(added.Id);
        db.Customers.Add(added);
        return added;
    }
}
