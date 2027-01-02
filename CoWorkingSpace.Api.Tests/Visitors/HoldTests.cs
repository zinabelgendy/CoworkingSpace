using System.Net;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Tests.Visitors;

public class HoldTests(VisitorServer server) : IClassFixture<VisitorServer>
{
    DateTime At(double hour, int days = 1) => server.Today.AddDays(days).Midnight().AddHours(hour);

    [Fact]
    public async Task Fifty_people_want_one_room_and_exactly_one_gets_it()
    {
        var place = await server.PlaceAsync();
        var phones = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => server.PhoneAsync()));
        var answers = await Task.WhenAll(phones.Select(phone => phone.HoldAsync(place.Room, At(14), 2)));
        Assert.Single(answers, answer => answer.Text("answer") == "held");
        Assert.Equal(49, answers.Count(answer => answer.Text("answer") == "taken"));
    }

    [Fact]
    public async Task Fifty_people_want_ten_seats_and_exactly_ten_get_one()
    {
        var place = await server.PlaceAsync();
        var phones = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => server.PhoneAsync()));
        var answers = await Task.WhenAll(phones.Select(phone => phone.HoldAsync(place.Seats, At(14), 2)));
        Assert.Equal(10, answers.Count(answer => answer.Text("answer") == "held"));
    }

    [Fact]
    public async Task Ten_people_want_three_computers_and_each_gets_their_own()
    {
        var place = await server.PlaceAsync();
        var phones = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => server.PhoneAsync()));
        var answers = await Task.WhenAll(phones.Select(phone => phone.HoldAsync(place.Computers, At(14), 1)));
        Assert.Equal(3, answers.Count(answer => answer.Text("answer") == "held"));
        var ids = answers.Where(answer => answer.Has("id")).Select(answer => answer.GetProperty("id").GetGuid()).ToList();
        var units = await server.DbAsync(db => Task.FromResult(
            db.Holds.Where(hold => ids.Contains(hold.Id)).SelectMany(hold => hold.Times).ToList().SelectMany(time => time.Units).ToList()));
        Assert.Equal(3, units.Distinct().Count());
    }

    [Fact]
    public async Task A_hold_keeps_others_out_for_ten_minutes()
    {
        var place = await server.PlaceAsync();
        var (mona, ali) = (await server.PhoneAsync(), await server.PhoneAsync());
        var held = await mona.HoldAsync(place.Room, At(14), 2, people: 5);
        Assert.Equal("held", held.Text("answer"));
        Assert.Equal(600, held.Int("secondsLeft"));
        Assert.Equal(2 * 22000, held.Int("price")); // 200 pounds, and 20 for the fifth person
        Assert.Equal(At(14).AddDays(-1), held.GetProperty("refundUntil").GetDateTime());
        Assert.Equal(At(14), held.GetProperty("visits")[0].GetProperty("start").GetDateTime());

        var refused = await ali.HoldAsync(place.Room, At(14.5), 1);
        Assert.Equal("taken", refused.Text("answer"));
        Assert.Equal(At(13), refused.GetProperty("closest").GetProperty("start").GetDateTime());

        // Still theirs right before paying, and only they can ask.
        var id = held.GetProperty("id").GetGuid();
        Assert.Equal("held", (await mona.GetAsync($"holds/{id}")).Text("answer"));
        Assert.Equal(HttpStatusCode.NotFound, await ali.StatusAsync(HttpMethod.Get, $"holds/{id}"));
        await ali.DeleteAsync($"holds/{id}"); // not theirs: nothing happens
        Assert.Equal("held", (await mona.GetAsync($"holds/{id}")).Text("answer"));

        server.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal("ended", (await mona.GetAsync($"holds/{id}")).Text("answer"));
        Assert.Equal("held", (await ali.HoldAsync(place.Room, At(14.5), 1)).Text("answer"));
        // Now someone else has it.
        Assert.Equal("taken", (await mona.GetAsync($"holds/{id}")).Text("answer"));
        await mona.DeleteAsync($"holds/{id}");
        Assert.Equal(HttpStatusCode.NotFound, await mona.StatusAsync(HttpMethod.Get, $"holds/{id}"));
    }

    [Fact]
    public async Task Letting_go_or_holding_something_else_frees_the_place()
    {
        var place = await server.PlaceAsync();
        var (mona, ali) = (await server.PhoneAsync(), await server.PhoneAsync());
        await mona.HoldAsync(place.Room, At(14), 2);
        // Their own hold isn't in their way, and a new one ends it.
        var second = await mona.HoldAsync(place.Room, At(15), 2);
        Assert.Equal("held", second.Text("answer"));
        Assert.Equal("held", (await ali.HoldAsync(place.Room, At(14), 1)).Text("answer"));
        await mona.DeleteAsync($"holds/{second.GetProperty("id").GetGuid()}");
        Assert.Equal("held", (await ali.HoldAsync(place.Room, At(15), 1)).Text("answer"));
    }

    [Fact]
    public async Task The_front_desk_can_give_a_held_place_away_and_the_phone_hears_it_before_paying()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        var held = await phone.HoldAsync(place.Room, At(14), 2);
        await place.BookAsync("b1", "rooms", "Room A", At(14), At(16));
        var check = await phone.GetAsync($"holds/{held.GetProperty("id").GetGuid()}");
        Assert.Equal("taken", check.Text("answer"));
        Assert.Equal(At(12), check.GetProperty("closest").GetProperty("start").GetDateTime());
    }

    [Fact]
    public async Task Several_days_are_held_together_or_not_at_all()
    {
        var place = await server.PlaceAsync();
        await place.BookAsync("b1", "rooms", "Room A", At(14, 2), At(16, 2));
        var phone = await server.PhoneAsync();
        object Days(params int[] days) => new
        {
            spaceId = place.Room, visits = days.Select(day => new { start = At(14, day), end = At(16, day) }),
        };
        Assert.Equal("taken", (await phone.PostAsync("holds", Days(1, 2, 3))).Text("answer"));
        var held = await phone.PostAsync("holds", Days(1, 3));
        Assert.Equal("held", held.Text("answer"));
        Assert.Equal(2 * 2 * 20000, held.Int("price"));
    }

    [Theory]
    [InlineData(14, 0.5, 1)]  // too short
    [InlineData(14, 2, 7)]    // too many people for the room
    [InlineData(14, 2, 0)]
    [InlineData(14, -2, 1)]
    public async Task What_makes_no_sense_is_refused(double from, double hours, int people)
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        Assert.Equal(HttpStatusCode.BadRequest, await phone.StatusAsync(HttpMethod.Post, "holds", new
        {
            spaceId = place.Room, people, visits = new[] { new { start = At(from), end = At(from).AddHours(hours) } },
        }));
    }

    [Fact]
    public async Task Only_real_times_in_the_next_three_months_of_a_real_space()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        Task<HttpStatusCode> Ask(string space, object start, object end) =>
            phone.StatusAsync(HttpMethod.Post, "holds", new { spaceId = space, visits = new[] { new { start, end } } });
        Assert.Equal(HttpStatusCode.BadRequest, await Ask(place.Room, At(14, 120), At(16, 120)));
        Assert.Equal(HttpStatusCode.BadRequest, await Ask(place.Office, At(14), At(16))); // agreed at the workspace
        Assert.Equal(HttpStatusCode.NotFound, await Ask("nothing", At(14), At(16)));
        // Another moment than the clock in Cairo shows: refused, not guessed.
        Assert.Equal(HttpStatusCode.BadRequest, await Ask(place.Room, $"{At(14):s}Z", $"{At(16):s}Z"));
        Assert.Equal(HttpStatusCode.BadRequest, await phone.StatusAsync(HttpMethod.Post, "holds", new { spaceId = place.Room }));
        // Over or closed: a normal answer.
        Assert.Equal("taken", (await phone.HoldAsync(place.Room, At(9, 0), 1)).Text("answer"));
        Assert.Equal("taken", (await phone.HoldAsync(place.Room, At(21.5), 1)).Text("answer"));
    }
}
