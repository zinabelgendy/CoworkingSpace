using System.Net;
using System.Text.Json;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Tests.Visitors;

public class PlacesTests(VisitorServer server) : IClassFixture<VisitorServer>
{
    DateTime At(double hour, int days = 1) => server.Today.AddDays(days).Midnight().AddHours(hour);
    string Day(int days = 1) => server.Today.AddDays(days).ToString("yyyy-MM-dd");

    static JsonElement Hit(JsonElement results) => Assert.Single(results.GetProperty("hits").EnumerateArray());

    [Fact]
    public async Task Finds_the_workspace_with_the_space_that_fits_best()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        var hit = Hit(await phone.GetAsync($"search?area={place.Area}"));
        Assert.Equal(place.Id, hit.GetProperty("workspace").Text("id"));
        Assert.Equal("Alex Lab", hit.GetProperty("workspace").Text("name"));
        Assert.Equal(place.Computers, hit.GetProperty("space").Text("id")); // free, and the cheapest
        Assert.Equal("available", hit.GetProperty("status").Text("type"));
        Assert.Equal(3, hit.GetProperty("status").Int("seats"));
        Assert.Equal((3000, "perHour"), (hit.GetProperty("price").Int("amount"), hit.GetProperty("price").Text("unit")));
        Assert.False(hit.Has("meters")); // they didn't say where they are

        // Two hours for five people: the room, with its whole price.
        var visit = Hit(await phone.GetAsync($"search?area={place.Area}&when=days&days={Day()}&from=840&to=960&people=5&kinds=meetingRoom"));
        Assert.Equal((2 * 22000, 1), (visit.GetProperty("price").Int("amount"), visit.GetProperty("price").Int("days")));

        var month = Hit(await phone.GetAsync($"search?area={place.Area}&when=month"));
        Assert.Equal(place.Office, month.GetProperty("space").Text("id"));
        Assert.Equal("perMonth", month.GetProperty("price").Text("unit"));
    }

    [Fact]
    public async Task Says_how_far_it_is_when_they_share_where_they_are()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        var listing = await server.DbAsync(db => db.Listings.AsNoTracking().SingleAsync(l => l.PublicId == place.Id));
        phone.Http.DefaultRequestHeaders.Add("X-Location", FormattableString.Invariant($"{listing.Latitude + 0.01},{listing.Longitude}"));
        Assert.InRange(Hit(await phone.GetAsync($"search?area={place.Area}")).Int("meters")!.Value, 1105, 1120);
        phone.Http.DefaultRequestHeaders.Remove("X-Location");
        phone.Http.DefaultRequestHeaders.Add("X-Location", "nonsense,1000");
        Assert.False(Hit(await phone.GetAsync($"search?area={place.Area}")).Has("meters"));
    }

    [Fact]
    public async Task Someone_who_walks_in_shows_right_away()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        async Task<JsonElement> StatusAsync(string space) =>
            (await phone.GetAsync($"workspaces/{place.Id}/status?when=now")).GetProperty(space);
        Assert.Equal(10, (await StatusAsync(place.Seats)).Int("seats"));
        Assert.False((await StatusAsync(place.Room)).Has("seats")); // a room has no seats to count

        await place.CheckInAsync("v1", "sharedArea", "Main area", At(10, 0), people: 4);
        await place.CheckInAsync("v2", "rooms", "room a", At(9, 0), At(13, 0));
        await place.CheckInAsync("v3", "computers", "Computer 2", At(10, 0));
        Assert.Equal(6, (await StatusAsync(place.Seats)).Int("seats"));
        Assert.Equal(2, (await StatusAsync(place.Computers)).Int("seats"));
        var room = await StatusAsync(place.Room);
        Assert.Equal("freeAt", room.Text("type"));
        Assert.Equal(At(13, 0), room.GetProperty("time").GetDateTime());

        // No end agreed: theirs until closing.
        await place.CheckInAsync("v2", "rooms", "Room A", At(9, 0));
        Assert.Equal("bookedAllDay", (await StatusAsync(place.Room)).Text("type"));
        // Never says who.
        Assert.DoesNotContain("customer", (await phone.GetAsync($"workspaces/{place.Id}/status")).ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Just_before_closing_it_says_when_it_is_free_next_and_not_that_it_is_booked()
    {
        // It is 10:10, and a visit is an hour or more.
        var place = await server.PlaceAsync("\"hoursMode\":\"sameEveryDay\",\"opensAt\":\"09:00\",\"closesAt\":\"10:30\"");
        var phone = await server.PhoneAsync();
        async Task<DateTime> FreeAtAsync()
        {
            var status = (await phone.GetAsync($"workspaces/{place.Id}/status?when=now")).GetProperty(place.Room);
            Assert.Equal("freeAt", status.Text("type"));
            return status.GetProperty("time").GetDateTime();
        }
        var tomorrow = server.Now.Date.AddDays(1);
        Assert.Equal(tomorrow.AddHours(9), await FreeAtAsync());
        await place.BookAsync("b1", "rooms", "Room A", tomorrow.AddHours(9), tomorrow.AddHours(9.5));
        Assert.Equal(tomorrow.AddHours(9.5), await FreeAtAsync());
    }

    [Fact]
    public async Task Bookings_at_the_front_desk_take_the_space_and_cancelled_ones_do_not()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        await place.BookAsync("b1", "rooms", "Room A", At(14), At(16));
        await place.BookAsync("b2", "rooms", "Room A", At(18), At(20), status: "cancelled");
        // Every Tuesday to come, 9 to 11, for a month.
        await place.BookAsync("b3", "rooms", "Room A", At(9), At(11), kind: "longTerm", chargedBy: "visit", until: At(9, 30));
        var times = await phone.GetAsync($"spaces/{place.Room}/times?days={Day()}");
        Assert.Equal((At(9), At(22)), (times.GetProperty("opens").GetDateTime(), times.GetProperty("closes").GetDateTime()));
        var longest = times.GetProperty("starts").EnumerateArray()
            .ToDictionary(start => start.GetProperty("time").GetDateTime(), start => start.Int("longest"));
        Assert.Equal(0, longest[At(9)]);
        Assert.Equal(180, longest[At(11)]);
        Assert.Equal(0, longest[At(14)]);
        Assert.Equal(360, longest[At(16)]);

        var then = await phone.GetAsync($"workspaces/{place.Id}/status?when=days&days={Day()}&from=900&to=960");
        Assert.Equal("bookedAtThatTime", then.GetProperty(place.Room).Text("type"));
        Assert.Equal(10, then.GetProperty(place.Seats).Int("seats"));
        var days = await phone.GetAsync($"workspaces/{place.Id}/status?when=days&days={Day()}&days={Day(2)}&from=840&to=960");
        Assert.Equal(1, days.GetProperty(place.Room).Int("free"));
        Assert.Equal(Day(), days.GetProperty(place.Room).GetProperty("fullDays")[0].GetString());
    }

    [Fact]
    public async Task A_room_rented_by_the_month_says_when_it_is_free_again()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        await place.BookAsync("b1", "privateOffices", "Office 1", At(9, -5), At(17, -5), kind: "longTerm", chargedBy: "month", until: At(9, 10));
        // The next one is agreed already and starts right after.
        await place.BookAsync("b2", "privateOffices", "Office 1", At(9, 11), At(17, 11), kind: "longTerm", chargedBy: "month", until: At(9, 40));
        // A seat rented by the month is one seat less, every day.
        await place.BookAsync("b3", "sharedArea", "Main area", At(9, -5), At(17, -5), kind: "longTerm", chargedBy: "month", until: At(9, 40));
        await place.CheckInAsync("v1", "sharedArea", "Main area", At(10, 0), customer: "c1"); // and there they sit
        var status = await phone.GetAsync($"workspaces/{place.Id}/status");
        Assert.Equal("freeFrom", status.GetProperty(place.Office).Text("type"));
        Assert.Equal(Day(41), status.GetProperty(place.Office).Text("day"));
        Assert.Equal(9, status.GetProperty(place.Seats).Int("seats"));
        var page = await phone.GetAsync($"workspaces/{place.Id}");
        var office = page.GetProperty("spaces").EnumerateArray().Single(space => space.Text("id") == place.Office);
        Assert.Equal(Day(41), office.GetProperty("monthly").Text("freeFrom"));
    }

    [Fact]
    public async Task The_page_of_a_workspace()
    {
        var place = await server.PlaceAsync();
        var page = await (await server.PhoneAsync()).GetAsync($"workspaces/{place.Id}");
        Assert.Equal("12 Fawzy Moaz", page.GetProperty("address").Text("en"));
        Assert.Equal(["fastWifi", "prayerRoom"], page.GetProperty("amenities").EnumerateArray().Select(one => one.GetString()));
        Assert.Equal(7, page.GetProperty("hours").GetProperty("days").GetArrayLength());
        Assert.Equal((540, 1320), (page.GetProperty("hours").GetProperty("days")[0].Int("opens"), page.GetProperty("hours").GetProperty("days")[0].Int("closes")));
        var spaces = page.GetProperty("spaces").EnumerateArray().ToList();
        Assert.Equal(["sharedArea", "meetingRoom", "privateRoom", "computer"], spaces.Select(space => space.Text("kind")));
        Assert.Equal([10, 6, 4, 3], spaces.Select(space => space.Int("capacity")!.Value));
        Assert.Equal(2000, spaces[1].GetProperty("price").Int("extraHourly"));
        Assert.False(spaces[2].Has("price"));
        Assert.Equal(20, spaces[2].GetProperty("monthly").Int("squareMeters"));
    }

    [Fact]
    public async Task Days_have_only_their_common_times_and_closed_days_are_known()
    {
        var place = await server.PlaceAsync(hours: """
            "hoursMode":"perDay","schedule":[{"day":"Tue","isOpen":true,"opensAt":"09:00","closesAt":"22:00"},{"day":"Wed","isOpen":true,"opensAt":"12:00","closesAt":"18:00"}]
            """);
        var phone = await server.PhoneAsync();
        var both = await phone.GetAsync($"spaces/{place.Room}/times?days={Day(7)}&days={Day(8)}");
        Assert.Equal((At(12, 7), At(18, 7)), (both.GetProperty("opens").GetDateTime(), both.GetProperty("closes").GetDateTime()));
        Assert.Equal(At(12, 7), both.GetProperty("starts")[0].GetProperty("time").GetDateTime());
        Assert.False((await phone.GetAsync($"spaces/{place.Room}/times?days={Day(9)}")).Has("opens")); // Thursday: closed

        var month = server.Today.AddMonths(1);
        var closed = (await phone.GetAsync($"spaces/{place.Room}/closed-days?month={month:yyyy-MM-dd}")).EnumerateArray()
            .Select(day => DateOnly.Parse(day.GetString()!)).ToList();
        Assert.DoesNotContain(closed, day => day.DayOfWeek is DayOfWeek.Tuesday or DayOfWeek.Wednesday);
        Assert.Contains(closed, day => day.DayOfWeek == DayOfWeek.Friday);
        // Closed tomorrow's day: says when it opens.
        var thursday = await phone.GetAsync($"workspaces/{place.Id}/status?when=days&days={Day(2)}&from=600&to=720");
        Assert.Equal("opensAt", thursday.GetProperty(place.Room).Text("type"));
    }

    [Fact]
    public async Task An_empty_search_says_what_would_help()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        var filtered = await phone.GetAsync($"search?area={place.Area}&openAllNight=true&amenities=fastWifi");
        Assert.Empty(filtered.GetProperty("hits").EnumerateArray());
        Assert.Equal("removeFilter", filtered.GetProperty("advice").Text("type"));
        Assert.Equal("openAllNight", filtered.GetProperty("advice").Text("filter"));
        Assert.Equal(1, filtered.GetProperty("advice").Int("places"));
        Assert.Single(filtered.GetProperty("others").EnumerateArray());

        await place.BookAsync("b1", "rooms", "Room A", At(9, 0), At(15, 0));
        var now = await phone.GetAsync($"search?area={place.Area}&when=now&kinds=meetingRoom");
        Assert.Empty(now.GetProperty("hits").EnumerateArray());
        Assert.Equal("freeLater", now.GetProperty("advice").Text("type"));
        Assert.Equal(At(15, 0), now.GetProperty("advice").GetProperty("time").GetDateTime());
    }

    [Fact]
    public async Task Filters_by_price()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        Task<JsonElement> Search(string more) => phone.GetAsync($"search?area={place.Area}&{more}");
        Assert.Equal(place.Seats, Hit(await Search("priceFrom=40&priceTo=60")).GetProperty("space").Text("id"));
        Assert.Equal(place.Room, Hit(await Search("unit=perDay&priceFrom=1000&priceTo=2000")).GetProperty("space").Text("id"));
        Assert.Empty((await Search("priceFrom=500")).GetProperty("hits").EnumerateArray());
    }

    [Fact]
    public async Task Suggests_areas_types_and_workspaces_in_both_languages()
    {
        var place = await server.PlaceAsync(name: "Zahraa Hub");
        var phone = await server.PhoneAsync();
        var workspace = Assert.Single((await phone.GetAsync("suggestions?typed=zahr")).EnumerateArray());
        Assert.Equal(place.Id, workspace.GetProperty("workspace").Text("id"));
        var number = place.Area["area-".Length..];
        var area = (await phone.GetAsync($"suggestions?typed={Uri.EscapeDataString($"منطقه{number}")}"))[0];
        Assert.Equal(place.Area, area.GetProperty("area").Text("id"));
        Assert.Equal("meetingRoom", (await phone.GetAsync("suggestions?typed=meeting"))[0].Text("kind"));
        Assert.Equal(0, (await phone.GetAsync("suggestions?typed=%20")).GetArrayLength());
        Assert.Contains((await phone.GetAsync("areas")).EnumerateArray(), one => one.Text("id") == place.Area);
        Assert.Contains((await phone.GetAsync("home")).GetProperty("nearby").EnumerateArray(), one => one.GetProperty("workspace").Text("id") == place.Id);
    }

    [Fact]
    public async Task Hidden_and_blocked_workspaces_are_nowhere()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        async Task IsGoneAsync()
        {
            server.ForgetPlaces();
            Assert.Empty((await phone.GetAsync($"search?area={place.Area}")).GetProperty("hits").EnumerateArray());
            Assert.Equal(HttpStatusCode.NotFound, await phone.StatusAsync(HttpMethod.Get, $"workspaces/{place.Id}"));
            Assert.Equal(HttpStatusCode.NotFound, await phone.StatusAsync(HttpMethod.Get, $"spaces/{place.Room}/times?days={Day()}"));
            Assert.Equal(HttpStatusCode.NotFound, await phone.StatusAsync(HttpMethod.Post, "holds",
                new { spaceId = place.Room, visits = new[] { new { start = At(14), end = At(16) } } }));
        }
        await server.DbAsync(db => db.Workspaces.Where(w => w.Id == place.WorkspaceId).ExecuteUpdateAsync(w => w.SetProperty(x => x.BlockedAt, DateTimeOffset.UtcNow)));
        await IsGoneAsync();
        await server.DbAsync(db => db.Workspaces.Where(w => w.Id == place.WorkspaceId).ExecuteUpdateAsync(w => w.SetProperty(x => x.BlockedAt, (DateTimeOffset?)null)));
        await server.DbAsync(db => db.Listings.Where(l => l.WorkspaceId == place.WorkspaceId).ExecuteUpdateAsync(l => l.SetProperty(x => x.IsPublished, false)));
        await IsGoneAsync();
    }

    [Fact]
    public async Task A_space_the_setup_no_longer_has_is_hidden()
    {
        var place = await server.PlaceAsync();
        await server.DbAsync(db => db.WorkspaceSetups.Where(s => s.WorkspaceId == place.WorkspaceId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Document, x => x.Document.Replace("Room A", "Blue room"))));
        server.ForgetPlaces();
        var page = await (await server.PhoneAsync()).GetAsync($"workspaces/{place.Id}");
        Assert.DoesNotContain(page.GetProperty("spaces").EnumerateArray(), space => space.Text("id") == place.Room);
    }

    [Theory]
    [InlineData("search?when=days")]
    [InlineData("search?when=days&days=2020-01-01&from=600")]
    [InlineData("search?when=days&days=2199-01-01&from=600")]
    [InlineData("search?when=sometimes")]
    [InlineData("search?people=0")]
    [InlineData("search?people=100000")]
    [InlineData("search?kinds=castle")]
    [InlineData("search?priceFrom=-5")]
    [InlineData("search?rating=99")]
    [InlineData("suggestions?typed=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Questions_that_make_no_sense_are_refused(string path) =>
        Assert.Equal(HttpStatusCode.BadRequest, await (await server.PhoneAsync()).StatusAsync(HttpMethod.Get, path));
}
