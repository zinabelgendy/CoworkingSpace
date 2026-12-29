namespace CoWorkingSpace.Api.Features.Visitors;

/// <summary>The "Visitors" part of the settings.</summary>
public sealed class VisitorOptions
{
    public const string Section = "Visitors";

    /// <summary>Off everywhere until it is turned on: then no address of the visitor app exists.</summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// Turned off, everything can still be read, but nothing new is held or
    /// booked. For when something is wrong with bookings.
    /// </summary>
    public bool TakesBookings { get; init; } = true;

    /// <summary>
    /// Signs in to any number with this code and sends nothing. Only for a
    /// developer's own computer: elsewhere the server refuses to start with it.
    /// </summary>
    public string? TestCode { get; init => field = string.IsNullOrWhiteSpace(value) ? null : value; }

    /// <summary>The most codes in a day for everyone together: each one costs money.</summary>
    public int CodesPerDay { get; init; } = 300;
}
