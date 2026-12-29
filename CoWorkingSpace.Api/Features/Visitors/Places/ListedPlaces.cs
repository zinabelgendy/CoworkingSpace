using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>
/// Every place visitors can find. They change a few times a day and are read
/// all the time, so they are kept in memory for a minute. What is free is
/// never kept: see <see cref="Occupancy"/>.
/// </summary>
public class ListedPlaces(AppDbContext db, IMemoryCache cache)
{
    const string Key = "visitor-places";
    const string AreasKey = "visitor-areas";
    static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(1);

    public async Task<IReadOnlyList<ListedPlace>> AllAsync(CancellationToken ct) =>
        await cache.GetOrCreateAsync(Key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = KeepFor;
            return await LoadAsync(null, ct);
        }) ?? [];

    /// <summary>Every area and landmark, also the ones without a place yet.</summary>
    public async Task<IReadOnlyList<SearchArea>> AreasAsync(CancellationToken ct) =>
        await cache.GetOrCreateAsync(AreasKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = KeepFor;
            return await db.SearchAreas.AsNoTracking().OrderBy(area => area.Id).ToListAsync(ct);
        }) ?? [];

    public async Task<ListedPlace?> FindAsync(string id, CancellationToken ct) =>
        (await AllAsync(ct)).FirstOrDefault(place => place.Id == id);

    /// <summary>A space by the id the app has, with its workspace.</summary>
    public async Task<(ListedPlace Place, ListedSpace Space)?> FindSpaceAsync(string spaceId, CancellationToken ct) =>
        SpaceIn(await AllAsync(ct), spaceId);

    /// <summary>
    /// The same straight from the database, for booking: hours or prices
    /// changed a moment ago count.
    /// </summary>
    public async Task<(ListedPlace Place, ListedSpace Space)?> FindSpaceNowAsync(string spaceId, CancellationToken ct)
    {
        var workspaceId = await db.SpaceListings.AsNoTracking().Where(s => s.PublicId == spaceId)
            .Select(s => (int?)s.WorkspaceId).FirstOrDefaultAsync(ct);
        return workspaceId is null ? null : SpaceIn(await LoadAsync(workspaceId, ct), spaceId);
    }

    static (ListedPlace, ListedSpace)? SpaceIn(IReadOnlyList<ListedPlace> places, string spaceId)
    {
        foreach (var place in places)
            foreach (var space in place.Spaces)
                if (space.Id == spaceId) return (place, space);
        return null;
    }

    async Task<IReadOnlyList<ListedPlace>> LoadAsync(int? only, CancellationToken ct)
    {
        // A blocked workspace, or a branch of one, isn't shown.
        var rows = await (
            from listing in db.Listings.AsNoTracking()
            join workspace in db.Workspaces.AsNoTracking() on listing.WorkspaceId equals workspace.Id
            join setup in db.WorkspaceSetups.AsNoTracking() on listing.WorkspaceId equals setup.WorkspaceId
            join area in db.SearchAreas.AsNoTracking() on listing.AreaId equals area.Id
            where listing.IsPublished && (only == null || listing.WorkspaceId == only)
                && workspace.BlockedAt == null
                && !db.Workspaces.Any(main => main.Id == workspace.MainWorkspaceId && main.BlockedAt != null)
            orderby listing.WorkspaceId
            select new { listing, workspace.Name, area, setup.Document }).ToListAsync(ct);

        var ids = rows.Select(r => r.listing.WorkspaceId).ToList();
        var spaces = (await db.SpaceListings.AsNoTracking().Where(s => ids.Contains(s.WorkspaceId)).ToListAsync(ct))
            .ToLookup(s => s.WorkspaceId);

        return [.. rows.Select(r => Show(
            r.listing, r.Name, r.area, WorkspaceSetupReader.Read(r.Document),
            spaces[r.listing.WorkspaceId].OrderBy(s => s.Position).ThenBy(s => s.Id)))
            .Where(place => place.Spaces.Count > 0)];
    }

    static ListedPlace Show(
        Listing listing, string name, SearchArea area, WorkspaceSetupInfo setup, IEnumerable<SpaceListing> spaces) => new(
        listing.WorkspaceId, listing.PublicId,
        // The setup is newer: the name can be changed there later.
        string.IsNullOrWhiteSpace(setup.Name) ? name : setup.Name.Trim(),
        area, listing.Address, listing.Landmark, listing.About,
        new GeoPoint(listing.Latitude, listing.Longitude), listing.Phone, listing.IsPopular,
        setup.Hours, listing.Amenities, listing.HouseRules,
        [.. setup.Units[SpaceType.SharedArea].Select(area => area.Name)],
        [.. spaces.Select(space => Show(space, setup)).OfType<ListedSpace>()]);

    /// <summary>Null when the setup no longer has this space, or its price is missing: not shown.</summary>
    static ListedSpace? Show(SpaceListing space, WorkspaceSetupInfo setup)
    {
        if (!setup.Units.TryGetValue(space.Type, out var all)) return null;
        var units = space.Name is null
            ? all
            : [.. all.Where(unit => IsSame(unit.Name, space.Name)).Take(1)];
        if (units.Sum(unit => unit.Seats) <= 0) return null;

        var monthly = space.MonthlyPrice is { } month ? new MonthlyPlan(month, space.SquareMeters) : null;
        var price = space.HourlyPrice is { } hour
            ? space.Kind.IsRoom()
                ? new SpacePrice(hour, false, space.PeopleIncluded, Math.Max(1, space.EveryPeople), space.ExtraHourlyPrice)
                : new SpacePrice(hour, IsPerPerson: true)
            : null;
        if (space.Kind.IsMonthly() ? monthly is null : price is null) return null;

        return new(
            space.Id, space.PublicId, space.Type, space.Kind, space.Name ?? "Computers", units.Sum(unit => unit.Seats),
            space.Kind.IsMonthly() ? null : price, space.Kind.IsMonthly() ? monthly : null, space.Amenities, units);
    }

    /// <summary>Spaces are matched by name the way the workspace app does it.</summary>
    public static bool IsSame(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
