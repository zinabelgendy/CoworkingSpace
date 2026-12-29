using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <param name="Space">Null for an area that isn't named.</param>
public sealed record LongTermBooking(
    int WorkspaceId, SpaceType Type, string? Space, string CustomerId, int People, RepeatingBooking Repeats);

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
            new LongTermBooking(b.WorkspaceId, b.SpaceType!.Value, b.SpaceName, b.CustomerId, b.People, new(b)))];
    }
}

/// <summary>A long-term booking, on the days it happens.</summary>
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
    }

    /// <summary>Rented by the month: theirs every day, all day.</summary>
    public bool IsRental { get; }

    /// <summary>The last day of a rental.</summary>
    public DateOnly Last => _last ?? _first;

    public bool Covers(DateOnly day) => day >= _first && (_last is null || day <= _last) && !_skipped.Contains(day);

    /// <summary>Its time on <paramref name="day"/>, or null when it doesn't happen then.</summary>
    public TimeRange? On(DateOnly day)
    {
        if (_isFlexible || !Covers(day)) return null;
        var midnight = day.Midnight();
        if (IsRental) return new(midnight, midnight.AddDays(1));
        if (_dates.Count > 0 ? !_dates.Contains(day) : _weekdays.Count > 0 && !_weekdays.Contains(day.DayOfWeek))
            return null;
        return new(midnight + _from, midnight + (_to > _from ? _to : _to + TimeSpan.FromDays(1)));
    }
}
