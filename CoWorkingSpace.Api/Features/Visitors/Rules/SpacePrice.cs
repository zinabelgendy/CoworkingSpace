namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>
/// What an hour in a space costs in the app, in piastres so nothing is lost
/// to rounding (rules 2.1 to 2.3).
/// </summary>
/// <param name="Hourly">For a seat, or for the whole room.</param>
/// <param name="IsPerPerson">A seat: every person pays the hourly price.</param>
/// <param name="PeopleIncluded">A room: more people than this cost extra; null = never.</param>
/// <param name="EveryPeople">How many extra people one step is.</param>
/// <param name="ExtraHourly">What each step adds.</param>
public sealed record SpacePrice(
    int Hourly, bool IsPerPerson, int? PeopleIncluded = null, int EveryPeople = 1, int ExtraHourly = 0)
{
    public int HourlyFor(int people)
    {
        if (IsPerPerson) return Hourly * people;
        if (PeopleIncluded is not { } included || people <= included) return Hourly;
        // One extra person counts as a full step (rule 2.3).
        var steps = (people - included + EveryPeople - 1) / EveryPeople;
        return Hourly + ExtraHourly * steps;
    }

    /// <summary>Half hours cost half the hourly price (rule 2.6).</summary>
    public int ForVisit(TimeSpan length, int people) =>
        (int)Math.Round(HourlyFor(people) * (decimal)length.TotalMinutes / 60, MidpointRounding.AwayFromZero);
}
