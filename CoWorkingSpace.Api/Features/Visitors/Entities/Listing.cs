using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Visitors.Entities;

/// <summary>The types of space visitors know. The names are the visitor app's.</summary>
[JsonConverter(typeof(CamelEnumConverter<VisitorSpaceKind>))]
public enum VisitorSpaceKind { SharedArea, MeetingRoom, PrivateRoom, Computer, EventHall }

public static class VisitorSpaceKinds
{
    /// <summary>Rooms are booked whole; the others seat by seat.</summary>
    public static bool IsRoom(this VisitorSpaceKind kind) =>
        kind is VisitorSpaceKind.MeetingRoom or VisitorSpaceKind.PrivateRoom or VisitorSpaceKind.EventHall;

    /// <summary>Agreed and paid at the workspace; the app books a free visit to see it (rule 10.1).</summary>
    public static bool IsMonthly(this VisitorSpaceKind kind) => kind == VisitorSpaceKind.PrivateRoom;
}

/// <summary>Something a workspace or a space has. The names are the visitor app's.</summary>
[JsonConverter(typeof(CamelEnumConverter<Amenity>))]
public enum Amenity
{
    FastWifi, ElectricityGenerator, QuietArea, AirConditioning, PowerAtEverySeat, PrayerRoom, Lockers, WomenOnlyArea,
    FreeCoffeeAndTea, Cafe, Kitchen,
    Projector, Whiteboard, VideoConferencing, Printer, PhoneBooth,
    FreeParking, BikeParking, Garden, Rooftop,
}

/// <summary>Words in both languages. Arabic is left out when it is the same.</summary>
public sealed record LocalText([property: MaxLength(500)] string En, [property: MaxLength(500)] string? Ar = null);

/// <summary>
/// A workspace in the visitor app: what the front desk doesn't know about it.
/// Its name, opening hours, spaces and seats are not here: they stay in the
/// workspace's own setup, so they can never be two different things.
/// </summary>
public class Listing
{
    /// <summary>The workspace, and the key: each is listed once.</summary>
    public int WorkspaceId { get; set; }

    /// <summary>What the app knows it by. Never changes, as it can be shared.</summary>
    [MaxLength(RandomId.Length)] public string PublicId { get; set; } = RandomId.New();

    /// <summary>Visitors see it. Off for every new one.</summary>
    public bool IsPublished { get; set; }
    /// <summary>Shown under Popular on Home.</summary>
    public bool IsPopular { get; set; }

    [MaxLength(60)] public string AreaId { get; set; } = "";
    public LocalText Address { get; set; } = new("");
    /// <summary>How people find the place, such as "Two minutes from the tram".</summary>
    public LocalText Landmark { get; set; } = new("");
    public LocalText About { get; set; } = new("");
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    /// <summary>The number visitors can call. Not the owner's own, which only Flatseat sees.</summary>
    [MaxLength(32)] public string Phone { get; set; } = "";

    public List<Amenity> Amenities { get; set; } = [];
    public List<LocalText> HouseRules { get; set; } = [];

    public List<SpaceListing> Spaces { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A space in the visitor app, and what it costs there.</summary>
public class SpaceListing
{
    public int Id { get; set; }
    public int WorkspaceId { get; set; }
    [MaxLength(RandomId.Length)] public string PublicId { get; set; } = RandomId.New();

    /// <summary>
    /// Which space of the setup this is, as bookings and visits name it. A
    /// name the setup no longer has hides the space from visitors: better
    /// hidden than booked twice.
    /// </summary>
    public SpaceType Type { get; set; }
    /// <summary>Null for all of the workspace's computers together.</summary>
    [MaxLength(120)] public string? Name { get; set; }

    public VisitorSpaceKind Kind { get; set; }
    public int Position { get; set; }

    // What it costs in the app, in piastres. Hourly for everything but a
    // private room, which has a monthly price.
    public int? HourlyPrice { get; set; }
    public int? PeopleIncluded { get; set; }
    public int EveryPeople { get; set; } = 1;
    public int ExtraHourlyPrice { get; set; }
    public int? MonthlyPrice { get; set; }
    public int? SquareMeters { get; set; }

    public List<Amenity> Amenities { get; set; } = [];
}

/// <summary>An area or a landmark visitors can search, kept by Flatseat.</summary>
public class SearchArea
{
    /// <summary>"sidi-gaber"</summary>
    [MaxLength(60)] public string Id { get; set; } = "";
    public LocalText Name { get; set; } = new("");
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public bool IsLandmark { get; set; }
}
