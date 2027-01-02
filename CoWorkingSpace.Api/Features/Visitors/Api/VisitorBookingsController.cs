using CoWorkingSpace.Api.Features.Visitors.Bookings;
using CoWorkingSpace.Api.Features.Visitors.Inbox;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CoWorkingSpace.Api.Features.Visitors.Api;

/// <summary>
/// Holding a place, free visits, and their own bookings. "Someone else has
/// it" is a normal answer here (200) and not an error: the app shows it as a
/// page of its own.
/// </summary>
public class VisitorBookingsController(
    Holds holds, RoomTours tours, MyBookings bookings, VisitorInbox inbox, VisitorOptions options, TimeProvider time)
    : VisitorController
{
    [HttpPost("holds")]
    [EnableRateLimiting(VisitorLimits.Hold)]
    public async Task<ActionResult<HoldDto>> Hold(NewHoldDto request, CancellationToken ct)
    {
        MustTakeBookings(options);
        var visits = request.Visits.Select(visit => new TimeRange(visit.Start, visit.End)).OrderBy(visit => visit.Start).ToList();
        return Show(await holds.HoldAsync(Who, new(request.SpaceId, visits, request.People), ct));
    }

    /// <summary>Whether the place is still theirs. 404 once they let go of it.</summary>
    [HttpGet("holds/{id:guid}")]
    public async Task<ActionResult<HoldDto>> CheckHold(Guid id, CancellationToken ct) => Show(await holds.CheckAsync(Who, id, ct));

    [HttpDelete("holds/{id:guid}")]
    public async Task<IActionResult> Release(Guid id, CancellationToken ct)
    {
        await holds.ReleaseAsync(Who, id, ct);
        return NoContent();
    }

    /// <summary>Books a free visit to see a private room. Asking twice gives the same booking.</summary>
    [HttpPost("room-tours")]
    [EnableRateLimiting(VisitorLimits.Tour)]
    public async Task<ActionResult<RoomTourDto>> BookRoomTour(NewRoomTourDto request, CancellationToken ct)
    {
        MustTakeBookings(options);
        var answer = await tours.BookAsync(
            Who, new(request.SpaceId, request.Start, request.People, CleanName(request.Name), CleanPhone(request.Phone)), ct);
        return answer is null ? NotFound() : RoomTourDto.Of(answer);
    }

    [HttpGet("bookings")]
    public async Task<IEnumerable<BookingDto>> List(CancellationToken ct) =>
        (await bookings.ListAsync(Who, ct)).Select(BookingDto.Of);

    [HttpGet("bookings/{id}")]
    public async Task<ActionResult<BookingDto>> Booking(string id, CancellationToken ct) =>
        await bookings.FindAsync(Who, id, ct) is { } booking ? BookingDto.Of(booking) : NotFound();

    /// <summary>What cancelling gives back; nothing is cancelled.</summary>
    [HttpGet("bookings/{id}/cancel-terms")]
    public async Task<ActionResult<CancelTermsDto>> Terms(string id, [FromQuery, CairoClock] DateTime? day, CancellationToken ct) =>
        await bookings.FindAsync(Who, id, ct) is { } booking ? CancelTermsDto.Of(CancelTerms.For(booking, day)) : NotFound();

    [HttpPost("bookings/{id}/cancel")]
    public async Task<ActionResult<CancelledDto>> Cancel(string id, CancelDto request, CancellationToken ct) =>
        await bookings.CancelAsync(Who, id, request.Day, request.AgreedRefund, request.AgreedInTime, ct) is { } answer
            ? CancelledDto.Of(answer) : NotFound();

    /// <summary>What a change would mean; nothing is changed.</summary>
    [HttpPost("bookings/{id}/change-quote")]
    public async Task<ActionResult<ChangeQuote>> Quote(string id, ChangeDto request, CancellationToken ct) =>
        await bookings.QuoteAsync(Who, id, request.ToRequest(), ct) is { } quote ? quote : NotFound();

    [HttpPost("bookings/{id}/change")]
    public async Task<ActionResult<ChangedDto>> Change(string id, ChangeDto request, CancellationToken ct)
    {
        MustTakeBookings(options);
        return await bookings.ChangeAsync(Who, id, request.ToRequest(), ct) is { } answer ? ChangedDto.Of(answer) : NotFound();
    }

    [HttpGet("messages")]
    public async Task<IEnumerable<MessageDto>> Messages(CancellationToken ct) =>
        (await inbox.ListAsync(Who, ct)).Select(MessageDto.Of);

    [HttpPut("messages/{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken ct) =>
        await inbox.MarkReadAsync(Who, id, ct) ? NoContent() : NotFound();

    ActionResult<HoldDto> Show(HoldAnswer? answer) => answer is null ? NotFound() : HoldDto.Of(answer, time.GetUtcNow());
}
