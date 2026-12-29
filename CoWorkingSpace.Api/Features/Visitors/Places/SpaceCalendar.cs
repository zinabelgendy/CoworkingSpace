using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>What is free, at one moment: places, who has them, and the time it is.</summary>
public sealed class SpaceCalendar(BusyCalendar busy, DateTime now)
{
    public DateTime Now => now;

    /// <summary>The last day that can be booked (rule 13.3).</summary>
    public static DateOnly LastDay(DateTime now) => now.Day().AddMonths(VisitorRules.BookAheadMonths);

    /// <summary>How free a space is on <paramref name="day"/>, or null when it is closed.</summary>
    public Timetable? On(ListedPlace place, ListedSpace space, DateOnly day, int people) =>
        place.Hours.On(day) is { } hours
            ? new Timetable(space.Units, hours, space.Kind.IsMonthly() ? 1 : people, space.Kind.IsRoom(), now,
                unit => busy.Of(place.WorkspaceId, space.Type, unit))
            : null;

    /// <summary>The day whose opening hours <paramref name="visit"/> starts in.</summary>
    public Timetable? Around(ListedPlace place, ListedSpace space, TimeRange visit, int people) =>
        place.Hours.Around(visit.Start) is { } hours ? On(place, space, hours.Start.Day(), people) : null;

    public bool IsFree(ListedPlace place, ListedSpace space, TimeRange visit, int people) =>
        Around(place, space, visit, people)?.IsFree(visit) ?? false;

    /// <summary>The free time closest to <paramref name="visit"/> on the same day, and as long.</summary>
    public TimeRange? ClosestFree(ListedPlace place, ListedSpace space, TimeRange visit, int people)
    {
        var starts = Around(place, space, visit, people)?.Starts().Where(start => start.Longest >= visit.Length).ToList();
        if (starts is not { Count: > 0 }) return null;
        var best = starts.MinBy(start => (start.Time - visit.Start).Duration()).Time;
        return new(best, best + visit.Length);
    }

    /// <summary>The first day from today a private room isn't rented.</summary>
    public DateOnly NotRentedFrom(ListedPlace place, ListedSpace space) =>
        busy.NotRentedFrom(place.WorkspaceId, space.Type, space.Units[0], now.Day());
}
