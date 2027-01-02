using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>What doesn't count as taken: a booking that is being moved, and the holds of the phone that asks.</summary>
public sealed record NotCounted(Guid? SessionId = null, IReadOnlyCollection<string>? BookingIds = null)
{
    public static readonly NotCounted Nothing = new();
}

/// <summary>
/// Who has which space, and when, straight from the front desk: its bookings,
/// the people inside now, and holds in the app. Read each time, so a walk-in
/// at the desk shows as taken right away (rule 18.5).
/// </summary>
/// <remarks>
/// When a booking takes a space is decided exactly as the workspace app does
/// (space_availability.dart, space_use.dart). Change both together.
/// </remarks>
public class Occupancy(AppDbContext db, LongTermBookings longTerm, TimeProvider time)
{
    /// <summary>
    /// No visit and no one-time booking lasts longer: they are for one day.
    /// Years of older ones are then never read. Someone who was never checked
    /// out stops counting after this.
    /// </summary>
    static readonly TimeSpan Longest = TimeSpan.FromDays(31);

    public async Task<BusyCalendar> LoadAsync(
        IReadOnlyCollection<ListedPlace> places, IEnumerable<DateOnly> days, NotCounted notCounted, CancellationToken ct)
    {
        var calendar = new BusyCalendar(places);
        if (places.Count == 0) return calendar;
        var ids = places.Select(place => place.WorkspaceId).ToList();

        // A day's hours can run past midnight, and so can yesterday's.
        var around = days.SelectMany(day => new[] { day.AddDays(-1), day, day.AddDays(1) }).Distinct().Order().ToList();
        if (around.Count == 0) return calendar;

        await AddOneTimeAsync(calendar, ids, around, notCounted, ct);
        await AddLongTermAsync(calendar, ids, around, ct);
        await AddInsideNowAsync(calendar, places, ids, ct);
        await AddHoldsAsync(calendar, ids, notCounted, ct);
        return calendar;
    }

    async Task AddOneTimeAsync(
        BusyCalendar calendar, List<int> ids, List<DateOnly> days, NotCounted notCounted, CancellationToken ct)
    {
        var except = notCounted.BookingIds ?? [];
        var seen = new HashSet<(int, string)>();
        foreach (var (first, last) in Runs(days))
        {
            var from = CairoTime.ToInstant(first.Midnight());
            var to = CairoTime.ToInstant(last.AddDays(1).Midnight());
            var recent = from - Longest;
            var bookings = await db.Bookings.AsNoTracking()
                .Where(b => ids.Contains(b.WorkspaceId) && b.Kind == BookingKind.OneTime && b.SpaceType != null
                    && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Reserved)
                    && b.StartsAt > recent && b.StartsAt < to && b.EndsAt > from)
                .Select(b => new { b.WorkspaceId, b.Id, b.SpaceType, b.SpaceName, b.StartsAt, b.EndsAt, b.People })
                .ToListAsync(ct);
            foreach (var b in bookings)
                if (!except.Contains(b.Id) && seen.Add((b.WorkspaceId, b.Id)))
                    calendar.Add(b.WorkspaceId, b.SpaceType!.Value, b.SpaceName,
                        new(CairoTime.FromInstant(b.StartsAt), CairoTime.FromInstant(b.EndsAt)), b.People);
        }
    }

    /// <summary>Rented by the month, or repeating.</summary>
    async Task AddLongTermAsync(BusyCalendar calendar, List<int> ids, List<DateOnly> days, CancellationToken ct)
    {
        foreach (var one in await longTerm.OfAsync(ids, ct))
        {
            if (one.Repeats.IsRental) calendar.AddRental(one);
            foreach (var day in days)
                if (one.Repeats.On(day) is { } session)
                    calendar.Add(one.WorkspaceId, one.Type, session.Space, session.Time, one.Repeats.IsRental ? 1 : one.People);
        }
    }

    /// <summary>Someone inside has their place until their time ends, or until they leave if that is later.</summary>
    async Task AddInsideNowAsync(
        BusyCalendar calendar, IReadOnlyCollection<ListedPlace> places, List<int> ids, CancellationToken ct)
    {
        var instant = time.GetUtcNow();
        var recent = instant - Longest;
        var now = CairoTime.FromInstant(instant);
        var hours = places.ToDictionary(place => place.WorkspaceId, place => place.Hours);
        var visits = await db.Visits.AsNoTracking()
            .Where(v => ids.Contains(v.WorkspaceId) && v.CheckedOutAt == null && v.SpaceType != null
                && v.CheckedInAt > recent && v.CheckedInAt <= instant)
            .Select(v => new { v.WorkspaceId, v.SpaceType, v.SpaceName, v.CheckedInAt, v.EndsAt, v.People, v.CustomerId })
            .ToListAsync(ct);
        foreach (var v in visits)
        {
            // Sitting at the desk they rent: that seat is counted already.
            if (v.SpaceType == SpaceType.SharedArea && calendar.RentsASeat(v.WorkspaceId, v.CustomerId, now)) continue;
            var from = CairoTime.FromInstant(v.CheckedInAt);
            // With no end agreed, nobody knows: theirs until closing.
            var until = v.EndsAt is { } end
                ? CairoTime.FromInstant(end)
                : hours[v.WorkspaceId].Around(now)?.End ?? now.Day().AddDays(1).Midnight();
            if (until <= now) until = now + VisitorRules.Slot;
            calendar.Add(v.WorkspaceId, v.SpaceType!.Value, v.SpaceName, new(from, until), v.People);
        }
    }

    async Task AddHoldsAsync(BusyCalendar calendar, List<int> ids, NotCounted notCounted, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var holds = await (
            from hold in db.Holds.AsNoTracking()
            join space in db.SpaceListings on hold.SpaceListingId equals space.Id
            from visit in hold.Times
            where ids.Contains(space.WorkspaceId) && hold.ExpiresAt > now && hold.SessionId != notCounted.SessionId
            select new { space.WorkspaceId, space.Type, visit.Units, visit.StartsAt, visit.EndsAt, hold.People })
            .ToListAsync(ct);
        foreach (var h in holds)
            foreach (var unit in h.Units)
                calendar.Add(h.WorkspaceId, h.Type, unit,
                    new(CairoTime.FromInstant(h.StartsAt), CairoTime.FromInstant(h.EndsAt)),
                    h.Units.Count > 1 ? 1 : h.People);
    }

    /// <summary>Days that follow each other, as one stretch: one query for each.</summary>
    static IEnumerable<(DateOnly First, DateOnly Last)> Runs(List<DateOnly> days)
    {
        var first = days[0];
        for (var i = 1; i <= days.Count; i++)
        {
            if (i < days.Count && days[i] == days[i - 1].AddDays(1)) continue;
            yield return (first, days[i - 1]);
            if (i < days.Count) first = days[i];
        }
    }
}

/// <summary>The busy times of every unit of some places.</summary>
public sealed class BusyCalendar
{
    readonly Dictionary<(int, SpaceType, string), List<BusyTime>> _busy = [];
    readonly Dictionary<(int, SpaceType, string), List<RepeatingBooking>> _rentals = [];
    readonly Dictionary<(int, string), List<RepeatingBooking>> _renters = [];
    /// <summary>The shared areas of each place: older rows don't say which one, and count for the first.</summary>
    readonly Dictionary<int, (HashSet<string> Names, string First)> _areas = [];

    public BusyCalendar(IEnumerable<ListedPlace> places)
    {
        foreach (var place in places)
        {
            if (place.SharedAreas.Count > 0)
                _areas[place.WorkspaceId] = ([.. place.SharedAreas.Select(Clean)], Clean(place.SharedAreas[0]));
        }
    }

    public void Add(int workspaceId, SpaceType type, string? name, TimeRange time, int seats)
    {
        if (time.Length <= TimeSpan.Zero) return;
        List(_busy, Key(workspaceId, type, name)).Add(new(time, Math.Max(1, seats)));
    }

    public void AddRental(LongTermBooking rental)
    {
        foreach (var key in rental.Repeats.Spaces.Select(space => Key(rental.WorkspaceId, rental.Type, space)).Distinct())
            List(_rentals, key).Add(rental.Repeats);
        if (rental.Type == SpaceType.SharedArea) List(_renters, (rental.WorkspaceId, rental.CustomerId)).Add(rental.Repeats);
    }

    public bool RentsASeat(int workspaceId, string? customerId, DateTime now) =>
        customerId is not null && _renters.TryGetValue((workspaceId, customerId), out var rentals)
        && rentals.Any(rental => rental.On(now.Day()) is { } session && session.Time.Contains(now));

    public IReadOnlyList<BusyTime> Of(int workspaceId, SpaceType type, SpaceUnit unit) =>
        _busy.GetValueOrDefault((workspaceId, type, Clean(unit.Name))) ?? [];

    /// <summary>
    /// The first day from <paramref name="today"/> that a room isn't rented by
    /// the month, following rentals that come right after each other.
    /// </summary>
    public DateOnly NotRentedFrom(int workspaceId, SpaceType type, SpaceUnit unit, DateOnly today)
    {
        var place = (workspaceId, type, Clean(unit.Name));
        var rentals = _rentals.GetValueOrDefault(place) ?? [];
        var day = today;
        while (rentals.Max(rental => rental.KeepsUntil(day, space => Key(workspaceId, type, space) == place)) is { } last)
            day = last.AddDays(1);
        return day;
    }

    (int, SpaceType, string) Key(int workspaceId, SpaceType type, string? name)
    {
        var clean = Clean(name);
        if (type == SpaceType.SharedArea && _areas.TryGetValue(workspaceId, out var areas) && !areas.Names.Contains(clean))
            clean = areas.First;
        return (workspaceId, type, clean);
    }

    static string Clean(string? name) => name?.Trim().ToLowerInvariant() ?? "";

    static List<T> List<TKey, T>(Dictionary<TKey, List<T>> lists, TKey key) where TKey : notnull =>
        lists.TryGetValue(key, out var list) ? list : lists[key] = [];
}
