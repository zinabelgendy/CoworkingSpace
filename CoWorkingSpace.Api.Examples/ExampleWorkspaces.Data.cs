using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Entities;

namespace CoWorkingSpace.Api.Examples;

/// <summary>
/// The places themselves: the names and prices of the design, as in the
/// visitor app's own sample data. Addresses and phone numbers are made up.
/// Their ids are fixed, so a fresh database has the same ones.
/// </summary>
sealed partial class ExampleWorkspaces
{
    /// <summary>The private room that isn't free yet.</summary>
    const string RentedOffice = "daftar-room";

    static readonly SearchArea[] Areas =
    [
        new() { Id = "fleming", Name = new("Fleming", "فلمنج"), Latitude = 31.2394, Longitude = 29.9660 },
        new() { Id = "smouha", Name = new("Smouha", "سموحة"), Latitude = 31.2156, Longitude = 29.9430 },
        new() { Id = "sidi-gaber", Name = new("Sidi Gaber", "سيدي جابر"), Latitude = 31.2190, Longitude = 29.9420 },
        new() { Id = "maadi", Name = new("Maadi", "المعادي"), Latitude = 29.9602, Longitude = 31.2569 },
        new()
        {
            Id = "fleming-tram", Name = new("Fleming tram station", "محطة ترام فلمنج"),
            Latitude = 31.2399, Longitude = 29.9668, IsLandmark = true,
        },
    ];

    public static readonly IReadOnlyList<ExamplePlace> All =
    [
        new("Alex Lab Coworking Space", Week("09:00", "02:00", friday: ("13:00", "02:00")), new()
        {
            PublicId = "alex-lab", IsPopular = true, AreaId = "fleming", Latitude = 31.2401, Longitude = 29.9655, Phone = "01000000000",
            Address = new("12 Example Street, Fleming, Alexandria", "12 شارع المثال، فلمنج، الإسكندرية"),
            Landmark = new("Two minutes from Fleming tram station", "دقيقتين من محطة ترام فلمنج"),
            About = new("A calm place to study and work, two minutes from the tram. Students, freelancers and small teams share it every day."),
            Amenities =
            [
                Amenity.FastWifi, Amenity.ElectricityGenerator, Amenity.QuietArea, Amenity.FreeCoffeeAndTea, Amenity.FreeParking,
                Amenity.AirConditioning, Amenity.PowerAtEverySeat, Amenity.PrayerRoom, Amenity.Lockers, Amenity.Kitchen,
                Amenity.Projector, Amenity.Whiteboard, Amenity.VideoConferencing, Amenity.Printer,
            ],
            HouseRules = [new("Keep it quiet in the shared area"), new("Take calls in a meeting room or outside"), new("No smoking inside")],
        },
        [
            new(40, new()
            {
                PublicId = "alex-shared", Type = SpaceType.SharedArea, Kind = VisitorSpaceKind.SharedArea, Name = "Shared area", HourlyPrice = 50_00,
                Amenities = [Amenity.PowerAtEverySeat, Amenity.FastWifi, Amenity.QuietArea, Amenity.FreeCoffeeAndTea],
            }),
            new(8, new()
            {
                PublicId = "alex-meet-1", Type = SpaceType.Rooms, Kind = VisitorSpaceKind.MeetingRoom, Name = "Meeting room 1", HourlyPrice = 150_00,
                PeopleIncluded = 2, EveryPeople = 2, ExtraHourlyPrice = 50_00,
                Amenities = [Amenity.Projector, Amenity.Whiteboard, Amenity.VideoConferencing, Amenity.AirConditioning],
            }),
            new(4, new()
            {
                PublicId = "alex-meet-2", Type = SpaceType.Rooms, Kind = VisitorSpaceKind.MeetingRoom, Name = "Meeting room 2", HourlyPrice = 100_00,
                Amenities = [Amenity.Projector, Amenity.Whiteboard, Amenity.VideoConferencing, Amenity.AirConditioning],
            }),
            new(12, new()
            {
                PublicId = "alex-meet-3", Type = SpaceType.Rooms, Kind = VisitorSpaceKind.MeetingRoom, Name = "Meeting room 3", HourlyPrice = 250_00,
                Amenities = [Amenity.Projector, Amenity.AirConditioning],
            }),
            new(6, new()
            {
                PublicId = "alex-room-1", Type = SpaceType.PrivateOffices, Kind = VisitorSpaceKind.PrivateRoom, Name = "Private room 1",
                MonthlyPrice = 6000_00, SquareMeters = 18,
                Amenities = [Amenity.FastWifi, Amenity.Whiteboard, Amenity.Lockers, Amenity.AirConditioning],
            }),
            new(3, new()
            {
                PublicId = "alex-room-2", Type = SpaceType.PrivateOffices, Kind = VisitorSpaceKind.PrivateRoom, Name = "Private room 2",
                MonthlyPrice = 3500_00, SquareMeters = 10, Amenities = [Amenity.FastWifi, Amenity.AirConditioning],
            }),
        ]),
        new("United Stations", new() { ["hoursMode"] = "twentyFourHours" }, new()
        {
            PublicId = "united", IsPopular = true, AreaId = "fleming", Latitude = 31.2378, Longitude = 29.9671, Phone = "01100000000",
            Address = new("5 Sample Square, Fleming, Alexandria", "5 ميدان العينة، فلمنج، الإسكندرية"),
            Landmark = new("Beside the pharmacy", "جنب الصيدلية"),
            About = new("Open all night, with a big room for events."),
            Amenities =
                [Amenity.FastWifi, Amenity.Cafe, Amenity.AirConditioning, Amenity.ElectricityGenerator, Amenity.Printer, Amenity.Rooftop],
            HouseRules = [new("No smoking inside")],
        },
        [
            new(24, new()
            {
                PublicId = "united-area", Type = SpaceType.SharedArea, Kind = VisitorSpaceKind.SharedArea, Name = "Shared area", HourlyPrice = 90_00,
                Amenities = [Amenity.FastWifi, Amenity.Cafe],
            }),
            new(8, new()
            {
                PublicId = "united-pcs", Type = SpaceType.Computers, Kind = VisitorSpaceKind.Computer, HourlyPrice = 60_00,
                Amenities = [Amenity.FastWifi, Amenity.Printer],
            }),
            new(60, new()
            {
                PublicId = "united-hall", Type = SpaceType.Rooms, Kind = VisitorSpaceKind.EventHall, Name = "Event hall", HourlyPrice = 700_00,
                Amenities = [Amenity.Projector, Amenity.AirConditioning],
            }),
            // Its size isn't known: owners may leave it out.
            new(8, new()
            {
                PublicId = "united-room", Type = SpaceType.PrivateOffices, Kind = VisitorSpaceKind.PrivateRoom, Name = "Private room",
                MonthlyPrice = 8000_00, Amenities = [Amenity.FastWifi, Amenity.AirConditioning],
            }),
        ]),
        new("ESpaces", Week("10:00", "23:00", friday: null), new()
        {
            PublicId = "espaces", AreaId = "smouha", Latitude = 31.2166, Longitude = 29.9441, Phone = "01200000000",
            Address = new("30 Test Road, Smouha, Alexandria", "30 طريق الاختبار، سموحة، الإسكندرية"),
            Landmark = new("Above the bookshop", "فوق المكتبة"),
            About = new("Bright rooms for small teams."),
            Amenities = [Amenity.FastWifi, Amenity.QuietArea, Amenity.FreeParking, Amenity.Whiteboard],
        },
        [
            new(16, new()
            {
                PublicId = "espaces-area", Type = SpaceType.SharedArea, Kind = VisitorSpaceKind.SharedArea, Name = "Shared area", HourlyPrice = 40_00,
                Amenities = [Amenity.FastWifi, Amenity.QuietArea],
            }),
            new(6, new()
            {
                PublicId = "espaces-meet", Type = SpaceType.Rooms, Kind = VisitorSpaceKind.MeetingRoom, Name = "Meeting room", HourlyPrice = 120_00,
                Amenities = [Amenity.Whiteboard],
            }),
        ]),
        new("Daftar House", Week("08:00", "00:00", friday: ("08:00", "00:00")), new()
        {
            PublicId = "daftar", IsPopular = true, AreaId = "maadi", Latitude = 29.9611, Longitude = 31.2580, Phone = "01500000000",
            Address = new("9 Example Road, Maadi, Cairo", "9 طريق المثال، المعادي، القاهرة"),
            Landmark = new("Facing the metro", "قدام المترو"),
            About = new("A house with a garden, made for long days."),
            Amenities = [Amenity.FastWifi, Amenity.Garden, Amenity.Cafe, Amenity.WomenOnlyArea],
        },
        [
            new(30, new()
            {
                PublicId = "daftar-area", Type = SpaceType.SharedArea, Kind = VisitorSpaceKind.SharedArea, Name = "Shared area", HourlyPrice = 55_00,
                Amenities = [Amenity.FastWifi, Amenity.Garden],
            }),
            new(4, new()
            {
                PublicId = RentedOffice, Type = SpaceType.PrivateOffices, Kind = VisitorSpaceKind.PrivateRoom, Name = "Garden room",
                MonthlyPrice = 5000_00, SquareMeters = 14, Amenities = [Amenity.FastWifi, Amenity.Garden],
            }),
        ]),
    ];

    /// <summary>The same hours every day, but on Friday. Closed then when <paramref name="friday"/> is null.</summary>
    static Dictionary<string, object> Week(string opens, string closes, (string Opens, string Closes)? friday) => new()
    {
        ["hoursMode"] = "perDay",
        ["schedule"] = new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" }.Select(day => new
        {
            day,
            isOpen = day != "Fri" || friday is not null,
            opensAt = day == "Fri" && friday is { } f ? f.Opens : opens,
            closesAt = day == "Fri" && friday is { } g ? g.Closes : closes,
        }).ToArray(),
    };
}
