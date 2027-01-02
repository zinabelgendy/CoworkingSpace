using System.Net;
using System.Text.Json;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Tests.Visitors;

public class AccountTests(VisitorServer server) : IClassFixture<VisitorServer>
{
    DateTime At(double hour, int days = 1) => server.Today.AddDays(days).Midnight().AddHours(hour);

    static Task<JsonElement> SendCodeAsync(Phone phone, string number) => phone.PostAsync("codes", new { phone = number });
    static Task<JsonElement> EnterAsync(Phone phone, string number, string code = VisitorServer.Code) =>
        phone.PostAsync("codes/check", new { phone = number, code });

    [Fact]
    public async Task A_new_number_is_asked_for_a_name_and_a_known_one_is_not()
    {
        var number = VisitorServer.NewNumber();
        var phone = await server.PhoneAsync();
        Assert.False((await phone.GetAsync("me")).GetProperty("isSignedIn").GetBoolean());
        Assert.Equal(30, (await SendCodeAsync(phone, number)).Int("secondsLeft"));
        var first = await EnterAsync(phone, number);
        Assert.Equal("right", first.Text("answer"));
        Assert.False(first.GetProperty("me").Has("name"));
        Assert.Equal("Mona Ali", (await phone.SendAsync(HttpMethod.Patch, "me", new { name = "  Mona   Ali " })).Text("name"));
        Assert.True((await phone.SendAsync(HttpMethod.Patch, "me", new { wantsReminders = true })).GetProperty("wantsReminders").GetBoolean());

        server.Clock.Advance(TimeSpan.FromSeconds(31));
        var other = await server.PhoneAsync();
        await SendCodeAsync(other, number);
        var me = (await EnterAsync(other, number)).GetProperty("me");
        Assert.Equal(("Mona Ali", number), (me.Text("name"), me.Text("phone")));
        Assert.Equal(HttpStatusCode.Forbidden, await (await server.PhoneAsync()).StatusAsync(HttpMethod.Patch, "me", new { name = "X" }));
    }

    [Fact]
    public async Task Five_wrong_codes_and_the_number_waits_ten_minutes()
    {
        var number = VisitorServer.NewNumber();
        var phone = await server.PhoneAsync();
        await SendCodeAsync(phone, number);
        for (var i = 0; i < 4; i++) Assert.Equal("wrong", (await EnterAsync(phone, number, "000000")).Text("answer"));
        // A new code doesn't give new tries.
        server.Clock.Advance(TimeSpan.FromSeconds(31));
        await SendCodeAsync(phone, number);
        var blocked = await EnterAsync(phone, number, "000000");
        Assert.Equal(("blocked", 600), (blocked.Text("answer"), blocked.Int("secondsLeft")));
        // Not even the right one, on any phone, and no new code is sent.
        Assert.Equal("blocked", (await EnterAsync(await server.PhoneAsync(), number)).Text("answer"));
        var refused = await phone.AskAsync(HttpMethod.Post, "codes", new { phone = number });
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(600, refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds);

        server.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal("wrong", (await EnterAsync(phone, number)).Text("answer")); // the old code is over
        await SendCodeAsync(phone, number);
        Assert.Equal("right", (await EnterAsync(phone, number)).Text("answer"));
    }

    [Fact]
    public async Task Forty_guesses_at_once_are_still_only_five()
    {
        var number = VisitorServer.NewNumber();
        await SendCodeAsync(await server.PhoneAsync(), number);
        var phones = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => server.PhoneAsync()));
        var answers = await Task.WhenAll(phones.Select(phone => EnterAsync(phone, number, "000000")));
        Assert.Equal(4, answers.Count(answer => answer.Text("answer") == "wrong"));
        Assert.Equal(36, answers.Count(answer => answer.Text("answer") == "blocked"));
    }

    [Fact]
    public async Task A_code_works_once_and_for_ten_minutes()
    {
        var number = VisitorServer.NewNumber();
        var phone = await server.PhoneAsync();
        await SendCodeAsync(phone, number);
        server.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal("wrong", (await EnterAsync(phone, number)).Text("answer"));
        await SendCodeAsync(phone, number);
        // A code of one number is nothing for another.
        Assert.Equal("wrong", (await EnterAsync(phone, VisitorServer.NewNumber())).Text("answer"));
        Assert.Equal("right", (await EnterAsync(phone, number)).Text("answer"));
        Assert.Equal("wrong", (await EnterAsync(await server.PhoneAsync(), number)).Text("answer"));
    }

    [Fact]
    public async Task Codes_cost_money_so_a_number_gets_only_a_few()
    {
        var number = VisitorServer.NewNumber();
        var phones = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => server.PhoneAsync()));
        // Five taps at once send one code.
        await Task.WhenAll(phones.Select(phone => SendCodeAsync(phone, number)));
        Task<int> SentAsync() => server.DbAsync(db => db.LoginCodes.CountAsync(c => c.Phone == number));
        Assert.Equal(1, await SentAsync());
        for (var i = 0; i < 4; i++)
        {
            server.Clock.Advance(TimeSpan.FromSeconds(31));
            await SendCodeAsync(phones[i], number);
        }
        Assert.Equal(5, await SentAsync());
        server.Clock.Advance(TimeSpan.FromSeconds(31));
        var sixth = await phones[0].AskAsync(HttpMethod.Post, "codes", new { phone = number });
        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
        Assert.InRange(sixth.Headers.RetryAfter!.Delta!.Value.TotalMinutes, 50, 60);
        Assert.Equal(5, await SentAsync());
        Assert.Equal(HttpStatusCode.BadRequest, await phones[0].StatusAsync(HttpMethod.Post, "codes", new { phone = "123" }));
    }

    [Fact]
    public async Task What_they_booked_and_saved_comes_along_when_they_sign_in()
    {
        var (first, second) = (await server.PlaceAsync(), await server.PlaceAsync());
        var guest = await server.SignedInAsync();
        var number = guest.Number!;
        var id = (await guest.TourAsync(first.Office, At(14))).GetProperty("booking").Text("id");
        await guest.DeleteAsync("me"); // The visit stays on this phone, without an account.
        // On another phone with the same number.
        server.Clock.Advance(TimeSpan.FromSeconds(31));
        var phone = await server.PhoneAsync();
        await phone.PutAsync($"saved/{first.Id}");
        await phone.PutAsync($"saved/{second.Id}");
        await phone.PutAsync($"saved/{second.Id}"); // twice is once
        await SendCodeAsync(phone, number);
        await EnterAsync(phone, number);
        Assert.Equal(id, Assert.Single((await phone.GetAsync("bookings")).EnumerateArray()).Text("id"));
        Assert.Equal(2, (await phone.GetAsync("saved")).GetArrayLength());
        // The phone it was booked on still has it.
        Assert.Single((await guest.GetAsync("bookings")).EnumerateArray());

        // Signed out, nothing of the account is left on the phone.
        await phone.DeleteAsync("session");
        Assert.False((await phone.GetAsync("me")).GetProperty("isSignedIn").GetBoolean());
        Assert.Equal(0, (await phone.GetAsync("bookings")).GetArrayLength());
        Assert.Equal(0, (await phone.GetAsync("saved")).GetArrayLength());

        // Saved as a guest again, and signing in puts the two lists together.
        await phone.PutAsync($"saved/{first.Id}");
        server.Clock.Advance(TimeSpan.FromSeconds(31));
        await SendCodeAsync(phone, number);
        await EnterAsync(phone, number);
        Assert.Equal(2, (await phone.GetAsync("saved")).GetArrayLength());
        await phone.DeleteAsync($"saved/{first.Id}");
        Assert.Equal(second.Id, Assert.Single((await phone.GetAsync("saved")).EnumerateArray()).GetString());
        Assert.Equal(HttpStatusCode.NotFound, await phone.StatusAsync(HttpMethod.Put, "saved/nothing"));
    }

    [Fact]
    public async Task Someone_else_signing_in_on_the_same_phone_does_not_see_the_first_ones_bookings()
    {
        var place = await server.PlaceAsync();
        var ali = VisitorServer.NewNumber();
        var phone = await server.SignedInAsync();
        await phone.TourAsync(place.Office, At(14));
        Assert.Equal(1, (await phone.GetAsync("bookings")).GetArrayLength());
        await SendCodeAsync(phone, ali);
        await EnterAsync(phone, ali);
        Assert.Equal(ali, (await phone.GetAsync("me")).Text("phone"));
        Assert.Equal(0, (await phone.GetAsync("bookings")).GetArrayLength());
    }

    [Fact]
    public async Task Deleting_the_account_removes_it_and_keeps_the_visits_to_come()
    {
        var place = await server.PlaceAsync();
        var number = VisitorServer.NewNumber();
        var phone = await server.SignedInAsync(number);
        server.Clock.Advance(TimeSpan.FromSeconds(31));
        var other = await server.SignedInAsync(number, name: null);
        await phone.PutAsync($"saved/{place.Id}");
        var cancelled = (await phone.TourAsync(place.Office, At(12), number)).GetProperty("booking").Text("id");
        await phone.PostAsync($"bookings/{cancelled}/cancel", new { agreedRefund = 0, agreedInTime = true });
        var coming = (await phone.TourAsync(place.Office, At(14), number)).GetProperty("booking").Text("id");

        await phone.DeleteAsync("me");
        foreach (var one in new[] { phone, other })
            Assert.False((await one.GetAsync("me")).GetProperty("isSignedIn").GetBoolean());
        Assert.Equal(coming, Assert.Single((await phone.GetAsync("bookings")).EnumerateArray()).Text("id"));
        Assert.Equal(0, (await other.GetAsync("bookings")).GetArrayLength());
        Assert.Equal(0, await server.DbAsync(db => db.Visitors.CountAsync(v => v.Phone == number)));
        Assert.Equal(0, await server.DbAsync(db => db.SavedWorkspaces.CountAsync(s => s.WorkspaceId == place.WorkspaceId)));
        // The old one has no name or number any more.
        Assert.Equal("", await server.DbAsync(db => db.AppBookings.Where(b => b.PublicId == cancelled).Select(b => b.ContactPhone + b.ContactName).SingleAsync()));
    }

    [Fact]
    public async Task A_guest_who_deletes_their_details_keeps_no_saved_places()
    {
        var place = await server.PlaceAsync();
        var (guest, other) = (await server.PhoneAsync(), await server.PhoneAsync());
        await guest.PutAsync($"saved/{place.Id}");
        await other.PutAsync($"saved/{place.Id}");

        await guest.DeleteAsync("me");
        Assert.Equal(0, (await guest.GetAsync("saved")).GetArrayLength());
        Assert.Equal(1, (await other.GetAsync("saved")).GetArrayLength());
    }

    [Fact]
    public async Task Changing_the_number_needs_a_code_sent_to_the_new_one()
    {
        var (old, next) = (VisitorServer.NewNumber(), VisitorServer.NewNumber());
        var phone = await server.SignedInAsync(old);
        await SendCodeAsync(phone, next);
        Assert.Equal("wrong", (await phone.PutAsync("me/phone", new { phone = next, code = "000000" })).Text("answer"));
        Assert.Equal(next, (await phone.PutAsync("me/phone", new { phone = next, code = VisitorServer.Code })).GetProperty("me").Text("phone"));

        var someone = VisitorServer.NewNumber();
        await server.SignedInAsync(someone);
        server.Clock.Advance(TimeSpan.FromSeconds(31));
        await SendCodeAsync(phone, someone);
        Assert.Equal("numberInUse", (await phone.PutAsync("me/phone", new { phone = someone, code = VisitorServer.Code })).Text("answer"));
        Assert.Equal(next, (await phone.GetAsync("me")).Text("phone"));
    }

    [Fact]
    public async Task The_database_holds_no_token_and_no_code()
    {
        var number = VisitorServer.NewNumber();
        var phone = await server.PhoneAsync();
        await SendCodeAsync(phone, number);
        var token = phone.Http.DefaultRequestHeaders.Authorization!.Parameter!;
        var code = await server.DbAsync(db => db.LoginCodes.AsNoTracking().SingleAsync(c => c.Phone == number));
        Assert.Equal(32, code.CodeHash.Length);
        // The same code for another number is another hash.
        var other = VisitorServer.NewNumber();
        await SendCodeAsync(phone, other);
        Assert.NotEqual(code.CodeHash, (await server.DbAsync(db => db.LoginCodes.AsNoTracking().SingleAsync(c => c.Phone == other))).CodeHash);
        var hashes = await server.DbAsync(db => db.VisitorSessions.Select(s => s.TokenHash).ToListAsync());
        Assert.DoesNotContain(hashes, hash => System.Text.Encoding.ASCII.GetString(hash).Contains(token[..8]));
        Assert.Contains(hashes, hash => hash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(token))));
    }
}
