using System.Text.Json.Serialization;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// The Flatseat plan a workspace pays us for. Not to be confused with
/// <see cref="Plan"/>: what a workspace sells to its own customers.
/// </summary>
[JsonConverter(typeof(CamelEnumConverter<SubscriptionPlan>))]
public enum SubscriptionPlan { Free, Plus, Pro }

[JsonConverter(typeof(CamelEnumConverter<SubscriptionBilling>))]
public enum SubscriptionBilling { Monthly, Yearly }

public static class SubscriptionRules
{
    /// <summary>
    /// Whether a paid plan is running. It stops by itself after its last paid
    /// day: the workspace is then back on what the free plan has.
    /// </summary>
    public static bool IsRunning(SubscriptionPlan plan, DateOnly? paidUntil, DateTimeOffset now) =>
        plan != SubscriptionPlan.Free && !(paidUntil < Today(now));

    /// <summary>A month of a plan, and each free month of an offer, is 30 days.</summary>
    public const int DaysAMonth = 30;

    /// <summary>
    /// The last paid day of one payment from <paramref name="from"/>, with the
    /// offer's free months on top: monthly is 30 days, with one month free 60.
    /// Yearly is one year, and 30 days for each free month.
    /// </summary>
    public static DateOnly PaidUntil(DateOnly from, SubscriptionBilling billing, int freeMonths) =>
        (billing == SubscriptionBilling.Yearly ? from.AddYears(1) : from.AddDays(DaysAMonth))
            .AddDays(DaysAMonth * Math.Max(0, freeMonths));

    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);
}
