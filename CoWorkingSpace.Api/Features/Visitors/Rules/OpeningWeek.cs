namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>Opening and closing in minutes after midnight.</summary>
public readonly record struct OpenHours(int Opens, int Closes);

/// <summary>
/// When a workspace is open, by weekday. A missing day is closed. Closing at
/// or before opening means it closes after midnight, and that time belongs
/// to the day it opened (rule 13.4).
/// </summary>
public sealed class OpeningWeek(IReadOnlyDictionary<DayOfWeek, OpenHours> days, bool isAlwaysOpen = false)
{
    const int MinutesInDay = 24 * 60;

    public static readonly OpeningWeek Always = new(new Dictionary<DayOfWeek, OpenHours>(), isAlwaysOpen: true);

    public bool IsAlwaysOpen => isAlwaysOpen;
    public IReadOnlyDictionary<DayOfWeek, OpenHours> Days => days;

    /// <summary>The hours that begin on <paramref name="day"/>, or null when it is closed.</summary>
    public TimeRange? On(DateOnly day)
    {
        var midnight = day.Midnight();
        if (isAlwaysOpen) return new(midnight, midnight.AddDays(1));
        if (!days.TryGetValue(day.DayOfWeek, out var hours)) return null;
        var closes = hours.Closes <= hours.Opens ? hours.Closes + MinutesInDay : hours.Closes;
        return new(midnight.AddMinutes(hours.Opens), midnight.AddMinutes(closes));
    }

    /// <summary>
    /// The hours <paramref name="moment"/> falls in, or null when it is
    /// closed then. Yesterday's hours may run past midnight.
    /// </summary>
    public TimeRange? Around(DateTime moment)
    {
        foreach (var day in new[] { moment.Day().AddDays(-1), moment.Day() })
            if (On(day) is { } hours && hours.Contains(moment)) return hours;
        return null;
    }

    /// <summary>When it opens next after <paramref name="moment"/>; null when it never does.</summary>
    public DateTime? NextOpening(DateTime moment)
    {
        for (var i = 0; i <= 7; i++)
            if (On(moment.Day().AddDays(i)) is { } hours && hours.Start > moment) return hours.Start;
        return null;
    }
}
