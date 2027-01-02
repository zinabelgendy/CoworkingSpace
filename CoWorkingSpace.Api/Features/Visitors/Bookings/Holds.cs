using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Visitors.Account;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Places;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Bookings;

/// <summary>What they want to book: the same space and people on one or more days.</summary>
public sealed record HoldRequest(string SpaceId, IReadOnlyList<TimeRange> Visits, int People);

public abstract record HoldAnswer
{
    /// <param name="RefundUntil">Until when the first day can be cancelled for a full refund.</param>
    public sealed record Held(Hold Hold, string SpaceId, DateTime RefundUntil) : HoldAnswer;

    /// <summary>Someone else has it. <paramref name="Closest"/> is the nearest time that is still free.</summary>
    public sealed record Taken(TimeRange? Closest) : HoldAnswer;

    /// <summary>The 10 minutes are over. Nobody else took it, so it can be held again (rule 9.6).</summary>
    public sealed record Ended : HoldAnswer;
}

/// <summary>
/// Keeps a place for 10 minutes while someone checks out (rule 9.1). Turning
/// it into a paid booking comes with the payment company.
/// </summary>
public class Holds(AppDbContext db, ListedPlaces places, PlaceFinder finder, TimeProvider time)
{
    /// <summary>Null when the space doesn't exist (any more).</summary>
    public async Task<HoldAnswer?> HoldAsync(VisitorIdentity who, HoldRequest request, CancellationToken ct)
    {
        if (await places.FindSpaceNowAsync(request.SpaceId, ct) is not var (place, space)) return null;
        Check(request, space);
        await ForgetOldAsync(ct);

        return await db.LockedAsync<HoldAnswer>(
            [DbLocks.Session(who.SessionId), DbLocks.Space(space.ListingId)], async () =>
        {
            // One hold for each person: a new one ends the old one (rule 9.15).
            await db.Holds.Where(hold => hold.SessionId == who.SessionId).ExecuteDeleteAsync(ct);

            var calendar = await finder.CalendarAsync(
                [place], request.Visits.Select(visit => visit.Start.Day()), new(who.SessionId), ct);
            var times = new List<HoldTime>();
            foreach (var visit in request.Visits)
            {
                if (calendar.Around(place, space, visit, request.People)?.Choose(visit) is not { } units)
                    return new HoldAnswer.Taken(calendar.ClosestFree(place, space, visit, request.People));
                times.Add(new()
                {
                    StartsAt = CairoTime.ToInstant(visit.Start), EndsAt = CairoTime.ToInstant(visit.End), Units = [.. units],
                });
            }

            var now = time.GetUtcNow();
            var hold = new Hold
            {
                Id = Guid.NewGuid(), SessionId = who.SessionId, SpaceListingId = space.ListingId, People = request.People,
                Price = request.Visits.Sum(visit => space.Price!.ForVisit(visit.Length, request.People)),
                CreatedAt = now, ExpiresAt = now + VisitorRules.HoldLasts, Times = times,
            };
            db.Holds.Add(hold);
            await db.SaveChangesAsync(ct);
            return Show(hold, space);
        }, ct);
    }

    /// <summary>
    /// Whether the place is still theirs, asked right before paying and when
    /// the time is over. Null when they let go of it, or hold something else.
    /// </summary>
    public async Task<HoldAnswer?> CheckAsync(VisitorIdentity who, Guid id, CancellationToken ct)
    {
        var hold = await db.Holds.AsNoTracking().Include(h => h.Times)
            .FirstOrDefaultAsync(h => h.Id == id && h.SessionId == who.SessionId, ct);
        if (hold is null) return null;
        var spaceId = await db.SpaceListings.Where(s => s.Id == hold.SpaceListingId).Select(s => s.PublicId).FirstAsync(ct);
        if (await places.FindSpaceNowAsync(spaceId, ct) is not var (place, space)) return null;

        // The front desk doesn't know about holds, so it can have given the
        // place to someone who walked in.
        var visits = hold.Times.OrderBy(visit => visit.StartsAt)
            .Select(visit => new TimeRange(CairoTime.FromInstant(visit.StartsAt), CairoTime.FromInstant(visit.EndsAt))).ToList();
        var calendar = await finder.CalendarAsync([place], visits.Select(visit => visit.Start.Day()), new(who.SessionId), ct);
        foreach (var visit in visits)
            if (!calendar.IsFree(place, space, visit, hold.People))
                return new HoldAnswer.Taken(calendar.ClosestFree(place, space, visit, hold.People));
        return hold.ExpiresAt > time.GetUtcNow() ? Show(hold, space) : new HoldAnswer.Ended();
    }

    /// <summary>Lets go of it, so others can have it (rule 9.14).</summary>
    public Task ReleaseAsync(VisitorIdentity who, Guid id, CancellationToken ct) =>
        db.Holds.Where(hold => hold.Id == id && hold.SessionId == who.SessionId).ExecuteDeleteAsync(ct);

    static HoldAnswer.Held Show(Hold hold, ListedSpace space) => new(
        hold, space.Id, RefundPolicy.Deadline(
            AppBookingKind.Visit, space.Kind.IsRoom(), CairoTime.FromInstant(hold.Times.Min(visit => visit.StartsAt)),
            CairoTime.FromInstant(hold.CreatedAt)));

    /// <summary>What the app never asks for. Whether it is open and free then is a real answer, not a mistake.</summary>
    void Check(HoldRequest request, ListedSpace space)
    {
        var visits = request.Visits;
        if (space.Kind.IsMonthly())
            throw new BadHttpRequestException("A private room is agreed at the workspace. Book a free visit to see it.");
        if (request.People < 1 || request.People > space.Capacity)
            throw new BadHttpRequestException($"This space is for 1 to {space.Capacity} people.");
        if (visits.Count is < 1 or > VisitorRules.MostDays || visits.Select(visit => visit.Start.Day()).Distinct().Count() != visits.Count)
            throw new BadHttpRequestException($"Choose 1 to {VisitorRules.MostDays} different days.");
        if (visits.Any(visit => visit.Length < VisitorRules.ShortestVisit))
            throw new BadHttpRequestException("A visit is an hour or more.");
        if (visits.Any(visit => visit.Start.Day() > SpaceCalendar.LastDay(time.Now())))
            throw new BadHttpRequestException($"Book up to {VisitorRules.BookAheadMonths} months ahead.");
    }

    /// <summary>Holds that ended don't count any more; this only keeps the table small.</summary>
    Task ForgetOldAsync(CancellationToken ct)
    {
        var before = time.GetUtcNow().AddDays(-1);
        return db.Holds.Where(hold => hold.ExpiresAt < before).Take(100).ExecuteDeleteAsync(ct);
    }
}
