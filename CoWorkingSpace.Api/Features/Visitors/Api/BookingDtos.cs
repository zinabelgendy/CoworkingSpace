using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Features.Visitors.Bookings;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Inbox;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Api;

// Questions

public sealed record VisitDto([CairoClock] DateTime Start, [CairoClock] DateTime End)
{
    public static VisitDto? Of(TimeRange? time) => time is { } one ? new(one.Start, one.End) : null;
}

public sealed record NewHoldDto(
    [Required, MaxLength(20)] string SpaceId,
    [Required, MinLength(1), MaxLength(VisitorRules.MostDays)] List<VisitDto> Visits,
    [Range(1, VisitorRules.MostPeople)] int People = 1);

public sealed record NewRoomTourDto(
    [Required, MaxLength(20)] string SpaceId,
    [CairoClock] DateTime Start,
    [Required, MaxLength(120)] string Name,
    [Required, MaxLength(30)] string Phone,
    [Range(1, VisitorRules.MostPeople)] int People = 1);

/// <param name="Day">The start of one day of the booking; left out for every day that is left.</param>
/// <param name="AgreedRefund">What the app said comes back.</param>
/// <param name="AgreedInTime">Whether the app said it is still in time.</param>
public sealed record CancelDto([CairoClock] DateTime? Day, [Range(0, int.MaxValue)] int AgreedRefund, bool AgreedInTime);

/// <param name="Day">The start of the day being changed.</param>
public sealed record ChangeDto(
    [CairoClock] DateTime Day, [CairoClock] DateTime Start, [Range(1, VisitorRules.MostPeople)] int People)
{
    public ChangeRequest ToRequest() => new(Day, Start, People);
}

// Answers

/// <param name="Answer">
/// "held", "taken" with the closest time that is still free, or "ended": the time is over and nobody else took it.
/// </param>
/// <param name="SecondsLeft">Counted by the server: the clock of a phone can be wrong.</param>
public sealed record HoldDto(
    string Answer, Guid? Id = null, string? SpaceId = null, IReadOnlyList<VisitDto>? Visits = null, int? People = null,
    int? Price = null, DateTime? ExpiresAt = null, int? SecondsLeft = null, DateTime? RefundUntil = null,
    VisitDto? Closest = null)
{
    public static HoldDto Of(HoldAnswer answer, DateTimeOffset now) => answer switch
    {
        HoldAnswer.Held(var hold, var spaceId, var refundUntil) => new(
            "held", hold.Id, spaceId,
            [.. hold.Times.OrderBy(visit => visit.StartsAt)
                .Select(visit => new VisitDto(CairoTime.FromInstant(visit.StartsAt), CairoTime.FromInstant(visit.EndsAt)))],
            hold.People, hold.Price, CairoTime.FromInstant(hold.ExpiresAt), SecondsTo(hold.ExpiresAt, now), refundUntil),
        HoldAnswer.Taken(var closest) => new("taken", Closest: VisitDto.Of(closest)),
        HoldAnswer.Ended => new("ended"),
        _ => throw new InvalidOperationException($"Unknown answer {answer}."),
    };

    public static int SecondsTo(DateTimeOffset moment, DateTimeOffset now) =>
        Math.Max(0, (int)Math.Ceiling((moment - now).TotalSeconds));
}

public sealed record ContactDto(string Name, string Phone);

/// <param name="Price">In piastres.</param>
/// <param name="RefundUntil">Until when it can be changed or cancelled; left out once that has passed.</param>
public sealed record BookedDayDto(DateTime Start, DateTime End, int Price, DayState State, DateTime? RefundUntil)
{
    public static BookedDayDto Of(BookedDay day) =>
        new(day.Time.Start, day.Time.End, day.Row.Price, day.State, day.RefundUntil);
}

public sealed record BookingDto(
    string Id, AppBookingKind Kind, string? WorkspaceId, string WorkspaceName, string? WorkspacePhone, string? SpaceId,
    string SpaceName, VisitorSpaceKind SpaceKind, int People, ContactDto Contact, DateTime BookedAt,
    IReadOnlyList<BookedDayDto> Days)
{
    public static BookingDto Of(MyBooking one)
    {
        var booking = one.Booking;
        return new(
            booking.PublicId, booking.Kind, one.WorkspaceId, booking.WorkspaceName, one.WorkspacePhone, one.SpaceId,
            booking.SpaceName, booking.SpaceKind, booking.People, new(booking.ContactName, booking.ContactPhone),
            CairoTime.FromInstant(booking.BookedAt), [.. one.Days.Select(BookedDayDto.Of)]);
    }
}

/// <param name="Answer">
/// "booked", "taken" with the closest free time, "tooMany", or "notConfirmed": enter the code for this number first.
/// </param>
public sealed record RoomTourDto(string Answer, BookingDto? Booking = null, VisitDto? Closest = null)
{
    public static RoomTourDto Of(RoomTourAnswer answer) => answer switch
    {
        RoomTourAnswer.Booked(var booking) => new("booked", BookingDto.Of(booking)),
        RoomTourAnswer.Taken(var closest) => new("taken", Closest: VisitDto.Of(closest)),
        RoomTourAnswer.TooMany => new("tooMany"),
        RoomTourAnswer.NotConfirmed => new("notConfirmed"),
        _ => throw new InvalidOperationException($"Unknown answer {answer}."),
    };
}

public sealed record CancelTermsDto(IReadOnlyList<BookedDayDto> Days, int Refund, int Paid)
{
    public static CancelTermsDto Of(CancelTerms terms) =>
        new([.. terms.Days.Select(BookedDayDto.Of)], terms.Refund, terms.Paid);
}

/// <param name="Answer">"cancelled", or "termsChanged": nothing was cancelled, ask again with these terms (rule 4.2).</param>
public sealed record CancelledDto(string Answer, BookingDto? Booking = null, int? Refund = null, CancelTermsDto? Terms = null)
{
    public static CancelledDto Of(CancelAnswer answer) => answer switch
    {
        CancelAnswer.Cancelled(var booking, var refund) => new("cancelled", BookingDto.Of(booking), refund),
        CancelAnswer.TermsChanged(var terms) => new("termsChanged", Terms: CancelTermsDto.Of(terms)),
        _ => throw new InvalidOperationException($"Unknown answer {answer}."),
    };
}

/// <param name="Answer">"changed", "taken" (the old booking stays) or "tooLate".</param>
public sealed record ChangedDto(string Answer, BookingDto? Booking = null)
{
    public static ChangedDto Of(ChangeAnswer answer) => answer switch
    {
        ChangeAnswer.Changed(var booking) => new("changed", BookingDto.Of(booking)),
        ChangeAnswer.Taken => new("taken"),
        ChangeAnswer.TooLate => new("tooLate"),
        _ => throw new InvalidOperationException($"Unknown answer {answer}."),
    };
}

/// <param name="Start">When the visit it is about starts.</param>
public sealed record MessageDto(
    Guid Id, VisitorMessageKind Kind, DateTime SentAt, bool IsRead, string BookingId, string WorkspaceName,
    string SpaceName, DateTime Start)
{
    public static MessageDto Of(InboxMessage one) => new(
        one.Message.Id, one.Message.Kind, CairoTime.FromInstant(one.Message.SentAt), one.Message.ReadAt is not null,
        one.Booking.PublicId, one.Booking.WorkspaceName, one.Booking.SpaceName, CairoTime.FromInstant(one.Message.StartsAt));
}
