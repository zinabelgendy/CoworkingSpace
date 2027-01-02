using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Places;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Tests.Rules;

public class RulesTests
{
    [Theory]
    [InlineData("01225550000", "01225550000")]
    [InlineData("0122 555 0000", "01225550000")]
    [InlineData("+20 122-555-0000", "01225550000")]
    [InlineData("0020 1225550000", "01225550000")]
    [InlineData("1225550000", "01225550000")]
    [InlineData("٠١٢٢٥٥٥٠٠٠٠", "01225550000")]
    [InlineData("0122555000", null)]
    [InlineData("01325550000", null)]
    [InlineData("0222555000", null)]
    [InlineData("", null)]
    public void Egyptian_numbers_however_they_are_typed(string typed, string? clean) =>
        Assert.Equal(clean, EgyptianMobile.Clean(typed));

    [Fact]
    public void Prices()
    {
        var seat = new SpacePrice(5000, IsPerPerson: true);
        Assert.Equal(15000, seat.ForVisit(TimeSpan.FromHours(1.5), 2));
        // 200 pounds for 4 people, and 30 more for each 2 people after that.
        var room = new SpacePrice(20000, IsPerPerson: false, PeopleIncluded: 4, EveryPeople: 2, ExtraHourly: 3000);
        Assert.Equal(20000, room.HourlyFor(4));
        Assert.Equal(23000, room.HourlyFor(5)); // one more counts as a full step
        Assert.Equal(23000, room.HourlyFor(6));
        Assert.Equal(26000, room.HourlyFor(7));
        // Half of an odd price isn't lost.
        Assert.Equal(3, new SpacePrice(5, true).ForVisit(TimeSpan.FromMinutes(30), 1));
    }

    [Fact]
    public void Refund_deadlines()
    {
        var start = new DateTime(2027, 1, 12, 14, 0, 0);
        var early = start.AddDays(-5);
        Assert.Equal(start.AddHours(-3), RefundPolicy.Deadline(AppBookingKind.Visit, false, start, early));
        Assert.Equal(start.AddHours(-24), RefundPolicy.Deadline(AppBookingKind.Visit, true, start, early));
        // Booked late: 15 minutes to change their mind.
        var late = start.AddHours(-1);
        Assert.Equal(late.AddMinutes(15), RefundPolicy.Deadline(AppBookingKind.Visit, false, start, late));
        Assert.Equal(start, RefundPolicy.Deadline(AppBookingKind.RoomTour, true, start, early));
        Assert.False(RefundPolicy.IsInTime(start, start));
    }

    [Fact]
    public void Cairo_changes_its_clock_twice_a_year()
    {
        // Winter +2, summer +3.
        Assert.Equal(TimeSpan.FromHours(2), CairoTime.ToInstant(new(2027, 1, 12, 14, 0, 0)).Offset);
        Assert.Equal(TimeSpan.FromHours(3), CairoTime.ToInstant(new(2027, 7, 12, 14, 0, 0)).Offset);
        Assert.Equal(new(2027, 7, 12, 14, 0, 0), CairoTime.FromInstant(new(2027, 7, 12, 11, 0, 0, TimeSpan.Zero)));
        // The last Friday of April skips an hour, so 24 real hours before
        // two in the afternoon is one in the afternoon the day before.
        Assert.Equal(new(2027, 4, 29, 13, 0, 0), CairoTime.Before(new(2027, 4, 30, 14, 0, 0), TimeSpan.FromHours(24)));
        // An impossible date doesn't throw.
        Assert.Equal(2200, CairoTime.FromInstant(DateTimeOffset.MaxValue).Year);
        Assert.Equal(2000, CairoTime.FromInstant(DateTimeOffset.MinValue).Year);
    }

    [Fact]
    public void Hours_after_midnight_belong_to_the_day_it_opened()
    {
        var week = new OpeningWeek(new Dictionary<DayOfWeek, OpenHours> { [DayOfWeek.Tuesday] = new(9 * 60, 2 * 60) });
        var tuesday = new DateOnly(2027, 1, 12);
        Assert.Equal(new(2027, 1, 13, 2, 0, 0), week.On(tuesday)!.Value.End);
        Assert.Null(week.On(tuesday.AddDays(1)));
        Assert.Equal(week.On(tuesday), week.Around(new(2027, 1, 13, 1, 30, 0)));
        Assert.Null(week.Around(new(2027, 1, 13, 2, 0, 0)));
        Assert.Equal(new(2027, 1, 19, 9, 0, 0), week.NextOpening(new(2027, 1, 13, 2, 0, 0)));
    }

    [Theory]
    [InlineData("smouha", true)]
    [InlineData("  SID gab ", true)]
    [InlineData("مدرسه", true)] // written "مدرسة"
    [InlineData("احمد", true)]  // written "أحمد"
    [InlineData("maadi", false)]
    public void Finds_what_people_type(string typed, bool found) =>
        Assert.Equal(found, SearchText.HasWords(typed, "Smouha", "Sidi Gaber", "مدرسة أحمد"));

    [Fact]
    public void Distances()
    {
        // Sidi Gaber to Smouha, in Alexandria: a bit more than a kilometer.
        var meters = new GeoPoint(31.2189, 29.9422).MetersTo(new(31.2110, 29.9500));
        Assert.InRange(meters, 1000, 1300);
        Assert.Equal(0, new GeoPoint(30, 31).MetersTo(new(30, 31)));
    }

    static Booking LongTerm(string? chargedBy, SpaceType type, int days, params int[] weekdays) => new()
    {
        Id = "b", CustomerId = "c", Kind = BookingKind.LongTerm, SpaceType = type, SpaceName = "X", ChargedBy = chargedBy,
        StartsAt = new(2027, 1, 10, 8, 0, 0, TimeSpan.Zero), EndsAt = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero),
        Until = days == 0 ? null : new(2027, 1, 10 + days, 8, 0, 0, TimeSpan.Zero), Weekdays = [.. weekdays],
    };

    [Fact]
    public void Long_bookings_hold_a_place_the_way_the_front_desk_counts_them()
    {
        var sunday = new DateOnly(2027, 1, 10);
        // By the month: all day, every day, and 30 days when no end is set.
        var rental = new RepeatingBooking(LongTerm("month", SpaceType.PrivateOffices, 0));
        Assert.Equal(new Session(new(sunday.Midnight(), sunday.AddDays(1).Midnight()), "X"), rental.On(sunday));
        Assert.NotNull(rental.On(sunday.AddDays(29)));
        Assert.Null(rental.On(sunday.AddDays(30)));
        // Sundays (7) and Tuesdays (2), from 10 to 2.
        var weekly = new RepeatingBooking(LongTerm("visit", SpaceType.Rooms, 20, 7, 2));
        Assert.Equal(new Session(new(new(2027, 1, 12, 10, 0, 0), new(2027, 1, 12, 14, 0, 0)), "X"), weekly.On(new(2027, 1, 12)));
        Assert.Null(weekly.On(new(2027, 1, 13)));
        // A pass holds no place at a set time.
        Assert.Null(new RepeatingBooking(LongTerm("pass", SpaceType.SharedArea, 20)).On(sunday));
        // Older rentals don't say how they are charged; a room without it isn't one.
        Assert.True(new RepeatingBooking(LongTerm(null, SpaceType.SharedArea, 0)).IsRental);
        Assert.False(new RepeatingBooking(LongTerm(null, SpaceType.Rooms, 0)).IsRental);
    }

    [Fact]
    public void Days_that_staff_moved_hold_their_new_time_and_place()
    {
        // In Cairo two hours later: every day from 10 to 2.
        static SessionChange Moved(int day, int from, int to, string? space = null, bool andUpcoming = false) => new()
        {
            StartsAt = new DateTimeOffset(2027, 1, day, 0, 0, 0, TimeSpan.Zero).AddHours(from - 2),
            EndsAt = new DateTimeOffset(2027, 1, day, 0, 0, 0, TimeSpan.Zero).AddHours(to - 2),
            SpaceName = space, AndUpcoming = andUpcoming,
        };
        static Session At(int day, int from, int to, string space)
        {
            var midnight = new DateOnly(2027, 1, day).Midnight();
            return new(new(midnight.AddHours(from), midnight.AddHours(to)), space);
        }
        var booking = LongTerm("visit", SpaceType.Rooms, 20);
        booking.SkippedDays = [new(2027, 1, 19, 8, 0, 0, TimeSpan.Zero)];
        booking.SessionChanges =
        [
            Moved(18, 20, 25, andUpcoming: true), // ends after midnight
            Moved(12, 16, 18),
            Moved(15, 11, 12, "Y", andUpcoming: true),
            Moved(20, 9, 10, "Z"),
            Moved(19, 9, 10, "Z"),
        ];
        var moved = new RepeatingBooking(booking);
        Assert.Equal(At(11, 10, 14, "X"), moved.On(new(2027, 1, 11))); // as it was booked
        Assert.Equal(At(12, 16, 18, "X"), moved.On(new(2027, 1, 12))); // that day only
        Assert.Equal(At(13, 10, 14, "X"), moved.On(new(2027, 1, 13)));
        Assert.Equal(At(16, 11, 12, "Y"), moved.On(new(2027, 1, 16))); // from the 15th on
        Assert.Equal(At(18, 20, 25, "X"), moved.On(new(2027, 1, 18))); // and again from the 18th
        Assert.Null(moved.On(new(2027, 1, 19))); // skipped, whatever else was changed
        Assert.Equal(At(20, 9, 10, "Z"), moved.On(new(2027, 1, 20))); // one day wins from the ones from a day on
        Assert.Equal(At(21, 20, 25, "X"), moved.On(new(2027, 1, 21)));
        Assert.Equal(["X", "Y", "Z"], moved.Spaces.Order());

        // A rental keeps its room until the day it has another one; a skipped day ends nothing.
        var rented = LongTerm("month", SpaceType.PrivateOffices, 20);
        rented.SkippedDays = booking.SkippedDays;
        DateOnly? KeepsUntil(int day, string name) =>
            new RepeatingBooking(rented).KeepsUntil(new(2027, 1, day), space => space == name);
        Assert.Equal(new(2027, 1, 30), KeepsUntil(12, "X"));
        rented.SessionChanges = [Moved(22, 0, 24, "Y"), Moved(25, 0, 24, "Y", andUpcoming: true)];
        Assert.Equal(new(2027, 1, 21), KeepsUntil(12, "X"));
        Assert.Null(KeepsUntil(12, "Y"));
        Assert.Equal(new(2027, 1, 22), KeepsUntil(22, "Y"));
        Assert.Equal(new(2027, 1, 24), KeepsUntil(23, "X"));
        Assert.Equal(new(2027, 1, 30), KeepsUntil(25, "Y"));
    }

    [Fact]
    public void Reads_the_setup_with_the_names_staff_see()
    {
        var setup = WorkspaceSetupReader.Read("""
            {"workspaceName":" Alex Lab ","hoursMode":"perDay",
             "schedule":[{"day":"Tue","isOpen":true,"opensAt":"09:00","closesAt":"02:00"},{"day":"Fri","isOpen":false,"opensAt":"09:00","closesAt":"17:00"}],
             "spaces":{
              "sharedArea":{"selected":true,"sharedAreas":[{"name":"","chairs":"12"},{"name":"Quiet","chairs":8},{"name":"quiet","chairs":"x"}]},
              "rooms":{"selected":true,"rooms":[{"name":" Room A ","seats":"6"},{"seats":"4"}]},
              "privateOffices":{"selected":false,"offices":[{"name":"Office","desks":"4"}]},
              "computers":{"selected":true,"computerCount":"28","computerNaming":"Letters"}}}
            """);
        Assert.Equal([new("Area 1", 12), new("Quiet", 8), new("quiet 3", 0)], setup.Units[SpaceType.SharedArea]);
        Assert.Equal([new("Room A", 6), new("Room 2", 4)], setup.Units[SpaceType.Rooms]);
        Assert.Empty(setup.Units[SpaceType.PrivateOffices]); // turned off
        Assert.Equal("Computer AB", setup.Units[SpaceType.Computers][27].Name);
        Assert.Equal(new OpenHours(540, 120), setup.Hours.Days[DayOfWeek.Tuesday]);
        Assert.False(setup.Hours.Days.ContainsKey(DayOfWeek.Friday));
        // An empty setup is closed and has nothing.
        var empty = WorkspaceSetupReader.Read("{}");
        Assert.Empty(empty.Hours.Days);
        Assert.All(empty.Units.Values, Assert.Empty);
    }
}
