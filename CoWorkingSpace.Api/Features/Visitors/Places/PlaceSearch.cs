using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>The price on a card, in piastres.</summary>
/// <param name="Unit">"From 50 EGP / hour"; null when it is the whole price of the time they chose.</param>
/// <param name="Days">How many days that whole price is for.</param>
public sealed record CardPrice(int Amount, PriceUnit? Unit, int? Days);

/// <summary>One workspace in the results, with the space that answers the search best.</summary>
public sealed record SearchHit(
    ListedPlace Place, ListedSpace Space, LiveStatus Status, CardPrice Price, double? Meters);

/// <summary>What to say instead of an empty page.</summary>
public abstract record SearchAdvice
{
    /// <summary>Nothing is free then, but this place is at <paramref name="Time"/> (rule 12.7).</summary>
    public sealed record FreeLater(SearchHit Hit, DateTime Time) : SearchAdvice;

    /// <summary>Without this filter there are <paramref name="Places"/> (rule 12.8).</summary>
    public sealed record RemoveFilter(FilterKind Filter, Amenity? Amenity, int Places) : SearchAdvice;
}

public sealed record SearchResults(
    IReadOnlyList<SearchHit> Hits, SearchAdvice? Advice = null, IReadOnlyList<SearchHit>? Others = null);

/// <summary>
/// Finds places and says whether they are available (section 12 of the
/// rules). No database here: it gets the places and their calendar.
/// </summary>
public sealed class PlaceSearch(IReadOnlyList<ListedPlace> places, SpaceCalendar calendar)
{
    public SearchResults Run(SearchQuery query)
    {
        var hits = HitsFor(query);
        var available = hits.Where(hit => hit.Status.IsAvailable).ToList();
        // Any time and by the month also show what is free later.
        var isEmpty = query.When is When.AnyTime or When.ByTheMonth ? hits.Count == 0 : available.Count == 0;
        if (isEmpty) return new([], Advice(query, hits), [.. Others(query).Take(VisitorRules.MostPlaces)]);

        // Full places stay, after the available ones. Now shows only what is
        // available (rule 12.6).
        var full = query.When is When.RightNow ? [] : hits.Where(hit => !hit.Status.IsAvailable);
        return new([.. available.Concat(full).Take(VisitorRules.MostPlaces)]);
    }

    /// <summary>The places that match, best first. Not yet split by available or not.</summary>
    List<SearchHit> HitsFor(SearchQuery query)
    {
        var hits = places.Where(place => (query.Area is null || place.IsNear(query.Area)) && Passes(place, query.Filters))
            .Select(place => BestHit(place, query)).OfType<SearchHit>();
        return [.. query.Sort switch
        {
            SortBy.LowestPrice => hits.OrderBy(hit => hit.Price.Amount),
            // No place has a rating yet, so Top rated is the nearest first too.
            _ => hits.OrderBy(hit => hit.Meters ?? 0),
        }];
    }

    static bool Passes(ListedPlace place, SearchFilters filters) =>
        // New places have no rating, so none reaches a lowest one (rule 11.9).
        filters.LowestRating is null
        && (!filters.OpenAllNight || place.Hours.IsAlwaysOpen)
        && (!filters.OpenOnFriday || place.Hours.IsAlwaysOpen || place.Hours.Days.ContainsKey(DayOfWeek.Friday))
        && filters.Amenities.All(place.Amenities.Contains);

    /// <summary>The space that answers the search best: available first, then cheapest.</summary>
    SearchHit? BestHit(ListedPlace place, SearchQuery query) =>
        place.Spaces.Where(space => CanAnswer(space, query))
            .Select(space => new SearchHit(
                place, space, StatusOf(place, space, query.When, query.People),
                PriceFor(place, space, query), query.From?.MetersTo(place.Location)))
            .OrderByDescending(hit => hit.Status.IsAvailable).ThenBy(hit => hit.Price.Amount)
            .FirstOrDefault();

    static bool CanAnswer(ListedSpace space, SearchQuery query)
    {
        var wantsMonthly = query.When is When.ByTheMonth;
        var isAsked = query.Kinds.Count == 0
            ? space.Kind.IsMonthly() == wantsMonthly
            : query.Kinds.Contains(space.Kind);
        var fitsWhen = query.When is When.AnyTime || space.Kind.IsMonthly() == wantsMonthly;
        return isAsked && fitsWhen && space.Capacity >= query.People && IsInPriceRange(space, query);
    }

    static bool IsInPriceRange(ListedSpace space, SearchQuery query)
    {
        if (query.Filters.Price is not var (from, to)) return true;
        var hourly = space.Price?.HourlyFor(space.Kind.IsRoom() ? query.People : 1);
        var price = query.Filters.Unit switch
        {
            PriceUnit.PerMonth => space.Monthly?.Price,
            PriceUnit.PerDay => hourly * VisitorRules.HoursInDay,
            _ => hourly,
        };
        return price is { } amount && amount >= from * 100L && amount <= to * 100L;
    }

    CardPrice PriceFor(ListedPlace place, ListedSpace space, SearchQuery query)
    {
        if (space.Monthly is { } monthly) return new(monthly.Price, PriceUnit.PerMonth, null);
        var price = space.Price!;
        var visits = VisitsOf(place, query.When);
        // For a seat, the price of one person.
        if (visits.Count == 0)
            return new(price.HourlyFor(space.Kind.IsRoom() ? query.People : 1), PriceUnit.PerHour, null);
        var free = visits.Where(visit => calendar.IsFree(place, space, visit, query.People)).ToList();
        var priced = free.Count > 0 ? free : visits;
        return new(priced.Sum(visit => price.ForVisit(visit.Length, query.People)), null, priced.Count);
    }

    /// <summary>The times they chose, at this place. Leaves out the days it is closed.</summary>
    static List<TimeRange> VisitsOf(ListedPlace place, When when)
    {
        if (when is not When.OnDays visit) return [];
        var times = new List<TimeRange>();
        foreach (var day in visit.Days)
            if (place.Hours.On(day) is { } hours)
            {
                var midnight = day.Midnight();
                var time = new TimeRange(
                    midnight.AddMinutes(visit.From), visit.To is { } to ? midnight.AddMinutes(to) : hours.End);
                if (time.Length > TimeSpan.Zero) times.Add(time);
            }
        return times;
    }

    /// <summary>Whether a space is available, in the words of the cards.</summary>
    public LiveStatus StatusOf(ListedPlace place, ListedSpace space, When when, int people)
    {
        if (space.Kind.IsMonthly())
        {
            var from = calendar.NotRentedFrom(place, space);
            return from <= calendar.Now.Day() ? new LiveStatus.Available(null, IsNow: true) : new LiveStatus.FreeFrom(from);
        }
        return when is When.OnDays visit ? StatusThen(place, space, visit, people) : StatusNow(place, space, people);
    }

    LiveStatus StatusNow(ListedPlace place, ListedSpace space, int people)
    {
        var now = calendar.Now;
        if (place.Hours.Around(now) is not { } hours) return new LiveStatus.OpensAt(place.Hours.NextOpening(now));
        var table = calendar.On(place, space, hours.Start.Day(), people)!;
        var slot = hours.Start + VisitorRules.Slot * Math.Floor((now - hours.Start) / VisitorRules.Slot);
        if (table.FreeSeats(new(slot, slot + VisitorRules.ShortestVisit)) is { } seats)
            return new LiveStatus.Available(space.Kind.IsRoom() ? null : seats, IsNow: true);
        if (table.FirstFreeStart() is { } next) return new LiveStatus.FreeAt(next);
        return table.Starts().Any() ? new LiveStatus.BookedAllDay() : StatusTooLate(place, space, people);
    }

    /// <summary>
    /// Too close to closing for even the shortest visit. That isn't booked:
    /// say when it is free next.
    /// </summary>
    LiveStatus StatusTooLate(ListedPlace place, ListedSpace space, int people)
    {
        // The calendar knows what is taken until tomorrow.
        var opening = place.Hours.NextOpening(calendar.Now);
        if (opening is not { } opens || opens.Day() > calendar.Now.Day().AddDays(1))
            return new LiveStatus.OpensAt(opening);
        return calendar.On(place, space, opens.Day(), people)?.FirstFreeStart() is { } next
            ? new LiveStatus.FreeAt(next)
            : new LiveStatus.BookedAllDay();
    }

    LiveStatus StatusThen(ListedPlace place, ListedSpace space, When.OnDays when, int people)
    {
        var free = VisitsOf(place, when).Where(visit => calendar.IsFree(place, space, visit, people)).ToList();
        if (when.Days.Count > 1)
        {
            var freeDays = free.Select(visit => visit.Start.AddMinutes(-when.From).Day()).ToHashSet();
            return new LiveStatus.AvailableOnDays(
                free.Count, when.Days.Count, [.. when.Days.Where(day => !freeDays.Contains(day))]);
        }
        var only = when.Days[0];
        if (place.Hours.On(only) is null) return new LiveStatus.OpensAt(place.Hours.NextOpening(only.Midnight()));
        if (free.Count == 0) return new LiveStatus.BookedAtThatTime();
        return new LiveStatus.Available(
            space.Kind.IsRoom() ? null : calendar.Around(place, space, free[0], people)!.FreeSeats(free[0]), IsNow: false);
    }

    /// <summary>Never an empty page: which filter to remove, or what is free next.</summary>
    SearchAdvice? Advice(SearchQuery query, List<SearchHit> full)
    {
        var best = query.Filters.Active()
            .Select(one => new SearchAdvice.RemoveFilter(one.Kind, one.Amenity, PlacesWith(query with { Filters = one.Without })))
            .Where(one => one.Places > 0).MaxBy(one => one.Places);
        if (best is not null) return best;

        return full.Select(hit => (Hit: hit, Time: NextFree(hit, query))).Where(one => one.Time is not null)
            .OrderBy(one => one.Time).Select(one => new SearchAdvice.FreeLater(one.Hit, one.Time!.Value)).FirstOrDefault();
    }

    int PlacesWith(SearchQuery query) => Math.Min(VisitorRules.MostPlaces,
        HitsFor(query).Count(hit => query.When is When.AnyTime or When.ByTheMonth || hit.Status.IsAvailable));

    DateTime? NextFree(SearchHit hit, SearchQuery query) => hit.Status switch
    {
        LiveStatus.FreeAt free => free.Time,
        LiveStatus.OpensAt opens => opens.Time,
        _ when VisitsOf(hit.Place, query.When) is [var visit, ..] =>
            calendar.ClosestFree(hit.Place, hit.Space, visit, query.People)?.Start,
        _ => null,
    };

    /// <summary>Other places worth seeing: the same search with less asked, or else everything.</summary>
    List<SearchHit> Others(SearchQuery query)
    {
        var loose = query with
        {
            Filters = SearchFilters.None,
            Sort = SortBy.Nearest,
            When = query.When is When.ByTheMonth ? new When.ByTheMonth() : new When.AnyTime(),
        };
        var hits = HitsFor(loose);
        return hits.Count > 0 ? hits : HitsFor(SearchQuery.Everything(query.From));
    }
}
