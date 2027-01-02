using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Services;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace CoWorkingSpace.Api.Tests.Visitors;

/// <summary>
/// The real server with a real SQL Server, a clock that can be moved, and
/// made-up workspaces. Set TEST_SQL first; see README.md in this folder.
/// </summary>
public class VisitorServer : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Code = "123456";
    static readonly SemaphoreSlim OneAtATime = new(1);
    static readonly HashSet<string> Ready = [];
    static int _last;

    protected virtual string Database => "FlatseatVisitorTests";
    protected virtual Dictionary<string, string> Settings => [];
    protected virtual string EnvironmentName => "Development";

    /// <summary>A Tuesday about two weeks from now, ten past ten in the morning in Cairo.</summary>
    public FakeTimeProvider Clock { get; } = new(CairoTime.ToInstant(NextTuesday().Midnight().AddMinutes(610)).ToUniversalTime());

    public DateTime Now => CairoTime.FromInstant(Clock.GetUtcNow());
    public DateOnly Today => Now.Day();

    static DateOnly NextTuesday()
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);
        while (day.DayOfWeek != DayOfWeek.Tuesday) day = day.AddDays(1);
        return day;
    }

    string Connection => (System.Environment.GetEnvironmentVariable("TEST_SQL")
        ?? throw new InvalidOperationException("Set TEST_SQL to a SQL Server for tests (see CoWorkingSpace.Api.Tests/README.md)."))
        + $";Database={Database}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(EnvironmentName);
        var settings = new Dictionary<string, string>
        {
            ["ConnectionStrings:Default"] = Connection,
            ["Jwt:Key"] = "only-for-tests-only-for-tests-only-for-tests",
            ["Jwt:ExpiryHours"] = "1000", // tests move the clock by days
            ["Pin:Pepper"] = "only-for-tests",
            ["Visitors:Enabled"] = "true",
            ["Visitors:TestCode"] = Code,
            ["Logging:LogLevel:Default"] = "Error",
        };
        foreach (var (key, value) in Settings) settings[key] = value;
        foreach (var (key, value) in settings) builder.UseSetting(key, value);
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddTransient<IStartupFilter, TestAddress>();
        });
    }

    /// <summary>Makes the database once for all tests, and starts one server after the other.</summary>
    public async Task InitializeAsync()
    {
        await OneAtATime.WaitAsync();
        try
        {
            if (Ready.Add(Database))
            {
                await using var db = new AppDbContext(
                    new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(Connection).Options);
                await db.Database.EnsureDeletedAsync();
                await db.Database.MigrateAsync();
            }
            _ = Server;
        }
        finally { OneAtATime.Release(); }
    }

    Task IAsyncLifetime.DisposeAsync() => base.DisposeAsync().AsTask();

    // The visitor app

    /// <summary>A phone that just opened the app, on an address of its own.</summary>
    public async Task<Phone> PhoneAsync(string? address = null)
    {
        var phone = Unknown(address);
        var token = (await phone.PostAsync("session")).GetProperty("token").GetString()!;
        phone.Http.DefaultRequestHeaders.Authorization = new("Visitor", token);
        return phone;
    }

    /// <summary>A phone without a token.</summary>
    public Phone Unknown(string? address = null)
    {
        var http = CreateClient(new() { BaseAddress = new("https://localhost") });
        var n = Interlocked.Increment(ref _last);
        http.DefaultRequestHeaders.Add(TestAddress.Header, address ?? $"10.{n >> 16 & 255}.{n >> 8 & 255}.{n & 255}");
        return new(http);
    }

    /// <summary>A phone that confirmed its number, a new one if the test doesn't care which: it can book.</summary>
    public async Task<Phone> SignedInAsync(string? number = null, string? name = "Mona Ali")
    {
        number ??= NewNumber();
        var phone = await PhoneAsync() with { Number = number };
        await phone.PostAsync("codes", new { phone = number });
        var answer = await phone.PostAsync("codes/check", new { phone = number, code = Code });
        Assert.Equal("right", answer.Text("answer"));
        if (name is not null) await phone.SendAsync(HttpMethod.Patch, "me", new { name });
        return phone;
    }

    /// <summary>A number nobody else in the tests has.</summary>
    public static string NewNumber() => $"0100{Interlocked.Increment(ref _last):0000000}";

    // The workspace and its front desk

    /// <summary>
    /// A listed workspace, open 9 to 10 in the evening: a shared area with 10
    /// seats, room A for 6, office 1 for 4 by the month, and 3 computers.
    /// </summary>
    public async Task<Place> PlaceAsync(string? hours = null, string name = "Alex Lab")
    {
        var n = Interlocked.Increment(ref _last);
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var owner = new ApplicationUser { UserName = $"owner{n}@example.com", Email = $"owner{n}@example.com", EmailConfirmed = true };
        Assert.True((await users.CreateAsync(owner)).Succeeded);
        Assert.True((await users.AddToRoleAsync(owner, "Owner")).Succeeded);
        var workspace = new Workspace { Name = name, OwnerUserId = owner.Id, SetupCompleted = true };
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync();
        db.WorkspaceSetups.Add(new()
        {
            WorkspaceId = workspace.Id, Version = 1, UpdatedAt = Clock.GetUtcNow(),
            Document = $$"""
                {"workspaceName":"{{name}}",{{hours ?? "\"hoursMode\":\"sameEveryDay\",\"opensAt\":\"09:00\",\"closesAt\":\"22:00\""}},
                 "spaces":{
                  "sharedArea":{"selected":true,"sharedAreas":[{"name":"Main area","chairs":"10"}]},
                  "rooms":{"selected":true,"rooms":[{"name":"Room A","seats":"6"}]},
                  "privateOffices":{"selected":true,"offices":[{"name":"Office 1","desks":"4"}]},
                  "computers":{"selected":true,"computerCount":"3","computerNaming":"Numbers"} } }
                """,
        });
        // Every place in an area of its own, far from the others.
        var area = new SearchArea { Id = $"area-{n}", Name = new($"Area{n}", $"منطقة{n}"), Latitude = -80 + n * 0.05, Longitude = 30 };
        db.SearchAreas.Add(area);
        db.Listings.Add(new()
        {
            WorkspaceId = workspace.Id, IsPublished = true, AreaId = area.Id, Latitude = area.Latitude, Longitude = 30,
            Address = new("12 Fawzy Moaz"), Phone = "035550000", UpdatedAt = Clock.GetUtcNow(),
            Amenities = [Amenity.FastWifi, Amenity.PrayerRoom],
            Spaces =
            [
                new() { Type = SpaceType.SharedArea, Name = "Main area", Kind = VisitorSpaceKind.SharedArea, HourlyPrice = 5000, Position = 1 },
                new() { Type = SpaceType.Rooms, Name = "Room A", Kind = VisitorSpaceKind.MeetingRoom, HourlyPrice = 20000, Position = 2,
                    PeopleIncluded = 4, EveryPeople = 1, ExtraHourlyPrice = 2000 },
                new() { Type = SpaceType.PrivateOffices, Name = "Office 1", Kind = VisitorSpaceKind.PrivateRoom, MonthlyPrice = 600000, SquareMeters = 20, Position = 3 },
                new() { Type = SpaceType.Computers, Kind = VisitorSpaceKind.Computer, HourlyPrice = 3000, Position = 4 },
            ],
        });
        await db.SaveChangesAsync();
        ForgetPlaces();

        var (token, _) = await scope.ServiceProvider.GetRequiredService<AuthSessions>().StartAsync(owner, ["Owner"], null, null);
        var desk = CreateClient(new() { BaseAddress = new("https://localhost") });
        desk.DefaultRequestHeaders.Authorization = new("Bearer", token);
        desk.DefaultRequestHeaders.Add(TestAddress.Header, $"11.{n >> 16 & 255}.{n >> 8 & 255}.{n & 255}");
        var listing = await db.Listings.AsNoTracking().Include(l => l.Spaces).SingleAsync(l => l.WorkspaceId == workspace.Id);
        string Space(VisitorSpaceKind kind) => listing.Spaces.Single(s => s.Kind == kind).PublicId;
        return new(workspace.Id, listing.PublicId, area.Id, Space(VisitorSpaceKind.SharedArea), Space(VisitorSpaceKind.MeetingRoom),
            Space(VisitorSpaceKind.PrivateRoom), Space(VisitorSpaceKind.Computer), desk);
    }

    /// <summary>What the server would do by itself after a minute.</summary>
    public void ForgetPlaces()
    {
        var cache = Services.GetRequiredService<IMemoryCache>();
        cache.Remove("visitor-places");
        cache.Remove("visitor-areas");
    }

    public async Task<T> DbAsync<T>(Func<AppDbContext, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}

/// <summary>A workspace made for a test. <paramref name="Desk"/> is its owner, signed in on the workspace app.</summary>
public sealed record Place(
    int WorkspaceId, string Id, string Area, string Seats, string Room, string Office, string Computers, HttpClient Desk)
{
    /// <summary>Saves a row the way the workspace app does.</summary>
    public async Task SaveAsync(string kind, string id, object row)
    {
        var answer = await Desk.PutAsJsonAsync($"api/{kind}/{id}", row);
        Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync());
    }

    public Task BookAsync(
        string id, string type, string? name, DateTime start, DateTime end, int people = 1, string status = "confirmed",
        string kind = "oneTime", string? chargedBy = null, DateTime? until = null, string customer = "c1",
        params ChangedDay[] changedDays) =>
        SaveAsync("bookings", id, new
        {
            id, customerId = customer, kind, status, spaceType = type, spaceName = name, people, chargedBy,
            startsAt = Instant(start), endsAt = Instant(end), until = until is null ? (DateTimeOffset?)null : Instant(until.Value),
            sessionChanges = changedDays.Select(day => new
            {
                startsAt = Instant(day.Start), endsAt = Instant(day.End), spaceName = day.Space, andUpcoming = day.AndUpcoming, reason = "edited",
            }),
        });

    /// <summary>Books office 1 as the workspace app does since 1.18: it says how far it has loaded, and can be refused.</summary>
    public async Task<HttpStatusCode> BookOfficeAsync(string id, DateTime start, string? since) =>
        (await Desk.PutAsJsonAsync($"api/bookings/{id}?since={since}&device=front-desk", new
        {
            id, customerId = "c1", kind = "oneTime", status = "confirmed", spaceType = "privateOffices", spaceName = "Office 1", people = 1,
            startsAt = Instant(start), endsAt = Instant(start.AddMinutes(30)),
        })).StatusCode;

    /// <summary>What an open screen asks every few seconds; null when nothing is new after <paramref name="since"/>.</summary>
    public async Task<JsonElement?> SyncAsync(string? since = null)
    {
        var answer = await Desk.GetAsync($"api/sync?since={since}");
        if (answer.StatusCode == HttpStatusCode.NoContent) return null;
        return JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement;
    }

    static DateTimeOffset Instant(DateTime cairo) => CairoTime.ToInstant(cairo).ToUniversalTime();

    public Task CheckInAsync(
        string id, string type, string? name, DateTime at, DateTime? end = null, int people = 1, string? customer = null) =>
        SaveAsync("visits", id, new
        {
            id, customerId = customer, spaceType = type, spaceName = name, people,
            checkedInAt = CairoTime.ToInstant(at).ToUniversalTime(),
            endsAt = end is null ? (DateTimeOffset?)null : CairoTime.ToInstant(end.Value).ToUniversalTime(),
        });

    public async Task<JsonElement> BookingAsync(string id) => await Desk.GetFromJsonAsync<JsonElement>($"api/bookings/{id}");
}

/// <summary>A day of a long-term booking that staff moved, to another time or place.</summary>
public sealed record ChangedDay(DateTime Start, DateTime End, string? Space = null, bool AndUpcoming = false);

/// <summary>A phone with the visitor app. <paramref name="Number"/> is the one it confirmed.</summary>
public sealed record Phone(HttpClient Http, string? Number = null)
{
    public async Task<HttpResponseMessage> AskAsync(HttpMethod method, string path, object? body = null)
    {
        var request = new HttpRequestMessage(method, $"api/visitor/v1/{path}");
        if (body is not null) request.Content = JsonContent.Create(body);
        return await Http.SendAsync(request);
    }

    /// <summary>The answer, which has to be a good one.</summary>
    public async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body = null)
    {
        var answer = await AskAsync(method, path, body);
        var text = await answer.Content.ReadAsStringAsync();
        Assert.True(answer.IsSuccessStatusCode, $"{method} {path}: {(int)answer.StatusCode} {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement;
    }

    public Task<JsonElement> GetAsync(string path) => SendAsync(HttpMethod.Get, path);
    public Task<JsonElement> PostAsync(string path, object? body = null) => SendAsync(HttpMethod.Post, path, body);
    public Task<JsonElement> PutAsync(string path, object? body = null) => SendAsync(HttpMethod.Put, path, body);
    public Task<JsonElement> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path);

    public async Task<HttpStatusCode> StatusAsync(HttpMethod method, string path, object? body = null) =>
        (await AskAsync(method, path, body)).StatusCode;

    public Task<JsonElement> HoldAsync(string space, DateTime start, double hours, int people = 1) =>
        PostAsync("holds", new { spaceId = space, people, visits = new[] { new { start, end = start.AddHours(hours) } } });

    public Task<JsonElement> TourAsync(string space, DateTime start, string? number = null, string name = "Mona Ali", int people = 1) =>
        PostAsync("room-tours", new { spaceId = space, start, name, phone = number ?? Number, people });
}

public static class Json
{
    public static string? Text(this JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) ? value.GetString() : null;

    public static int? Int(this JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) ? value.GetInt32() : null;

    public static bool Has(this JsonElement json, string name) => json.TryGetProperty(name, out _);
}

/// <summary>Lets a test say which address a request comes from.</summary>
sealed class TestAddress : IStartupFilter
{
    public const string Header = "X-Test-Address";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, go) =>
        {
            if (IPAddress.TryParse(context.Request.Headers[Header], out var address))
                context.Connection.RemoteIpAddress = address;
            return go(context);
        });
        next(app);
    };
}
