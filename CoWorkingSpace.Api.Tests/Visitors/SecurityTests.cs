using System.Net;
using Microsoft.AspNetCore.Http;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Visitors.Account;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoWorkingSpace.Api.Tests.Visitors;

public partial class SecurityTests(VisitorServer server) : IClassFixture<VisitorServer>
{
    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Blank();

    /// <summary>Every address of the server, with something in its blanks.</summary>
    static List<(string Method, string Path, Endpoint Endpoint)> Addresses(IServiceProvider services) =>
        [.. services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
            .SelectMany(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(method =>
                (method, Blank().Replace(endpoint.RoutePattern.RawText!, blank =>
                    blank.Value.Contains("guid") ? Guid.NewGuid().ToString() : "1"), (Endpoint)endpoint)))];

    static bool IsVisitors(string path) => path.StartsWith("api/visitor/");

    static async Task<HttpStatusCode> AskAsync(HttpClient http, string method, string path)
    {
        var request = new HttpRequestMessage(new(method), path);
        if (method is not ("GET" or "DELETE")) request.Content = JsonContent.Create(new { });
        return (await http.SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task Without_a_token_or_with_a_wrong_one_everything_is_closed()
    {
        var addresses = Addresses(server.Services).Where(one => IsVisitors(one.Path)).ToList();
        Assert.True(addresses.Count >= 28, $"{addresses.Count} addresses");
        var nobody = server.Unknown();
        var guessing = server.Unknown();
        guessing.Http.DefaultRequestHeaders.Authorization = new("Visitor", "fsv_" + new string('A', 43));
        foreach (var (method, path, _) in addresses.Where(one => one.Path != "api/visitor/v1/session" || one.Method != "POST"))
        {
            Assert.Equal((path, HttpStatusCode.Unauthorized), (path, await AskAsync(nobody.Http, method, path)));
            Assert.Equal((path, HttpStatusCode.Unauthorized), (path, await AskAsync(guessing.Http, method, path)));
        }
    }

    [Fact]
    public async Task The_login_of_an_owner_opens_nothing_of_the_visitor_app()
    {
        var place = await server.PlaceAsync();
        Assert.Equal(HttpStatusCode.OK, await AskAsync(place.Desk, "GET", "api/sync"));
        var asVisitor = server.Unknown();
        asVisitor.Http.DefaultRequestHeaders.Authorization = new("Visitor", place.Desk.DefaultRequestHeaders.Authorization!.Parameter);
        var withCookie = server.Unknown();
        withCookie.Http.DefaultRequestHeaders.Add("Cookie", $"gridos_session={place.Desk.DefaultRequestHeaders.Authorization!.Parameter}");
        foreach (var path in new[] { "me", "bookings", "home", "saved", "messages" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await AskAsync(place.Desk, "GET", $"api/visitor/v1/{path}"));
            Assert.Equal(HttpStatusCode.Unauthorized, await AskAsync(asVisitor.Http, "GET", $"api/visitor/v1/{path}"));
            Assert.Equal(HttpStatusCode.Unauthorized, await AskAsync(withCookie.Http, "GET", $"api/visitor/v1/{path}"));
        }
    }

    [Fact]
    public async Task The_token_of_a_visitor_opens_nothing_of_a_workspace()
    {
        var phone = await server.SignedInAsync(VisitorServer.NewNumber());
        var bearer = server.Unknown();
        bearer.Http.DefaultRequestHeaders.Authorization = new("Bearer", phone.Http.DefaultRequestHeaders.Authorization!.Parameter);
        var closed = Addresses(server.Services)
            .Where(one => !IsVisitors(one.Path) && one.Endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null
                && one.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null).ToList();
        Assert.True(closed.Count > 50, $"{closed.Count} addresses");
        // In parts, each from its own address: the limit for unknown callers is 60 at once.
        await Task.WhenAll(closed.Chunk(25).Select(async some =>
        {
            foreach (var token in new[] { phone.Http.DefaultRequestHeaders.Authorization, bearer.Http.DefaultRequestHeaders.Authorization })
            {
                var http = server.Unknown().Http;
                http.DefaultRequestHeaders.Authorization = token;
                foreach (var (method, path, _) in some)
                    Assert.Equal((method, path, HttpStatusCode.Unauthorized), (method, path, await AskAsync(http, method, path)));
            }
        }));
    }

    [Fact]
    public void Every_address_of_the_visitor_app_asks_for_a_visitor()
    {
        foreach (var (method, path, endpoint) in Addresses(server.Services).Where(one => IsVisitors(one.Path)))
        {
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), one => one.AuthenticationSchemes == VisitorAuth.SchemeName);
            Assert.Equal(method == "POST" && path == "api/visitor/v1/session", endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null);
        }
    }

    [Fact]
    public async Task Deleting_a_workspace_takes_its_listing_and_leaves_the_visitors_booking()
    {
        var place = await server.PlaceAsync();
        var phone = await server.SignedInAsync();
        await phone.PutAsync($"saved/{place.Id}");
        await phone.HoldAsync(place.Room, server.Today.AddDays(1).Midnight().AddHours(14), 2);
        await phone.TourAsync(place.Office, server.Today.AddDays(1).Midnight().AddHours(14));
        await server.DbAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.DeleteWorkspacesAsync([place.WorkspaceId], default);
            await transaction.CommitAsync();
            return true;
        });
        server.ForgetPlaces();
        Assert.Equal(0, await server.DbAsync(db => db.Listings.CountAsync(l => l.WorkspaceId == place.WorkspaceId)));
        Assert.Equal(0, (await phone.GetAsync("saved")).GetArrayLength());
        var booking = Assert.Single((await phone.GetAsync("bookings")).EnumerateArray());
        Assert.Equal("Alex Lab", booking.Text("workspaceName"));
        Assert.Equal("cancelledByWorkspace", booking.GetProperty("days")[0].Text("state"));
    }

    [Fact]
    public async Task The_answer_with_the_token_is_never_compressed()
    {
        var phone = server.Unknown();
        phone.Http.DefaultRequestHeaders.Add("Accept-Encoding", "br, gzip");
        var start = await phone.AskAsync(HttpMethod.Post, "session");
        Assert.Empty(start.Content.Headers.ContentEncoding);
        Assert.Equal("no-store", start.Headers.CacheControl!.ToString());
        phone.Http.DefaultRequestHeaders.Authorization =
            new("Visitor", (await start.Content.ReadFromJsonAsync<SessionAnswer>())!.Token);
        Assert.Equal("br", Assert.Single((await phone.AskAsync(HttpMethod.Get, "home")).Content.Headers.ContentEncoding));
    }

    sealed record SessionAnswer(string Token);
}

/// <summary>As on the live server today: nothing is turned on.</summary>
public class TurnedOffServer : VisitorServer
{
    protected override Dictionary<string, string> Settings => new() { ["Visitors:Enabled"] = "false" };
}

public class TurnedOffTests(TurnedOffServer server) : IClassFixture<TurnedOffServer>
{
    [Theory]
    [InlineData("POST", "session")]
    [InlineData("GET", "home")]
    [InlineData("GET", "bookings")]
    [InlineData("POST", "room-tours")]
    [InlineData("GET", "me")]
    public async Task No_address_of_the_visitor_app_exists(string method, string path) =>
        Assert.Equal(HttpStatusCode.NotFound, await server.Unknown().StatusAsync(new(method), path));

    [Fact]
    public async Task The_workspace_app_works_as_before()
    {
        var place = await server.PlaceAsync();
        var start = server.Now;
        await place.SaveAsync("customers", "c1", new { id = "c1", name = "Omar" });
        await place.BookAsync("b1", "rooms", "Room A", start, start.AddHours(2));
        await place.BookAsync("b1", "rooms", "Room A", start, start.AddHours(3));
        await place.CheckInAsync("v1", "sharedArea", "Main area", start, customer: "c1");
        Assert.Equal("Room A", (await place.BookingAsync("b1")).Text("spaceName"));
        var sync = await place.Desk.GetFromJsonAsync<System.Text.Json.JsonElement>("api/sync");
        // Exactly what the workspace app reads: nothing more, nothing less.
        Assert.Equal(
            ["bills", "bookings", "changeLog", "customers", "moneyEntries", "partial", "products", "questionResponses", "questions",
             "serverTime", "settings", "shifts", "stamp", "tasks", "visits"],
            sync.EnumerateObject().Select(one => one.Name).Order());
        Assert.Equal(1, sync.GetProperty("bookings").GetArrayLength());
        Assert.Equal(1, sync.GetProperty("visits").GetArrayLength());
        Assert.True((await place.Desk.DeleteAsync("api/bookings/b1")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.OK, (await place.Desk.GetAsync("api/setup")).StatusCode);
    }
}

/// <summary>Everything can be read, nothing new is booked.</summary>
public class NoBookingServer : VisitorServer
{
    protected override Dictionary<string, string> Settings => new() { ["Visitors:TakesBookings"] = "false" };
}

public class NoBookingTests(NoBookingServer server) : IClassFixture<NoBookingServer>
{
    [Fact]
    public async Task Bookings_can_be_turned_off_alone()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        var start = server.Today.AddDays(1).Midnight().AddHours(14);
        Assert.Equal(HttpStatusCode.OK, await phone.StatusAsync(HttpMethod.Get, $"workspaces/{place.Id}"));
        Assert.Equal(HttpStatusCode.OK, await phone.StatusAsync(HttpMethod.Get, "bookings"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await phone.StatusAsync(HttpMethod.Post, "holds",
            new { spaceId = place.Room, visits = new[] { new { start, end = start.AddHours(2) } } }));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await phone.StatusAsync(HttpMethod.Post, "room-tours",
            new { spaceId = place.Office, start, name = "Mona", phone = VisitorServer.NewNumber() }));
    }
}

/// <summary>No code company yet, and no test code: like a real server before that is chosen.</summary>
public class NoCodesServer : VisitorServer
{
    protected override string EnvironmentName => "Production";
    protected override Dictionary<string, string> Settings => new() { ["Visitors:TestCode"] = "" };
}

public class NoCodesTests(NoCodesServer server) : IClassFixture<NoCodesServer>
{
    [Fact]
    public async Task Signing_in_waits_for_a_company_and_the_rest_works()
    {
        var phone = await server.PhoneAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await phone.StatusAsync(HttpMethod.Post, "codes", new { phone = VisitorServer.NewNumber() }));
        Assert.Equal(HttpStatusCode.OK, await phone.StatusAsync(HttpMethod.Get, "home"));
    }

    sealed class RealServerWithTestCode : VisitorServer
    {
        protected override string EnvironmentName => "Production";
    }

    [Fact]
    public void A_real_server_refuses_to_start_with_the_test_code()
    {
        using var wrong = new RealServerWithTestCode();
        Assert.Contains("TestCode", Assert.ThrowsAny<InvalidOperationException>(() => wrong.Server).Message);
    }
}
