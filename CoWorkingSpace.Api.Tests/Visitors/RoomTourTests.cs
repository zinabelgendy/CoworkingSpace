using System.Net;
using System.Text.Json;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Tests.Visitors;

public class RoomTourTests(VisitorServer server) : IClassFixture<VisitorServer>
{
    DateTime At(double hour, int days = 1) => server.Today.AddDays(days).Midnight().AddHours(hour);

    static string State(JsonElement booking) => booking.GetProperty("days")[0].Text("state")!;

    [Fact]
    public async Task Fifty_people_want_one_free_visit_and_exactly_one_gets_it()
    {
        var place = await server.PlaceAsync();
        var phones = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => server.SignedInAsync()));
        var answers = await Task.WhenAll(phones.Select(phone => phone.TourAsync(place.Office, At(14))));
        Assert.Single(answers, answer => answer.Text("answer") == "booked");
        Assert.Equal(1, await server.DbAsync(db => db.Bookings.CountAsync(b => b.WorkspaceId == place.WorkspaceId)));
    }

    [Fact]
    public async Task Only_a_number_they_confirmed_can_book()
    {
        var place = await server.PlaceAsync();
        var phone = await server.PhoneAsync();
        var (mona, ali) = (VisitorServer.NewNumber(), VisitorServer.NewNumber());
        async Task<string?> AnswerAsync(string number) => (await phone.TourAsync(place.Office, At(14), number)).Text("answer");
        Assert.Equal("notConfirmed", await AnswerAsync(mona));
        // Asking for a code is not enough, and a wrong one neither.
        await phone.PostAsync("codes", new { phone = mona });
        await phone.PostAsync("codes/check", new { phone = mona, code = "000000" });
        Assert.Equal("notConfirmed", await AnswerAsync(mona));
        Assert.Equal(0, await server.DbAsync(db => db.Bookings.CountAsync(b => b.WorkspaceId == place.WorkspaceId)));
        Assert.Equal(0, await server.DbAsync(db => db.Customers.CountAsync(c => c.WorkspaceId == place.WorkspaceId)));

        await phone.PostAsync("codes/check", new { phone = mona, code = VisitorServer.Code });
        Assert.Equal("notConfirmed", await AnswerAsync(ali)); // someone else's number
        Assert.Equal("booked", await AnswerAsync($"+20 {mona[1..]}")); // however they type it

        // It moves with the account to a new number (rule 14.12).
        await phone.PostAsync("codes", new { phone = ali });
        await phone.PutAsync("me/phone", new { phone = ali, code = VisitorServer.Code });
        async Task<string?> LaterAsync(string number) => (await phone.TourAsync(place.Office, At(16), number)).Text("answer");
        Assert.Equal("notConfirmed", await LaterAsync(mona));
        Assert.Equal("booked", await LaterAsync(ali));

        await phone.DeleteAsync("session");
        Assert.Equal("notConfirmed", await LaterAsync(ali)); // signed out
    }

    [Fact]
    public async Task The_front_desk_gets_a_normal_booking_of_a_customer()
    {
        var place = await server.PlaceAsync();
        var phone = await server.SignedInAsync();
        var number = phone.Number!;
        var booked = (await phone.TourAsync(place.Office, At(14), $"+20 {number[1..]}", people: 2)).GetProperty("booking");
        Assert.Equal("roomTour", booked.Text("kind"));
        Assert.Equal("upcoming", State(booked));
        Assert.Equal(At(14.25), booked.GetProperty("days")[0].GetProperty("end").GetDateTime());
        Assert.Equal(number, booked.GetProperty("contact").Text("phone"));
        Assert.Equal(place.Id, booked.Text("workspaceId"));

        // What the workspace app loads when it opens.
        var sync = JsonDocument.Parse(await place.Desk.GetStringAsync("api/sync")).RootElement;
        var desk = Assert.Single(sync.GetProperty("bookings").EnumerateArray());
        var customer = Assert.Single(sync.GetProperty("customers").EnumerateArray());
        Assert.Equal("privateOffices", desk.Text("spaceType"));
        Assert.Equal("Office 1", desk.Text("spaceName"));
        Assert.Equal("oneTime", desk.Text("kind"));
        Assert.Equal("confirmed", desk.Text("status"));
        Assert.Equal(2, desk.Int("people"));
        Assert.Equal(CairoTime.ToInstant(At(14)), desk.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Contains("Free visit", desk.Text("notes"));
        Assert.Equal(customer.Text("id"), desk.Text("customerId"));
        Assert.Equal("Mona Ali", customer.Text("name"));
        Assert.Equal(number, customer.Text("phone"));
        Assert.Equal("Flatseat app", customer.Text("source"));
        // The workspace app can save it back as it is.
        await place.SaveAsync("bookings", desk.Text("id")!, desk);
    }

    [Fact]
    public async Task An_open_screen_at_the_front_desk_loads_what_the_app_changed()
    {
        var place = await server.PlaceAsync();
        var phone = await server.SignedInAsync();
        var stamp = (await place.SyncAsync())!.Value.Text("stamp");
        async Task<JsonElement> NewsAsync()
        {
            var news = await place.SyncAsync(stamp);
            Assert.NotNull(news);
            Assert.True(news.Value.GetProperty("partial").GetBoolean());
            stamp = news.Value.Text("stamp");
            Assert.Null(await place.SyncAsync(stamp));
            return news.Value;
        }

        var id = (await phone.TourAsync(place.Office, At(14))).GetProperty("booking").Text("id");
        var booked = await NewsAsync();
        Assert.Equal("Mona Ali", Assert.Single(booked.GetProperty("customers").EnumerateArray()).Text("name"));
        Assert.Equal("confirmed", Assert.Single(booked.GetProperty("bookings").EnumerateArray()).Text("status"));

        await phone.PostAsync($"bookings/{id}/change", new { day = At(14), start = At(16), people = 2 });
        var moved = Assert.Single((await NewsAsync()).GetProperty("bookings").EnumerateArray());
        Assert.Equal(CairoTime.ToInstant(At(16)), moved.GetProperty("startsAt").GetDateTimeOffset());

        var cancel = new { agreedRefund = 0, agreedInTime = true };
        await phone.PostAsync($"bookings/{id}/cancel", cancel);
        Assert.Equal("cancelled", Assert.Single((await NewsAsync()).GetProperty("bookings").EnumerateArray()).Text("status"));
        // A second tap changes nothing, so there is nothing to load.
        await phone.PostAsync($"bookings/{id}/cancel", cancel);
        Assert.Null(await place.SyncAsync(stamp));
    }

    [Fact]
    public async Task The_front_desk_and_the_app_never_both_get_the_same_time()
    {
        var place = await server.PlaceAsync();
        var stamp = (await place.SyncAsync())!.Value.Text("stamp");
        await (await server.SignedInAsync()).TourAsync(place.Office, At(9));
        // Staff haven't loaded that visit yet, so they have to look again first.
        Assert.Equal(HttpStatusCode.PreconditionFailed, await place.BookOfficeAsync("late", At(9), stamp));

        for (var hour = 10; hour < 20; hour++)
        {
            var phone = await server.SignedInAsync();
            stamp = (await place.SyncAsync())!.Value.Text("stamp");
            var tour = phone.TourAsync(place.Office, At(hour));
            // Sometimes one is first, sometimes the other.
            await Task.Delay(hour % 4 * 4);
            var desk = await place.BookOfficeAsync($"desk-{hour}", At(hour), stamp);
            var (app, staff) = ((await tour).Text("answer") == "booked", desk == HttpStatusCode.OK);
            Assert.True(app != staff, $"At {hour}: the app got {(await tour).Text("answer")}, the front desk {desk}.");
        }
    }

    [Fact]
    public async Task A_customer_the_workspace_knows_is_not_added_again()
    {
        var place = await server.PlaceAsync();
        var number = VisitorServer.NewNumber();
        await place.SaveAsync("customers", "c9", new { id = "c9", name = "Mona A.", phone = $"+20 {number[1..4]} {number[4..]}" });
        await (await server.SignedInAsync(number)).TourAsync(place.Office, At(14));
        var sync = JsonDocument.Parse(await place.Desk.GetStringAsync("api/sync")).RootElement;
        Assert.Equal("Mona A.", Assert.Single(sync.GetProperty("customers").EnumerateArray()).Text("name"));
        var desk = Assert.Single(sync.GetProperty("bookings").EnumerateArray());
        Assert.Equal("c9", desk.Text("customerId"));
        Assert.Contains("Mona Ali", desk.Text("notes")); // the name they gave in the app
    }

    [Fact]
    public async Task Asking_twice_gives_the_same_booking()
    {
        var place = await server.PlaceAsync();
        var phone = await server.SignedInAsync();
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => phone.TourAsync(place.Office, At(14))));
        Assert.Single(answers.Select(answer => answer.GetProperty("booking").Text("id")).Distinct());
        Assert.Single((await phone.GetAsync("bookings")).EnumerateArray());
    }

    [Fact]
    public async Task Three_visits_ahead_are_enough()
    {
        var place = await server.PlaceAsync();
        var phone = await server.SignedInAsync();
        for (var hour = 10; hour < 13; hour++)
            Assert.Equal("booked", (await phone.TourAsync(place.Office, At(hour))).Text("answer"));
        Assert.Equal("tooMany", (await phone.TourAsync(place.Office, At(15))).Text("answer"));
        // Another phone with the same number too.
        server.Clock.Advance(TimeSpan.FromSeconds(31));
        var other = await server.SignedInAsync(phone.Number);
        Assert.Equal("tooMany", (await other.TourAsync(place.Office, At(15))).Text("answer"));
    }

    [Fact]
    public async Task Not_while_the_room_is_taken_or_rented_or_the_time_is_over()
    {
        var place = await server.PlaceAsync();
        var phone = await server.SignedInAsync();
        var number = phone.Number;
        await place.BookAsync("b1", "privateOffices", "office 1 ", At(14), At(15));
        var taken = await phone.TourAsync(place.Office, At(14.5));
        Assert.Equal("taken", taken.Text("answer"));
        Assert.Equal(At(15), taken.GetProperty("closest").GetProperty("start").GetDateTime());
        // It is ten past ten, so the half hour that began at ten is no use.
        Assert.Equal("taken", (await phone.TourAsync(place.Office, At(10, 0))).Text("answer"));
        await place.BookAsync("b2", "privateOffices", "Office 1", At(9), At(17), kind: "longTerm", chargedBy: "month");
        Assert.Equal("taken", (await phone.TourAsync(place.Office, At(12, 5))).Text("answer"));
        Assert.Equal(HttpStatusCode.BadRequest, await phone.StatusAsync(HttpMethod.Post, "room-tours",
            new { spaceId = place.Room, start = At(14), name = "Mona", phone = number }));
        Assert.Equal(HttpStatusCode.BadRequest, await phone.StatusAsync(HttpMethod.Post, "room-tours",
            new { spaceId = place.Office, start = At(14), name = "Mona", phone = "12345" }));
    }

    [Fact]
    public async Task A_day_the_renter_sits_somewhere_else_is_free()
    {
        var place = await server.PlaceAsync();
        var phone = await server.SignedInAsync();
        await place.BookAsync("b1", "privateOffices", "Office 1", At(9), At(17), kind: "longTerm", chargedBy: "month",
            changedDays: new ChangedDay(At(0, 5), At(0, 6), "Office 2"));
        Assert.Equal("taken", (await phone.TourAsync(place.Office, At(12, 4))).Text("answer"));
        Assert.Equal("booked", (await phone.TourAsync(place.Office, At(12, 5))).Text("answer"));
        Assert.Equal("taken", (await phone.TourAsync(place.Office, At(12, 6))).Text("answer"));
    }

    [Fact]
    public async Task Nobody_can_open_or_touch_the_booking_of_someone_else()
    {
        var place = await server.PlaceAsync();
        var (mona, ali) = (await server.SignedInAsync(), await server.SignedInAsync());
        var id = (await mona.TourAsync(place.Office, At(14))).GetProperty("booking").Text("id");
        var cancel = new { agreedRefund = 0, agreedInTime = true };
        var change = new { day = At(14), start = At(16), people = 1 };
        Assert.Empty((await ali.GetAsync("bookings")).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, await ali.StatusAsync(HttpMethod.Get, $"bookings/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, await ali.StatusAsync(HttpMethod.Get, $"bookings/{id}/cancel-terms"));
        Assert.Equal(HttpStatusCode.NotFound, await ali.StatusAsync(HttpMethod.Post, $"bookings/{id}/cancel", cancel));
        Assert.Equal(HttpStatusCode.NotFound, await ali.StatusAsync(HttpMethod.Post, $"bookings/{id}/change-quote", change));
        Assert.Equal(HttpStatusCode.NotFound, await ali.StatusAsync(HttpMethod.Post, $"bookings/{id}/change", change));
        Assert.Equal("upcoming", State(await mona.GetAsync($"bookings/{id}")));
    }

    [Fact]
    public async Task Cancelling_frees_the_room_at_the_front_desk_too()
    {
        var place = await server.PlaceAsync();
        var (mona, ali) = (await server.SignedInAsync(), await server.SignedInAsync());
        var id = (await mona.TourAsync(place.Office, At(14))).GetProperty("booking").Text("id");
        Assert.Equal(0, (await mona.GetAsync($"bookings/{id}/cancel-terms")).Int("refund"));
        var cancel = new { agreedRefund = 0, agreedInTime = true };
        var cancelled = await mona.PostAsync($"bookings/{id}/cancel", cancel);
        Assert.Equal("cancelled", cancelled.Text("answer"));
        Assert.Equal("cancelled", State(cancelled.GetProperty("booking")));
        Assert.Equal("Cancelled", await server.DbAsync(db =>
            db.Bookings.Where(b => b.WorkspaceId == place.WorkspaceId).Select(b => b.Status.ToString()).SingleAsync()));
        // A second tap changes nothing.
        Assert.Equal("cancelled", (await mona.PostAsync($"bookings/{id}/cancel", cancel)).Text("answer"));
        Assert.Equal("booked", (await ali.TourAsync(place.Office, At(14))).Text("answer"));
    }

    [Fact]
    public async Task What_staff_do_with_it_is_what_the_visitor_sees()
    {
        var place = await server.PlaceAsync();
        var phone = await server.SignedInAsync();
        var id = (await phone.TourAsync(place.Office, At(14))).GetProperty("booking").Text("id");
        var desk = await server.DbAsync(db => db.Bookings.Where(b => b.WorkspaceId == place.WorkspaceId).Select(b => b.Id).SingleAsync());

        await place.BookAsync(desk, "privateOffices", "Office 1", At(16), At(16.25));
        Assert.Equal(At(16), (await phone.GetAsync($"bookings/{id}")).GetProperty("days")[0].GetProperty("start").GetDateTime());

        await place.BookAsync(desk, "privateOffices", "Office 1", At(16), At(16.25), status: "cancelled");
        Assert.Equal("cancelledByWorkspace", State(await phone.GetAsync($"bookings/{id}")));
        var message = Assert.Single((await phone.GetAsync("messages")).EnumerateArray(), one => one.Text("kind") == "workspaceCancelled");
        Assert.Equal(id, message.Text("bookingId"));

        // Deleted at the desk: gone for the visitor as well, and it still opens.
        Assert.True((await place.Desk.DeleteAsync($"api/bookings/{desk}")).IsSuccessStatusCode);
        Assert.Equal("cancelledByWorkspace", State(await phone.GetAsync($"bookings/{id}")));
    }

    [Fact]
    public async Task Changing_moves_it_when_the_new_time_is_free()
    {
        var place = await server.PlaceAsync();
        var phone = await server.SignedInAsync();
        var id = (await phone.TourAsync(place.Office, At(14))).GetProperty("booking").Text("id");
        await place.BookAsync("b1", "privateOffices", "Office 1", At(16), At(17));
        object To(double hour, int people = 1) => new { day = At(14), start = At(hour), people };

        var same = await phone.PostAsync($"bookings/{id}/change-quote", To(14));
        Assert.True(same.GetProperty("isSame").GetBoolean());
        Assert.False((await phone.PostAsync($"bookings/{id}/change-quote", To(16))).GetProperty("isFree").GetBoolean());
        Assert.Equal("taken", (await phone.PostAsync($"bookings/{id}/change", To(16))).Text("answer"));

        var changed = await phone.PostAsync($"bookings/{id}/change", To(17, people: 3));
        Assert.Equal("changed", changed.Text("answer"));
        Assert.Equal(At(17), changed.GetProperty("booking").GetProperty("days")[0].GetProperty("start").GetDateTime());
        Assert.Equal(3, changed.GetProperty("booking").Int("people"));
        var desk = await server.DbAsync(db => db.Bookings.AsNoTracking().SingleAsync(b => b.WorkspaceId == place.WorkspaceId && b.Id != "b1"));
        Assert.Equal((CairoTime.ToInstant(At(17)), 3), (desk.StartsAt, desk.People));
    }
}

/// <summary>Moves the clock through a visit, so it has a server of its own.</summary>
public class VisitDayTests(VisitorServer server) : IClassFixture<VisitorServer>
{
    [Fact]
    public async Task From_the_reminder_to_the_end_of_the_visit()
    {
        var place = await server.PlaceAsync();
        var (comes, forgets) = (await server.SignedInAsync(), await server.SignedInAsync());
        var day = server.Today.AddDays(2).Midnight();
        var first = (await comes.TourAsync(place.Office, day.AddHours(12))).GetProperty("booking").Text("id");
        var second = (await forgets.TourAsync(place.Office, day.AddHours(13))).GetProperty("booking").Text("id");
        async Task<string?> StateAsync(Phone phone, string? id) =>
            (await phone.GetAsync($"bookings/{id}")).GetProperty("days")[0].Text("state");
        void MoveTo(DateTime time) => server.Clock.SetUtcNow(CairoTime.ToInstant(time));

        // Two days before: nothing. One day before: one reminder, once.
        Assert.Empty((await comes.GetAsync("messages")).EnumerateArray());
        MoveTo(day.AddHours(-11));
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => comes.GetAsync("messages")));
        var reminder = Assert.Single((await comes.GetAsync("messages")).EnumerateArray());
        Assert.Equal("reminder", reminder.Text("kind"));
        Assert.Equal(day.AddHours(-12), reminder.GetProperty("sentAt").GetDateTime());
        Assert.False(reminder.GetProperty("isRead").GetBoolean());
        var id = reminder.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, await forgets.StatusAsync(HttpMethod.Put, $"messages/{id}/read"));
        await comes.PutAsync($"messages/{id}/read");
        Assert.True((await comes.GetAsync("messages"))[0].GetProperty("isRead").GetBoolean());

        // Checked in at the front desk: it completes the booking.
        MoveTo(day.AddHours(12).AddMinutes(5));
        Assert.Equal("ongoing", await StateAsync(comes, first));
        var terms = await comes.PostAsync($"bookings/{first}/cancel", new { agreedRefund = 0, agreedInTime = true });
        Assert.Equal("termsChanged", terms.Text("answer")); // it began while the question was open
        Assert.Equal("tooLate", (await comes.PostAsync($"bookings/{first}/change",
            new { day = day.AddHours(12), start = day.AddHours(15), people = 1 })).Text("answer"));
        var desk = await server.DbAsync(db => db.Bookings.Where(b => b.WorkspaceId == place.WorkspaceId)
            .OrderBy(b => b.StartsAt).Select(b => b.Id).FirstAsync());
        await place.BookAsync(desk, "privateOffices", "Office 1", day.AddHours(12), day.AddHours(12.25), status: "completed");

        MoveTo(day.AddHours(14));
        Assert.Equal("done", await StateAsync(comes, first));
        Assert.Equal("missed", await StateAsync(forgets, second)); // nobody checked them in
    }
}
