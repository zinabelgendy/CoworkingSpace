using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Tests.Rules;

public class TimetableTests
{
    static readonly DateOnly Day = new(2027, 1, 12);
    static readonly TimeRange Open = Between(9, 21);

    static DateTime At(double hour) => Day.Midnight().AddHours(hour);
    static TimeRange Between(double from, double to) => new(At(from), At(to));

    static Timetable Room(params TimeRange[] busy) => new(
        [new("Room A", 6)], Open, 4, isWhole: true, At(0), _ => busy.Select(time => new BusyTime(time)));

    static Timetable Area(int people, params BusyTime[] busy) => new(
        [new("Main", 10)], Open, people, isWhole: false, At(0), _ => busy);

    [Fact]
    public void A_room_is_taken_only_while_someone_has_it()
    {
        var table = Room(Between(12, 14));
        Assert.True(table.IsFree(Between(10, 12)));
        Assert.True(table.IsFree(Between(14, 16)));
        Assert.False(table.IsFree(Between(11, 13)));
        Assert.False(table.IsFree(Between(13, 13.5)));
        Assert.False(table.IsFree(Between(11, 15)));
    }

    [Fact]
    public void The_longest_visit_ends_at_the_next_booking_or_at_closing()
    {
        var starts = Room(Between(12, 14)).Starts().ToDictionary(start => start.Time, start => start.Longest);
        Assert.Equal(TimeSpan.FromHours(3), starts[At(9)]);
        Assert.Equal(TimeSpan.FromHours(1), starts[At(11)]);
        Assert.Equal(TimeSpan.Zero, starts[At(11.5)]); // only half an hour left: too short
        Assert.Equal(TimeSpan.Zero, starts[At(12)]);
        Assert.Equal(TimeSpan.FromHours(7), starts[At(14)]);
        Assert.Equal(At(20), starts.Keys.Max()); // the last one that still fits an hour
    }

    [Fact]
    public void A_slot_that_is_partly_busy_is_busy()
    {
        var table = Room(new TimeRange(At(12).AddMinutes(10), At(12).AddMinutes(40)));
        Assert.False(table.IsFree(Between(11.5, 12.5)));
        Assert.True(table.IsFree(Between(13, 14)));
    }

    [Fact]
    public void Seats_are_counted_and_the_fullest_moment_decides()
    {
        BusyTime[] busy = [new(Between(10, 12), 4), new(Between(11, 13), 5)];
        Assert.Equal(1, Area(1, busy).FreeSeats(Between(10, 13)));
        Assert.Equal(6, Area(1, busy).FreeSeats(Between(10, 11)));
        Assert.True(Area(1, busy).IsFree(Between(10, 13)));
        Assert.False(Area(2, busy).IsFree(Between(10, 13)));
    }

    [Fact]
    public void Two_people_need_two_computers_that_are_free_the_whole_time()
    {
        // Each computer is free for half of the visit, so two halves are free
        // at any moment, but nobody can stay at one.
        var busy = new Dictionary<string, TimeRange> { ["1"] = Between(10, 11), ["2"] = Between(11, 12) };
        Timetable Computers(int people) => new(
            [new("1", 1), new("2", 1), new("3", 1)], Open, people, isWhole: false, At(0),
            unit => busy.TryGetValue(unit.Name, out var time) ? [new BusyTime(time)] : []);
        Assert.True(Computers(1).IsFree(Between(10, 12)));
        Assert.False(Computers(2).IsFree(Between(10, 12)));
        Assert.Equal(["3"], Computers(1).Choose(Between(10, 12)));
        Assert.Equal(2, Computers(2).Choose(Between(10, 11))!.Count);
        Assert.False(Computers(4).IsFree(Between(15, 16)));
    }

    [Fact]
    public void A_short_visit_goes_where_it_wastes_the_least()
    {
        var table = new Timetable(
            [new("1", 1), new("2", 1)], Open, 1, isWhole: false, At(0),
            unit => unit.Name == "2" ? [new BusyTime(Between(11, 12))] : []);
        // Computer 2 has exactly this gap; computer 1 stays free all day.
        Assert.Equal(["2"], table.Choose(Between(9, 11)));
    }

    [Fact]
    public void What_is_over_or_outside_opening_hours_is_never_free()
    {
        var table = new Timetable([new("Room A", 6)], Open, 1, isWhole: true, At(12.25), _ => []);
        Assert.False(table.IsFree(Between(11, 12)));
        Assert.True(table.IsFree(Between(12, 13))); // the half hour that is going on
        Assert.False(table.IsFree(Between(8, 10)));
        Assert.False(table.IsFree(Between(20, 22)));
        Assert.Equal(At(12), table.FirstFreeStart());
        Assert.False(table.IsFree(new(At(14).AddMinutes(10), At(15).AddMinutes(10)))); // not on a half hour
    }

    [Fact]
    public void It_gives_the_same_answers_as_checking_every_booking_one_by_one()
    {
        var random = new Random(7);
        for (var round = 0; round < 300; round++)
        {
            var busy = Enumerable.Range(0, random.Next(0, 9)).Select(_ =>
            {
                var from = random.Next(8 * 2, 21 * 2);
                return new BusyTime(Between(from / 2.0, (from + random.Next(1, 8)) / 2.0), random.Next(1, 5));
            }).ToArray();
            var people = random.Next(1, 6);
            var table = Area(people, busy);
            for (var from = 9 * 2; from < 21 * 2; from++)
                for (var to = from + 1; to <= 21 * 2; to++)
                {
                    var least = Enumerable.Range(from, to - from).Min(slot =>
                        10 - busy.Where(one => one.Time.Overlaps(Between(slot / 2.0, (slot + 1) / 2.0))).Sum(one => one.Seats));
                    Assert.Equal(least >= people, table.IsFree(Between(from / 2.0, to / 2.0)));
                }
        }
    }
}
