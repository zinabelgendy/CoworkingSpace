using System.Text.Json.Serialization;
using CoWorkingSpace.Api.Domain.Entities;
namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>What was booked in the app.</summary>
[JsonConverter(typeof(CamelEnumConverter<AppBookingKind>))]
public enum AppBookingKind
{
    /// <summary>Paid for by the hour. Not possible yet: it waits for a payment company.</summary>
    Visit,

    /// <summary>A free visit to see a private room (rule 10.1).</summary>
    RoomTour,
}

/// <summary>
/// Until when a booking can be changed, or cancelled for a full refund
/// (section 3 of the rules).
/// </summary>
public static class RefundPolicy
{
    public static DateTime Deadline(AppBookingKind booking, bool isRoom, DateTime start, DateTime bookedAt)
    {
        // A free visit: any time before it starts (rule 10.3).
        if (booking == AppBookingKind.RoomTour) return start;
        var byRule = CairoTime.Before(start, isRoom ? VisitorRules.RoomRefundBefore : VisitorRules.SeatRefundBefore);
        var justBooked = bookedAt + VisitorRules.JustBooked;
        return byRule > justBooked ? byRule : justBooked;
    }

    /// <summary>Exactly at the deadline is too late (rule 4.1).</summary>
    public static bool IsInTime(DateTime now, DateTime deadline) => now < deadline;
}
