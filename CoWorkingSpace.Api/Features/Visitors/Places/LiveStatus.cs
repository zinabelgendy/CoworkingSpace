namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>
/// Whether a space is available (rules 12.9 and 12.10). Never says who has it.
/// </summary>
public abstract record LiveStatus
{
    public virtual bool IsAvailable => false;

    /// <summary>Free now, or at the time they chose. Seats are null for a room.</summary>
    public sealed record Available(int? Seats, bool IsNow) : LiveStatus
    {
        public override bool IsAvailable => true;
    }

    /// <summary>For several days: how many of them are free.</summary>
    public sealed record AvailableOnDays(int Free, int Total, IReadOnlyList<DateOnly> FullDays) : LiveStatus
    {
        public override bool IsAvailable => Free > 0;
    }

    /// <summary>Full now, free again at <paramref name="Time"/>.</summary>
    public sealed record FreeAt(DateTime Time) : LiveStatus;

    public sealed record BookedAtThatTime : LiveStatus;

    public sealed record BookedAllDay : LiveStatus;

    /// <summary>Rented by the month now, free again from <paramref name="Day"/>.</summary>
    public sealed record FreeFrom(DateOnly Day) : LiveStatus;

    /// <summary>Closed; null when it isn't known when it opens.</summary>
    public sealed record OpensAt(DateTime? Time) : LiveStatus;
}
