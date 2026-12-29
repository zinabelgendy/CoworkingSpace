using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Features.Visitors.Bookings;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Places;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CoWorkingSpace.Api.Features.Visitors.Api;

/// <summary>Finding a workspace, and when it is free.</summary>
public class VisitorPlacesController(ListedPlaces places, PlaceFinder finder, MyBookings bookings, TimeProvider time)
    : VisitorController
{
    [HttpGet("home")]
    [EnableRateLimiting(VisitorLimits.Search)]
    public async Task<HomeDto> Home(CancellationToken ct)
    {
        var hits = (await finder.SearchAsync(SearchQuery.Everything(Location), ct)).Hits;
        return new(HitDto.Of(hits), HitDto.Of(hits.Where(hit => hit.Place.IsPopular)));
    }

    [HttpGet("search")]
    [EnableRateLimiting(VisitorLimits.Search)]
    public async Task<ActionResult<SearchDto>> Search([FromQuery] SearchRequest request, CancellationToken ct)
    {
        SearchArea? area = null;
        if (request.Area is not null)
        {
            area = (await places.AreasAsync(ct)).FirstOrDefault(one => one.Id == request.Area);
            if (area is null) return NotFound();
        }
        return SearchDto.Of(await finder.SearchAsync(request.ToQuery(area, Location), ct));
    }

    [HttpGet("suggestions")]
    [EnableRateLimiting(VisitorLimits.Search)]
    public async Task<IEnumerable<SuggestionDto>> Suggestions([FromQuery, MaxLength(60)] string? typed, CancellationToken ct) =>
        new PlaceSuggestions(await places.AllAsync(ct), await places.AreasAsync(ct)).For(typed ?? "").Select(SuggestionDto.Of);

    /// <summary>The areas with places, most places first.</summary>
    [HttpGet("areas")]
    public async Task<IEnumerable<AreaDto>> Areas(CancellationToken ct) =>
        new PlaceSuggestions(await places.AllAsync(ct), await places.AreasAsync(ct)).PopularAreas()
            .Select(one => SuggestionDto.Of(one).Area!);

    [HttpGet("workspaces/{id}")]
    public async Task<ActionResult<WorkspaceDto>> Workspace(string id, CancellationToken ct)
    {
        if (await places.FindAsync(id, ct) is not { } place) return NotFound();
        return WorkspaceDto.Of(place, await finder.StatusesAsync(place, new When.AnyTime(), 1, ct));
    }

    /// <summary>The status of every space of a workspace, by space id.</summary>
    [HttpGet("workspaces/{id}/status")]
    public async Task<ActionResult<Dictionary<string, StatusDto>>> Status(
        string id, [FromQuery] WhenRequest request, CancellationToken ct)
    {
        if (await places.FindAsync(id, ct) is not { } place) return NotFound();
        var statuses = await finder.StatusesAsync(place, request.ToWhen(), request.People, ct);
        return statuses.ToDictionary(one => one.Key, one => StatusDto.Of(one.Value));
    }

    /// <summary>
    /// The times that are free on all of the days. A booking can be moved
    /// over itself, so the time of <paramref name="exceptBooking"/> counts as
    /// free, and so does what this phone holds.
    /// </summary>
    [HttpGet("spaces/{id}/times")]
    public async Task<ActionResult<DayTimesDto>> Times(
        string id, [FromQuery, Required, MinLength(1), MaxLength(VisitorRules.MostDays)] List<DateOnly> days,
        [FromQuery, Range(1, VisitorRules.MostPeople)] int people = 1, [FromQuery, MaxLength(20)] string? exceptBooking = null,
        CancellationToken ct = default)
    {
        if (await places.FindSpaceAsync(id, ct) is not var (place, space)) return NotFound();
        var now = time.Now();
        if (days.Any(day => day < now.Day().AddDays(-1) || day > SpaceCalendar.LastDay(now)))
            throw new BadHttpRequestException($"Choose days from today to {VisitorRules.BookAheadMonths} months ahead.");

        var moved = exceptBooking is null ? null : await bookings.FindAsync(Who, exceptBooking, ct);
        var notCounted = new NotCounted(Who.SessionId, moved?.Days.Select(day => day.Row.BookingId).ToList());
        return DayTimesDto.Of(await finder.TimesAsync(place, space, [.. days.Distinct().Order()], people, notCounted, ct));
    }

    /// <summary>The days of a month ("2027-01-01") a space can't be booked: closed, or over.</summary>
    [HttpGet("spaces/{id}/closed-days")]
    public async Task<ActionResult<IReadOnlyList<DateOnly>>> ClosedDays(string id, [FromQuery] DateOnly month, CancellationToken ct)
    {
        if (await places.FindSpaceAsync(id, ct) is not var (place, _)) return NotFound();
        if (month.Year is < 2000 or > 2200) throw new BadHttpRequestException("Choose a month.");
        return Ok(finder.ClosedDays(place, month));
    }
}
