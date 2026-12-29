using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>A workspace as visitors see it: its listing and its own setup put together.</summary>
/// <param name="SharedAreas">All of its shared areas, also the ones that aren't listed.</param>
public sealed record ListedPlace(
    int WorkspaceId,
    string Id,
    string Name,
    SearchArea Area,
    LocalText Address,
    LocalText Landmark,
    LocalText About,
    GeoPoint Location,
    string Phone,
    bool IsPopular,
    OpeningWeek Hours,
    IReadOnlyList<Amenity> Amenities,
    IReadOnlyList<LocalText> HouseRules,
    IReadOnlyList<string> SharedAreas,
    IReadOnlyList<ListedSpace> Spaces)
{
    /// <summary>Close enough to <paramref name="area"/> to be found there.</summary>
    public bool IsNear(SearchArea area) =>
        new GeoPoint(area.Latitude, area.Longitude).MetersTo(Location) <= VisitorRules.NearAreaMeters;
}

/// <summary>A space visitors can find, with what it costs in the app.</summary>
/// <param name="ListingId">The row to lock while someone books it.</param>
/// <param name="Id">What the app knows it by.</param>
/// <param name="Capacity">Seats, computers, or the most people a room holds.</param>
/// <param name="Price">Null for a private room, which has a <paramref name="Monthly"/> price.</param>
/// <param name="Units">What has a calendar of its own: the room, the area, or each computer.</param>
public sealed record ListedSpace(
    int ListingId,
    string Id,
    SpaceType Type,
    VisitorSpaceKind Kind,
    string Name,
    int Capacity,
    SpacePrice? Price,
    MonthlyPlan? Monthly,
    IReadOnlyList<Amenity> Amenities,
    IReadOnlyList<SpaceUnit> Units);

public sealed record MonthlyPlan(int Price, int? SquareMeters);
