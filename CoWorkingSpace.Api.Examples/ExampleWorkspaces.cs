using System.Text.Json;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Places;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Examples;

/// <param name="Hours">The part of the setup that says when it is open.</param>
sealed record ExamplePlace(string Name, Dictionary<string, object> Hours, Listing Listing, IReadOnlyList<ExampleSpace> Spaces);

/// <param name="Seats">Chairs, desks, or how many computers.</param>
sealed record ExampleSpace(int Seats, SpaceListing Listing);

/// <summary>Puts the example workspaces in the database, and people in them.</summary>
sealed partial class ExampleWorkspaces(AppDbContext db, DateTimeOffset now)
{
    /// <summary>How far ahead the front desk has bookings.</summary>
    const int BusyDays = 21;

    /// <summary>Adds the places once.</summary>
    public async Task AddPlacesAsync()
    {
        if (await db.Listings.AnyAsync()) return;
        await using var transaction = await db.Database.BeginTransactionAsync();
        db.SearchAreas.AddRange(Areas);
        // Owners without a password, so nobody can log in to them.
        var owners = All.Select(place => $"{place.Listing.PublicId}@example.com")
            .Select(email => new ApplicationUser { UserName = email, Email = email }).ToList();
        db.Users.AddRange(owners);
        var workspaces = All.Zip(owners)
            .Select(one => new Workspace { Name = one.First.Name, OwnerUserId = one.Second.Id, SetupCompleted = true }).ToList();
        db.Workspaces.AddRange(workspaces);
        await db.SaveChangesAsync();

        foreach (var (place, workspace) in All.Zip(workspaces))
        {
            db.WorkspaceSetups.Add(new() { WorkspaceId = workspace.Id, Version = 1, Document = Setup(place), UpdatedAt = now });
            place.Listing.WorkspaceId = workspace.Id;
            place.Listing.IsPublished = true;
            place.Listing.UpdatedAt = now;
            place.Listing.Spaces = [.. place.Spaces.Select((space, i) => { space.Listing.Position = i; return space.Listing; })];
            db.Listings.Add(place.Listing);
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    /// <summary>Adds the bookings of the coming weeks that aren't there yet, and says how many.</summary>
    public async Task<int> AddBookingsAsync()
    {
        var today = CairoTime.FromInstant(now).Day();
        var added = 0;
        foreach (var place in All)
        {
            var workspaceId = await db.Listings.Where(l => l.PublicId == place.Listing.PublicId).Select(l => l.WorkspaceId).SingleAsync();
            var hours = WorkspaceSetupReader.Read(Setup(place)).Hours;
            var there = (await db.Bookings.Where(b => b.WorkspaceId == workspaceId).Select(b => b.Id).ToListAsync()).ToHashSet();
            var bookings = Enumerable.Range(0, BusyDays).Select(today.AddDays)
                .SelectMany(day => place.Spaces.SelectMany(space => On(day, hours.On(day), space)))
                .Concat(place.Spaces.Where(space => space.Listing.PublicId == RentedOffice).Select(space => Rental(space, today)))
                .Where(booking => !there.Contains(booking.Id)).ToList();
            foreach (var booking in bookings) booking.WorkspaceId = workspaceId;
            db.Bookings.AddRange(bookings);
            added += bookings.Count;
        }
        await db.SaveChangesAsync();
        return added;
    }

    /// <summary>Made-up visitors. The same space and day always get the same ones.</summary>
    IEnumerable<Booking> On(DateOnly day, TimeRange? hours, ExampleSpace space)
    {
        if (hours is not { } open || space.Listing.Kind.IsMonthly()) yield break;
        var random = new Random(space.Listing.PublicId.Aggregate(day.DayNumber, (seed, letter) => seed * 31 + letter));
        var isRoom = space.Listing.Kind.IsRoom();
        var halfHours = (int)(open.Length.TotalMinutes / 30);
        for (var i = 0; i < (isRoom ? 2 : space.Seats / 3); i++)
        {
            var first = random.Next(Math.Max(1, halfHours - 2));
            var start = open.Start.AddMinutes(30 * first);
            var end = start.AddMinutes(30 * Math.Min(2 + random.Next(5), halfHours - first));
            var booking = New($"example-{space.Listing.PublicId}-{day:yyyyMMdd}-{i}", space, start, end);
            if (space.Listing.Type == SpaceType.Computers) booking.SpaceName = $"Computer {1 + random.Next(space.Seats)}";
            else booking.People = isRoom ? 2 : 1 + random.Next(3);
            yield return booking;
        }
    }

    /// <summary>An office someone has until the end of next month.</summary>
    Booking Rental(ExampleSpace space, DateOnly today)
    {
        var first = today.AddDays(1 - today.Day);
        var rental = New($"example-{space.Listing.PublicId}-rental", space, first.Midnight(), first.Midnight().AddHours(1));
        rental.Kind = BookingKind.LongTerm;
        rental.ChargedBy = "month";
        rental.Until = CairoTime.ToInstant(first.AddMonths(2).AddDays(-1).Midnight()).ToUniversalTime();
        return rental;
    }

    Booking New(string id, ExampleSpace space, DateTime start, DateTime end) => new()
    {
        Id = id, CustomerId = "example-customer", SpaceType = space.Listing.Type, SpaceName = space.Listing.Name, UpdatedAt = now,
        StartsAt = CairoTime.ToInstant(start).ToUniversalTime(), EndsAt = CairoTime.ToInstant(end).ToUniversalTime(), SessionChanges = [],
    };

    /// <summary>The setup as the workspace app saves it (setup_json.dart): numbers are typed text.</summary>
    static string Setup(ExamplePlace place)
    {
        object[] Of(SpaceType type, string seats) =>
        [
            .. place.Spaces.Where(space => space.Listing.Type == type)
                .Select(space => new Dictionary<string, string> { ["name"] = space.Listing.Name!, [seats] = $"{space.Seats}" }),
        ];
        var computers = place.Spaces.Where(space => space.Listing.Type == SpaceType.Computers).Sum(space => space.Seats);
        return JsonSerializer.Serialize(new Dictionary<string, object>(place.Hours)
        {
            ["workspaceName"] = place.Name,
            ["spaces"] = new
            {
                sharedArea = new { selected = true, sharedAreas = Of(SpaceType.SharedArea, "chairs") },
                rooms = new { selected = true, rooms = Of(SpaceType.Rooms, "seats") },
                privateOffices = new { selected = true, offices = Of(SpaceType.PrivateOffices, "desks") },
                computers = new { selected = computers > 0, computerCount = $"{computers}", computerNaming = "Numbers" },
            },
        });
    }
}
