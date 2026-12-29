using System.Net;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Tests.Visitors;

/// <summary>Every limit answers 429 and says when to try again, and none is in the way of anyone else.</summary>
public class LimitsTests(VisitorServer server) : IClassFixture<VisitorServer>
{
    /// <summary>How many of <paramref name="tries"/> at once are let through; the others have to be told when to come back.</summary>
    static async Task<int> LetThroughAsync(int tries, Func<Task<HttpResponseMessage>> ask)
    {
        var answers = new List<HttpResponseMessage>();
        // In small groups: quick enough that hardly any token comes back meanwhile.
        for (var done = 0; done < tries; done += 25)
            answers.AddRange(await Task.WhenAll(Enumerable.Range(0, Math.Min(25, tries - done)).Select(_ => ask())));
        var refused = answers.Where(answer => answer.StatusCode == HttpStatusCode.TooManyRequests).ToList();
        Assert.NotEmpty(refused);
        Assert.All(refused, answer => Assert.True(answer.Headers.RetryAfter?.Delta >= TimeSpan.FromSeconds(1)));
        return tries - refused.Count;
    }

    [Fact]
    public async Task New_phones_from_one_address()
    {
        var phone = server.Unknown();
        Assert.Equal(60, await LetThroughAsync(70, () => phone.AskAsync(HttpMethod.Post, "session")));
        await server.PhoneAsync(); // another address isn't stopped
    }

    [Fact]
    public async Task Searching()
    {
        var (phone, other) = (await server.PhoneAsync("10.99.0.1"), await server.PhoneAsync("10.99.0.1"));
        // Two a second come back while it runs.
        Assert.InRange(await LetThroughAsync(60, () => phone.AskAsync(HttpMethod.Get, "suggestions?typed=x")), 30, 50);
        // Someone beside them on the same Wi-Fi isn't stopped, nor is the rest of the app.
        Assert.Equal(HttpStatusCode.OK, await other.StatusAsync(HttpMethod.Get, "suggestions?typed=x"));
        Assert.Equal(HttpStatusCode.OK, await phone.StatusAsync(HttpMethod.Get, "bookings"));
    }

    [Fact]
    public async Task Sending_codes_from_one_address()
    {
        var phone = await server.PhoneAsync();
        Assert.Equal(20, await LetThroughAsync(25, () => phone.AskAsync(HttpMethod.Post, "codes", new { phone = VisitorServer.NewNumber() })));
    }

    [Fact]
    public async Task Entering_codes()
    {
        var phone = await server.PhoneAsync();
        var number = VisitorServer.NewNumber();
        Assert.InRange(await LetThroughAsync(30, () => phone.AskAsync(HttpMethod.Post, "codes/check", new { phone = number, code = "000000" })), 20, 21);
    }

    [Fact]
    public async Task Holding_places()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        var start = server.Today.AddDays(1).Midnight().AddHours(14);
        Assert.Equal(10, await LetThroughAsync(15, () => phone.AskAsync(HttpMethod.Post, "holds",
            new { spaceId = place.Room, visits = new[] { new { start, end = start.AddHours(2) } } })));
    }

    [Fact]
    public async Task Booking_free_visits_from_one_address()
    {
        var phone = await server.PhoneAsync();
        Assert.Equal(10, await LetThroughAsync(15, () => phone.AskAsync(HttpMethod.Post, "room-tours",
            new { spaceId = "nothing", start = server.Now, name = "Mona", phone = VisitorServer.NewNumber() })));
    }

    [Fact]
    public async Task Everything_one_phone_asks()
    {
        var (phone, other) = (await server.PhoneAsync("10.99.0.2"), await server.PhoneAsync("10.99.0.2"));
        Assert.InRange(await LetThroughAsync(200, () => phone.AskAsync(HttpMethod.Get, "me")), 120, 160);
        Assert.Equal(HttpStatusCode.OK, await other.StatusAsync(HttpMethod.Get, "me"));
    }

    [Fact]
    public async Task A_flood_from_one_address_does_not_reach_the_workspace_app()
    {
        var place = await server.PlaceAsync();
        var address = Assert.Single(place.Desk.DefaultRequestHeaders.GetValues(TestAddress.Header));
        var flood = server.Unknown(address); // a visitor on the workspace's own Wi-Fi
        Assert.InRange(await LetThroughAsync(1200, () => flood.AskAsync(HttpMethod.Get, "me")), 600, 1000);
        // The owner on the same address, signed in or not, has their own limit.
        Assert.Equal(HttpStatusCode.OK, (await place.Desk.GetAsync("api/sync")).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await flood.Http.GetAsync("api/plans")).StatusCode);
    }
}

/// <summary>Codes for everyone together stop at a number, so no bill can run away. Has a database of its own to count in.</summary>
public class FewCodesServer : VisitorServer
{
    protected override string Database => "FlatseatVisitorTestsCodes";
    protected override Dictionary<string, string> Settings => new() { ["Visitors:CodesPerDay"] = "6" };
}

public class FewCodesTests(FewCodesServer server) : IClassFixture<FewCodesServer>
{
    [Fact]
    public async Task All_codes_of_a_day_together_stop_at_a_number()
    {
        var phone = await server.PhoneAsync();
        Task<HttpStatusCode> SendAsync() => phone.StatusAsync(HttpMethod.Post, "codes", new { phone = VisitorServer.NewNumber() });
        for (var i = 0; i < 6; i++) Assert.Equal(HttpStatusCode.OK, await SendAsync());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await SendAsync());
        server.Clock.Advance(TimeSpan.FromDays(1).Add(TimeSpan.FromSeconds(1)));
        Assert.Equal(HttpStatusCode.OK, await SendAsync());
    }
}
