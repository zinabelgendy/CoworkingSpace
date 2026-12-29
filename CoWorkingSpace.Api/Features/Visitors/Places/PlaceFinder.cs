using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>Answers what visitors ask about places, with what is free at this moment.</summary>
public class PlaceFinder(ListedPlaces places, Occupancy occupancy, TimeProvider time)
{
    public async Task<SearchResults> SearchAsync(SearchQuery query, CancellationToken ct)
    {
        var all = await places.AllAsync(ct);
        return new PlaceSearch(all, await CalendarAsync(all, query.Days, NotCounted.Nothing, ct)).Run(query);
    }

    /// <summary>The status of every space of a place, by space id.</summary>
    public async Task<IReadOnlyDictionary<string, LiveStatus>> StatusesAsync(
        ListedPlace place, When when, int people, CancellationToken ct)
    {
        var days = when is When.OnDays visit ? visit.Days : [];
        var search = new PlaceSearch([place], await CalendarAsync([place], days, NotCounted.Nothing, ct));
        return place.Spaces.ToDictionary(space => space.Id, space => search.StatusOf(place, space, when, people));
    }

    /// <summary>The times that are free on all of <paramref name="days"/>, written on the first one.</summary>
    public async Task<DayTimes> TimesAsync(
        ListedPlace place, ListedSpace space, IReadOnlyList<DateOnly> days, int people, NotCounted notCounted,
        CancellationToken ct)
    {
        var calendar = await CalendarAsync([place], days, notCounted, ct);
        DayTimes? shared = null;
        foreach (var day in days)
        {
            if (calendar.On(place, space, day, people) is not { } table) return DayTimes.Closed;
            var times = DayTimes.Of(table);
            shared = shared?.And(times, day.Midnight() - days[0].Midnight()) ?? times;
        }
        return shared ?? DayTimes.Closed;
    }

    /// <summary>The days of a month a place can't be booked: closed, or over.</summary>
    public IReadOnlyList<DateOnly> ClosedDays(ListedPlace place, DateOnly month)
    {
        var now = time.Now();
        var first = new DateOnly(month.Year, month.Month, 1);
        return [.. Enumerable.Range(0, DateTime.DaysInMonth(month.Year, month.Month)).Select(first.AddDays)
            .Where(day => place.Hours.On(day) is not { } hours || hours.End - now < VisitorRules.ShortestVisit)];
    }

    /// <summary>What is free today and on <paramref name="days"/>.</summary>
    public async Task<SpaceCalendar> CalendarAsync(
        IReadOnlyCollection<ListedPlace> some, IEnumerable<DateOnly> days, NotCounted notCounted, CancellationToken ct)
    {
        var now = time.Now();
        return new(await occupancy.LoadAsync(some, days.Append(now.Day()), notCounted, ct), now);
    }
}
