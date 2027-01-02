using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

public sealed record LongTermBooking(
    int WorkspaceId, SpaceType Type, string CustomerId, int People, RepeatingBooking Repeats);

/// <summary>
/// The front desk's long-term bookings that aren't over. There are few, but
/// they are spread through years of other bookings, so finding them for every
/// place takes most of the time of a search. They change a few times a week:
/// a search may be a minute behind. One place, as when someone opens or books
/// it, is always read fresh.
/// </summary>
public class LongTermBookings(AppDbContext db, IMemoryCache cache, TimeProvider time)
{
    const string Key = "visitor-long-term";
    static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(1);

    sealed record Kept(HashSet<int> Workspaces, IReadOnlyList<LongTermBooking> Bookings);

    public async Task<IReadOnlyList<LongTermBooking>> OfAsync(List<int> workspaces, CancellationToken ct)
    {
        if (workspaces.Count == 1) return await ReadAsync(workspaces, ct);
        if (cache.TryGetValue(Key, out Kept? kept) && kept!.Workspaces.IsSupersetOf(workspaces)) return kept.Bookings;
        return cache.Set(Key, new Kept([.. workspaces], await ReadAsync(workspaces, ct)), KeepFor).Bookings;
    }

    async Task<IReadOnlyList<LongTermBooking>> ReadAsync(List<int> workspaces, CancellationToken ct)
    {
        var yesterday = time.GetUtcNow().AddDays(-2);
        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => workspaces.Contains(b.WorkspaceId) && b.Kind == BookingKind.LongTerm && b.SpaceType != null
                && b.SpaceType != SpaceType.VirtualOffice // nobody sits in it
                && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Reserved)
                && (b.Until == null || b.Until >= yesterday))
            .ToListAsync(ct);
        return [.. bookings.Select(b =>
            new LongTermBooking(b.WorkspaceId, b.SpaceType!.Value, b.CustomerId, b.People, new(b)))];
    }
}

/// <summary>A long-term booking on one of its days: when, and where.</summary>
/// <param name="Space">Null for an area that isn't named.</param>
public readonly record struct Session(TimeRange Time, string? Space);

/// <summary>A long-term booking, on the days it happens.</summary>
/// <remarks>
/// Decided exactly as the workspace app does (booking_sessions.dart). Change
/// both together.
/// </remarks>
public sealed class RepeatingBooking
{
    /// <summary>A pass or an hours package holds no place at a set time.</summary>
    static readonly string[] Flexible = ["pass", "hours"];
    /// <summary>A rental without an end is for 30 days.</summary>
    const int RentalDays = 30;

    readonly DateOnly _first;
    readonly DateOnly? _last;
    readonly TimeSpan _from;
    readonly TimeSpan _to;
    readonly HashSet<DateOnly> _skipped;
    readonly HashSet<DateOnly> _dates;
    readonly HashSet<DayOfWeek> _weekdays;
    readonly bool _isFlexible;
    readonly string? _space;
    readonly Dictionary<DateOnly, Moved> _movedDays;
    /// <summary>The oldest first.</summary>
    readonly List<Moved> _movedFrom;

    public RepeatingBooking(Booking booking)
    {
        var start = CairoTime.FromInstant(booking.StartsAt);
        var end = CairoTime.FromInstant(booking.EndsAt);
        _isFlexible = Flexible.Contains(booking.ChargedBy);
        // Older desk and office rentals don't say how they are charged.
        IsRental = booking.ChargedBy == "month" ||
            (booking.ChargedBy is null && booking.SpaceType is SpaceType.SharedArea or SpaceType.PrivateOffices);
        _first = start.Day();
        _last = booking.Until is { } until ? CairoTime.FromInstant(until).Day()
            : IsRental ? _first.AddDays(RentalDays - 1)
            : null;
        (_from, _to) = (start.TimeOfDay, end.TimeOfDay);
        _skipped = [.. booking.SkippedDays.Select(day => CairoTime.FromInstant(day).Day())];
        _dates = [.. booking.Dates.Select(day => CairoTime.FromInstant(day).Day())];
        // 7 is Sunday, which .NET counts as 0.
        _weekdays = [.. booking.Weekdays.Select(day => (DayOfWeek)(day % 7))];
        _space = booking.SpaceName;
        var moved = (booking.SessionChanges ?? []).ToLookup(change => change.AndUpcoming, change => new Moved(change));
        _movedDays = moved[false].DistinctBy(change => change.Day).ToDictionary(change => change.Day);
        _movedFrom = [.. moved[true].OrderBy(change => change.Day)];
    }

    /// <summary>What staff made of one of its days, or of all of them from that day on.</summary>
    sealed class Moved(SessionChange change)
    {
        readonly DateTime _start = CairoTime.FromInstant(change.StartsAt);
        readonly DateTime _end = CairoTime.FromInstant(change.EndsAt);

        public DateOnly Day => _start.Day();

        /// <summary>A place of the same kind; null is the one of the booking.</summary>
        public string? Space => change.SpaceName;

        public Session On(DateOnly day, string? usualSpace) =>
            new(new(day.Midnight() + (_start - Day.Midnight()), day.Midnight() + (_end - Day.Midnight())), Space ?? usualSpace);
    }

    /// <summary>Rented by the month: theirs every day, all day.</summary>
    public bool IsRental { get; }

    /// <summary>The last day of a rental.</summary>
    DateOnly Last => _last ?? _first;

    /// <summary>Every place it has on some day.</summary>
    public IEnumerable<string?> Spaces =>
        _movedDays.Values.Concat(_movedFrom).Select(change => change.Space ?? _space).Append(_space).Distinct();

    /// <summary>Its time and place on <paramref name="day"/>, or null when it doesn't happen then.</summary>
    public Session? On(DateOnly day)
    {
        if (!Happens(day)) return null;
        if (_movedDays.TryGetValue(day, out var moved)) return moved.On(day, _space);
        if (_movedFrom.LastOrDefault(change => change.Day <= day) is { } from) return from.On(day, _space);
        var midnight = day.Midnight();
        return IsRental
            ? new(new(midnight, midnight.AddDays(1)), _space)
            : new(new(midnight + _from, midnight + (_to > _from ? _to : _to + TimeSpan.FromDays(1))), _space);
    }

    /// <summary>
    /// The last day in a row, from <paramref name="day"/> on, that a rental
    /// keeps the place that <paramref name="isPlace"/> knows. Null when that one
    /// isn't theirs on <paramref name="day"/>. A day they skip ends nothing.
    /// </summary>
    public DateOnly? KeepsUntil(DateOnly day, Func<string?, bool> isPlace)
    {
        if (On(day) is not { } session || !isPlace(session.Space)) return null;
        if (_movedDays.Count + _movedFrom.Count == 0) return Last;
        var last = day;
        while (last < Last && (On(last.AddDays(1)) is not { } next || isPlace(next.Space))) last = last.AddDays(1);
        return last;
    }

    bool Happens(DateOnly day)
    {
        if (_isFlexible || day < _first || day > _last || _skipped.Contains(day)) return false;
        if (IsRental) return true;
        return _dates.Count > 0 ? _dates.Contains(day) : _weekdays.Count == 0 || _weekdays.Contains(day.DayOfWeek);
    }
}
