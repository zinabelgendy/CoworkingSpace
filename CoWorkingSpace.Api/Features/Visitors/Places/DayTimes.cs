using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>The times one or more days have in common, for picking From and To.</summary>
/// <param name="Hours">Null when it is closed on one of the days.</param>
public sealed record DayTimes(TimeRange? Hours, IReadOnlyList<StartTime> Starts)
{
    public static readonly DayTimes Closed = new(null, []);

    public static DayTimes Of(Timetable table) => new(table.Hours, [.. table.Starts()]);

    /// <summary>The times this day shares with <paramref name="other"/>, which is <paramref name="apart"/> later.</summary>
    public DayTimes And(DayTimes other, TimeSpan apart)
    {
        if (Hours is not { } mine || other.Hours is not { } theirs) return Closed;
        var hours = new TimeRange(Later(mine.Start, theirs.Start - apart), Earlier(mine.End, theirs.End - apart));
        var longest = other.Starts.ToDictionary(start => start.Time - apart, start => start.Longest);
        return new(hours,
            [.. Starts.Where(start => longest.ContainsKey(start.Time))
                .Select(start => start with { Longest = Shorter(start.Longest, longest[start.Time]) })]);
    }

    static DateTime Later(DateTime a, DateTime b) => a > b ? a : b;
    static DateTime Earlier(DateTime a, DateTime b) => a < b ? a : b;
    static TimeSpan Shorter(TimeSpan a, TimeSpan b) => a < b ? a : b;
}
