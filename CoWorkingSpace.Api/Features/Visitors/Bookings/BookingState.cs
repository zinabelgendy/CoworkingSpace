using System.Text.Json.Serialization;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Bookings;

[JsonConverter(typeof(CamelEnumConverter<DayState>))]
public enum DayState
{
    Upcoming,
    Ongoing,
    Done,
    /// <summary>Nobody checked them in (rule 11.3).</summary>
    Missed,
    Cancelled,
    CancelledByWorkspace,
}

/// <summary>One day of a booking as it is now, at the front desk.</summary>
/// <param name="RefundUntil">Until when it can be changed or cancelled; null once that has passed.</param>
public sealed record BookedDay(AppBookingDay Row, TimeRange Time, DayState State, DateTime? RefundUntil)
{
    public bool IsOver => State is not (DayState.Upcoming or DayState.Ongoing);

    /// <param name="desk">The front desk's booking; null when staff deleted it.</param>
    public static BookedDay Of(AppBooking booking, AppBookingDay day, Booking? desk, DateTime now)
    {
        // Staff can move it: their time is the real one.
        var time = new TimeRange(
            CairoTime.FromInstant(desk?.StartsAt ?? day.StartsAt), CairoTime.FromInstant(desk?.EndsAt ?? day.EndsAt));
        var state = StateOf(day, desk, time, now);
        var deadline = RefundPolicy.Deadline(
            booking.Kind, booking.SpaceKind.IsRoom(), time.Start, CairoTime.FromInstant(booking.BookedAt));
        var isInTime = state is DayState.Upcoming or DayState.Ongoing && RefundPolicy.IsInTime(now, deadline);
        return new(day, time, state, isInTime ? deadline : null);
    }

    static DayState StateOf(AppBookingDay day, Booking? desk, TimeRange time, DateTime now)
    {
        if (day.CancelledAt is not null) return DayState.Cancelled;
        return desk?.Status switch
        {
            null or BookingStatus.Cancelled => DayState.CancelledByWorkspace,
            // The front desk completes a booking when it checks them in.
            BookingStatus.Completed => now < time.End ? DayState.Ongoing : DayState.Done,
            _ when now < time.Start => DayState.Upcoming,
            _ when now < time.End => DayState.Ongoing,
            _ => DayState.Missed,
        };
    }
}

/// <summary>A booking of the visitor who asks.</summary>
/// <param name="WorkspaceId">What the app knows the workspace by; null when it is no longer listed.</param>
public sealed record MyBooking(
    AppBooking Booking, IReadOnlyList<BookedDay> Days, string? WorkspaceId, string? WorkspacePhone, string? SpaceId);
