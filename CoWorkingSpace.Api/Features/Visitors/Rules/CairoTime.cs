namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>
/// The time on a clock in Cairo (rule 13.5). Inside the visitor part a plain
/// <see cref="DateTime"/> always holds what that clock shows; the database
/// and the app get the moment itself, with its offset.
/// </summary>
public static class CairoTime
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
    // A date typed wrong at one front desk (year 9999) must not break the
    // search for everyone, and nothing real is outside these.
    static readonly DateTimeOffset Earliest = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset Latest = new(2200, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static DateTime Now(this TimeProvider time) => FromInstant(time.GetUtcNow());

    /// <summary>What the clock in Cairo shows at <paramref name="instant"/>.</summary>
    public static DateTime FromInstant(DateTimeOffset instant) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(
            instant < Earliest ? Earliest : instant > Latest ? Latest : instant, Zone).DateTime, DateTimeKind.Unspecified);

    /// <summary>The moment the clock in Cairo shows <paramref name="cairo"/>.</summary>
    public static DateTimeOffset ToInstant(DateTime cairo) => new(cairo, Zone.GetUtcOffset(cairo));

    /// <summary>Real hours before <paramref name="cairo"/>, also when the clock changes in between.</summary>
    public static DateTime Before(DateTime cairo, TimeSpan time) => FromInstant(ToInstant(cairo) - time);

    public static DateOnly Day(this DateTime cairo) => DateOnly.FromDateTime(cairo);
    public static DateTime Midnight(this DateOnly day) => day.ToDateTime(TimeOnly.MinValue);
}
