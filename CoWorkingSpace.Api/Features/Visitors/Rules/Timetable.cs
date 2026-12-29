namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>
/// One place inside a space with its own calendar: a room, a shared area
/// with its seats, or one computer of many.
/// </summary>
public sealed record SpaceUnit(string Name, int Seats);

/// <summary>Seats somebody has for a while. In a room, one of these takes it all.</summary>
public readonly record struct BusyTime(TimeRange Time, int Seats = 1);

/// <summary>A time a visit could start, with the longest it could be; zero when it is full.</summary>
public readonly record struct StartTime(DateTime Time, TimeSpan Longest)
{
    public bool IsFree => Longest > TimeSpan.Zero;
}

/// <summary>
/// How free a space is through one day, cut into half-hour slots from
/// opening to closing. Everything is worked out once for each unit, in
/// O(slots + busy times):
///
/// 1. Each busy time adds its seats at its first slot and takes them off
///    after its last (a "difference array"). A running total then gives the
///    seats taken in every slot, without comparing slots with bookings.
/// 2. Going backwards from closing, each slot with room counts how many such
///    slots follow it. That answers "how long can I stay from here?" at once.
///
/// Seats of a shared area are the same for everyone, so they are counted.
/// Computers are not: a visit stays at one computer, so each has its own
/// calendar, and two people need two that are free the whole time.
/// </summary>
public sealed class Timetable
{
    static readonly TimeSpan Slot = VisitorRules.Slot;
    static readonly int Shortest = (int)(VisitorRules.ShortestVisit / Slot);

    readonly UnitDay[] _units;
    readonly int _people;
    readonly bool _oneEach;
    readonly int _count;
    /// <summary>The first slot that isn't over; the number of slots when the day is.</summary>
    readonly int _first;

    /// <param name="units">The calendars of the space.</param>
    /// <param name="hours">When it is open that day.</param>
    /// <param name="people">How many come together.</param>
    /// <param name="isWhole">Booked whole (a room), so any booking takes all of it.</param>
    /// <param name="now">What is over can't be booked.</param>
    /// <param name="busyIn">Who has a unit, and when.</param>
    public Timetable(
        IReadOnlyList<SpaceUnit> units, TimeRange hours, int people, bool isWhole, DateTime now,
        Func<SpaceUnit, IEnumerable<BusyTime>> busyIn)
    {
        Hours = hours;
        _people = people;
        _oneEach = units.Count > 1;
        _count = (int)(hours.Length / Slot);
        _first = now < hours.Start ? 0 : Math.Min(_count, (int)((now - hours.Start) / Slot));
        var needed = _oneEach ? 1 : people;
        _units = [.. units.Select(unit =>
        {
            var free = CountFreeSeats(unit.Seats, isWhole, busyIn(unit));
            var run = new int[_count + 1];
            for (var i = _count - 1; i >= _first; i--)
                run[i] = free[i] >= needed ? run[i + 1] + 1 : 0;
            return new UnitDay(unit, free, run);
        })];
    }

    sealed record UnitDay(SpaceUnit Unit, int[] FreeSeats, int[] FreeRun);

    public TimeRange Hours { get; }

    /// <summary>Every time a visit of an hour or more could start.</summary>
    public IEnumerable<StartTime> Starts()
    {
        for (var i = _first; i + Shortest <= _count; i++)
        {
            var run = RunFrom(i);
            yield return new(TimeOf(i), run >= Shortest ? Slot * run : TimeSpan.Zero);
        }
    }

    public DateTime? FirstFreeStart()
    {
        foreach (var start in Starts())
            if (start.IsFree) return start.Time;
        return null;
    }

    public bool IsFree(TimeRange time) => FreeSeats(time) is not null;

    /// <summary>The seats free during all of <paramref name="time"/>, or null when the visit doesn't fit.</summary>
    public int? FreeSeats(TimeRange time)
    {
        if (SlotsOf(time) is not var (first, slots) || RunFrom(first) < slots) return null;
        return _oneEach
            ? _units.Count(u => u.FreeRun[first] >= slots)
            : _units[0].FreeSeats.AsSpan(first, slots).ToArray().Min();
    }

    /// <summary>
    /// Which units a visit gets, or null when it doesn't fit. Takes the ones
    /// with the least free time left after it, so long gaps stay whole for
    /// longer visits.
    /// </summary>
    public IReadOnlyList<string>? Choose(TimeRange time)
    {
        if (!IsFree(time) || SlotsOf(time) is not var (first, slots)) return null;
        return [.. _units.Where(u => u.FreeRun[first] >= slots)
            .OrderBy(u => u.FreeRun[first])
            .Take(_oneEach ? _people : 1)
            .Select(u => u.Unit.Name)];
    }

    /// <summary>How many slots in a row have room for everyone, from <paramref name="slot"/>.</summary>
    int RunFrom(int slot)
    {
        if (!_oneEach) return _units.Length == 0 ? 0 : _units[0].FreeRun[slot];
        if (_people > _units.Length) return 0;
        // As long as the last of the people can stay.
        var runs = _units.Select(u => u.FreeRun[slot]).ToArray();
        Array.Sort(runs);
        return runs[^_people];
    }

    DateTime TimeOf(int slot) => Hours.Start + Slot * slot;

    /// <summary>The slots of <paramref name="time"/>, or null when it isn't on half hours inside the opening hours.</summary>
    (int First, int Slots)? SlotsOf(TimeRange time)
    {
        if (!Hours.Contains(time.Start) || time.End > Hours.End) return null;
        var first = (time.Start - Hours.Start) / Slot;
        var slots = Math.Ceiling(time.Length / Slot);
        if (first % 1 != 0 || slots <= 0 || first + slots > _count) return null;
        return ((int)first, (int)slots);
    }

    int[] CountFreeSeats(int seats, bool isWhole, IEnumerable<BusyTime> busy)
    {
        var change = new int[_count + 1];
        foreach (var one in busy)
        {
            // A slot that is only partly busy counts as busy.
            var first = Math.Clamp((int)Math.Floor((one.Time.Start - Hours.Start) / Slot), 0, _count);
            var after = Math.Clamp((int)Math.Ceiling((one.Time.End - Hours.Start) / Slot), 0, _count);
            if (first >= after) continue;
            change[first] += one.Seats;
            change[after] -= one.Seats;
        }
        var free = new int[_count];
        for (int i = 0, taken = 0; i < _count; i++)
        {
            taken += change[i];
            free[i] = taken == 0 ? seats : isWhole ? 0 : Math.Max(0, seats - taken);
        }
        return free;
    }
}
