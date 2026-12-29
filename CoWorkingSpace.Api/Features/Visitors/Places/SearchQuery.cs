using System.Text.Json.Serialization;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>When they want to come (rule 12.3).</summary>
public abstract record When
{
    public sealed record AnyTime : When;
    public sealed record RightNow : When;
    public sealed record ByTheMonth : When;

    /// <summary>The same time on one or more days, in minutes after midnight.</summary>
    /// <param name="To">Past 24 hours when it ends after midnight; null = until closing.</param>
    public sealed record OnDays(IReadOnlyList<DateOnly> Days, int From, int? To) : When;
}

[JsonConverter(typeof(CamelEnumConverter<PriceUnit>))]
public enum PriceUnit { PerHour, PerDay, PerMonth }

[JsonConverter(typeof(CamelEnumConverter<SortBy>))]
public enum SortBy { Nearest, LowestPrice, TopRated }

/// <summary>One filter that is on, to say which one to remove (rule 12.8).</summary>
[JsonConverter(typeof(CamelEnumConverter<FilterKind>))]
public enum FilterKind { Price, Rating, OpenAllNight, OpenOnFriday, Amenity }

/// <summary>What the filter can narrow. The type of space is chosen apart.</summary>
/// <param name="Price">Whole pounds, both ends included.</param>
public sealed record SearchFilters(
    PriceUnit Unit, (int From, int To)? Price, double? LowestRating, bool OpenAllNight, bool OpenOnFriday,
    IReadOnlyList<Amenity> Amenities)
{
    public static readonly SearchFilters None = new(PriceUnit.PerHour, null, null, false, false, []);

    /// <summary>Every filter that is on, each with the filters that stay without it.</summary>
    public IEnumerable<(FilterKind Kind, Amenity? Amenity, SearchFilters Without)> Active()
    {
        if (Price is not null) yield return (FilterKind.Price, null, this with { Price = null });
        if (LowestRating is not null) yield return (FilterKind.Rating, null, this with { LowestRating = null });
        if (OpenAllNight) yield return (FilterKind.OpenAllNight, null, this with { OpenAllNight = false });
        if (OpenOnFriday) yield return (FilterKind.OpenOnFriday, null, this with { OpenOnFriday = false });
        foreach (var one in Amenities)
            yield return (FilterKind.Amenity, one, this with { Amenities = [.. Amenities.Where(a => a != one)] });
    }
}

/// <summary>Everything a search asks.</summary>
/// <param name="Area">Null = everywhere.</param>
/// <param name="From">Where they are, when they let the app know.</param>
/// <param name="Kinds">Empty = every type of space.</param>
public sealed record SearchQuery(
    SearchArea? Area, GeoPoint? From, When When, int People, IReadOnlySet<VisitorSpaceKind> Kinds,
    SearchFilters Filters, SortBy Sort)
{
    public static SearchQuery Everything(GeoPoint? from) =>
        new(null, from, new When.AnyTime(), 1, new HashSet<VisitorSpaceKind>(), SearchFilters.None, SortBy.Nearest);

    public IEnumerable<DateOnly> Days => When is When.OnDays visit ? visit.Days : [];
}
