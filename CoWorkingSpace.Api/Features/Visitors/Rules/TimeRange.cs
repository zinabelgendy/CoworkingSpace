namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>A stretch of time on the clock in Cairo; <see cref="End"/> is not part of it.</summary>
public readonly record struct TimeRange(DateTime Start, DateTime End)
{
    public TimeSpan Length => End - Start;

    public bool Contains(DateTime moment) => moment >= Start && moment < End;

    public bool Overlaps(TimeRange other) => Start < other.End && other.Start < End;
}
