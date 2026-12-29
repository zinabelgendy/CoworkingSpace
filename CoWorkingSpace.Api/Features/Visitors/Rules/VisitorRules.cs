namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>
/// The numbers from "Flatseat app: rules and decisions", each with its rule.
/// The visitor app shows the same ones (flatseat_rules.dart); the server is
/// the one that decides with them (rule 1.3).
/// </summary>
public static class VisitorRules
{
    // Refunds
    public static readonly TimeSpan SeatRefundBefore = TimeSpan.FromHours(3);    // 3.1
    public static readonly TimeSpan RoomRefundBefore = TimeSpan.FromHours(24);   // 3.2
    public static readonly TimeSpan JustBooked = TimeSpan.FromMinutes(15);       // 3.3

    // Checkout
    public static readonly TimeSpan HoldLasts = TimeSpan.FromMinutes(10);        // 9.1

    // A free visit to see a private room
    public static readonly TimeSpan RoomTourLasts = TimeSpan.FromMinutes(15);    // 10.1
    /// <summary>
    /// Free visits one person can have ahead of them. Not in the rules: they
    /// cost nothing, so without a limit anyone could fill a workspace's day.
    /// </summary>
    public const int RoomToursAhead = 3;

    // Dates and times
    public static readonly TimeSpan Slot = TimeSpan.FromMinutes(30);             // 13.1
    public static readonly TimeSpan ShortestVisit = TimeSpan.FromHours(1);       // 13.2
    public const int BookAheadMonths = 3;                                        // 13.3
    /// <summary>The most days one search or booking can ask for at once.</summary>
    public const int MostDays = 31;
    public const int MostPeople = 1000;

    // The login code
    public const int CodeLength = 6;                                             // 14.2
    public static readonly TimeSpan CodeLasts = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan SendCodeAgainAfter = TimeSpan.FromSeconds(30); // 14.4
    public const int CodesPerHour = 5;
    public const int CodesPerDay = 10;
    public const int WrongCodesAllowed = 5;                                      // 14.5
    public static readonly TimeSpan WaitAfterWrongCodes = TimeSpan.FromMinutes(10); // 14.5

    // Search
    /// <summary>How far a place can be from the area they searched.</summary>
    public const double NearAreaMeters = 2500;
    /// <summary>"Per day" in the price filter counts this many hours. Not in the rules: ask Fadl.</summary>
    public const int HoursInDay = 8;
    public const int MostSuggestions = 20;
    /// <summary>The most places one answer holds.</summary>
    public const int MostPlaces = 60;
}
