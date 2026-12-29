using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Places;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Api;

// Questions

public enum WhenKind { AnyTime, Now, Days, Month }

/// <summary>When they want to come, and how many.</summary>
public class WhenRequest : IValidatableObject
{
    public WhenKind When { get; set; }
    public List<DateOnly> Days { get; set; } = [];
    /// <summary>Minutes after midnight, the same on every day.</summary>
    [Range(0, 1439)] public int? From { get; set; }
    /// <summary>Past 1440 when it ends after midnight; left out for "until closing".</summary>
    [Range(1, 2880)] public int? To { get; set; }
    [Range(1, VisitorRules.MostPeople)] public int People { get; set; } = 1;

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (When != WhenKind.Days) yield break;
        if (Days.Count is < 1 or > VisitorRules.MostDays || Days.Distinct().Count() != Days.Count)
            yield return new($"Choose 1 to {VisitorRules.MostDays} different days.", [nameof(Days)]);
        var today = context.GetRequiredService<TimeProvider>().Now();
        if (Days.Any(day => day < today.Day() || day > SpaceCalendar.LastDay(today)))
            yield return new($"Choose days from today to {VisitorRules.BookAheadMonths} months ahead.", [nameof(Days)]);
        if (From is null) yield return new("Choose a time.", [nameof(From)]);
        if (To <= From) yield return new("It ends before it starts.", [nameof(To)]);
    }

    public When ToWhen() => When switch
    {
        WhenKind.Now => new When.RightNow(),
        WhenKind.Month => new When.ByTheMonth(),
        WhenKind.Days => new When.OnDays([.. Days.Order()], From!.Value, To),
        _ => new When.AnyTime(),
    };
}

/// <summary>A search. Everything is optional.</summary>
public sealed class SearchRequest : WhenRequest
{
    /// <summary>An area or a landmark, by its id.</summary>
    [MaxLength(60)] public string? Area { get; set; }
    [MaxLength(10)] public List<VisitorSpaceKind> Kinds { get; set; } = [];
    public PriceUnit Unit { get; set; }
    /// <summary>Whole pounds.</summary>
    [Range(0, 10_000_000)] public int? PriceFrom { get; set; }
    [Range(0, 10_000_000)] public int? PriceTo { get; set; }
    [Range(0, 5)] public double? Rating { get; set; }
    public bool OpenAllNight { get; set; }
    public bool OpenOnFriday { get; set; }
    [MaxLength(40)] public List<Amenity> Amenities { get; set; } = [];
    public SortBy Sort { get; set; }

    public SearchQuery ToQuery(SearchArea? area, GeoPoint? from) => new(
        area, from, ToWhen(), People, Kinds.ToHashSet(),
        new(Unit, PriceFrom is null && PriceTo is null ? null : (PriceFrom ?? 0, PriceTo ?? int.MaxValue),
            Rating, OpenAllNight, OpenOnFriday, [.. Amenities.Distinct()]),
        Sort);
}

// Answers

/// <param name="Weekday">1 is Monday, 7 is Sunday.</param>
/// <param name="Opens">Minutes after midnight, like <paramref name="Closes"/>. Closing at or before opening is after midnight.</param>
public sealed record DayHoursDto(int Weekday, int Opens, int Closes);

public sealed record HoursDto(bool AlwaysOpen, IReadOnlyList<DayHoursDto>? Days)
{
    public static HoursDto Of(OpeningWeek week) => week.IsAlwaysOpen
        ? new(true, null)
        : new(false, [.. week.Days
            .Select(day => new DayHoursDto(day.Key == DayOfWeek.Sunday ? 7 : (int)day.Key, day.Value.Opens, day.Value.Closes))
            .OrderBy(day => day.Weekday)]);
}

public sealed record PriceDto(int Hourly, bool IsPerPerson, int? PeopleIncluded, int? EveryPeople, int? ExtraHourly)
{
    public static PriceDto? Of(SpacePrice? price) => price is null ? null
        : price.PeopleIncluded is null ? new(price.Hourly, price.IsPerPerson, null, null, null)
        : new(price.Hourly, price.IsPerPerson, price.PeopleIncluded, price.EveryPeople, price.ExtraHourly);
}

/// <param name="FreeFrom">Left out when it is free now.</param>
public sealed record MonthlyDto(int Price, int? SquareMeters, DateOnly? FreeFrom);

public sealed record SpaceDto(
    string Id, VisitorSpaceKind Kind, string Name, int Capacity, PriceDto? Price, MonthlyDto? Monthly,
    IReadOnlyList<Amenity> Amenities)
{
    public static SpaceDto Of(ListedSpace space, LiveStatus? status) => new(
        space.Id, space.Kind, space.Name, space.Capacity, PriceDto.Of(space.Price),
        space.Monthly is { } monthly
            ? new(monthly.Price, monthly.SquareMeters, (status as LiveStatus.FreeFrom)?.Day)
            : null,
        space.Amenities);
}

/// <summary>What a card in the results shows of a workspace.</summary>
public sealed record WorkspaceCardDto(
    string Id, string Name, LocalText Area, double Latitude, double Longitude, HoursDto Hours, bool IsPopular)
{
    public static WorkspaceCardDto Of(ListedPlace place) => new(
        place.Id, place.Name, place.Area.Name, place.Location.Latitude, place.Location.Longitude,
        HoursDto.Of(place.Hours), place.IsPopular);
}

/// <summary>The whole page of a workspace.</summary>
public sealed record WorkspaceDto(
    string Id, string Name, LocalText Area, LocalText Address, LocalText Landmark, double Latitude, double Longitude,
    string Phone, LocalText About, HoursDto Hours, bool IsPopular, IReadOnlyList<Amenity> Amenities,
    IReadOnlyList<LocalText> HouseRules, IReadOnlyList<SpaceDto> Spaces)
{
    public static WorkspaceDto Of(ListedPlace place, IReadOnlyDictionary<string, LiveStatus> statuses) => new(
        place.Id, place.Name, place.Area.Name, place.Address, place.Landmark, place.Location.Latitude,
        place.Location.Longitude, place.Phone, place.About, HoursDto.Of(place.Hours), place.IsPopular, place.Amenities,
        place.HouseRules, [.. place.Spaces.Select(space => SpaceDto.Of(space, statuses.GetValueOrDefault(space.Id)))]);
}

/// <summary><paramref name="Type"/> says which of the others are there.</summary>
public sealed record StatusDto(
    string Type, int? Seats = null, bool? IsNow = null, int? Free = null, int? Total = null,
    IReadOnlyList<DateOnly>? FullDays = null, DateTime? Time = null, DateOnly? Day = null)
{
    public static StatusDto Of(LiveStatus status) => status switch
    {
        LiveStatus.Available one => new("available", Seats: one.Seats, IsNow: one.IsNow),
        LiveStatus.AvailableOnDays one => new("availableOnDays", Free: one.Free, Total: one.Total, FullDays: one.FullDays),
        LiveStatus.FreeAt one => new("freeAt", Time: one.Time),
        LiveStatus.BookedAtThatTime => new("bookedAtThatTime"),
        LiveStatus.BookedAllDay => new("bookedAllDay"),
        LiveStatus.FreeFrom one => new("freeFrom", Day: one.Day),
        LiveStatus.OpensAt one => new("opensAt", Time: one.Time),
        _ => throw new InvalidOperationException($"Unknown status {status}."),
    };
}

public sealed record CardPriceDto(int Amount, PriceUnit? Unit, int? Days);

public sealed record HitDto(WorkspaceCardDto Workspace, SpaceDto Space, StatusDto Status, CardPriceDto Price, int? Meters)
{
    public static HitDto Of(SearchHit hit) => new(
        WorkspaceCardDto.Of(hit.Place), SpaceDto.Of(hit.Space, hit.Status), StatusDto.Of(hit.Status),
        new(hit.Price.Amount, hit.Price.Unit, hit.Price.Days), hit.Meters is { } meters ? (int)Math.Round(meters) : null);

    public static IReadOnlyList<HitDto> Of(IEnumerable<SearchHit> hits) => [.. hits.Select(Of)];
}

/// <param name="Type">"freeLater" with a hit and a time, or "removeFilter" with the filter and how many places there are without it.</param>
public sealed record AdviceDto(
    string Type, HitDto? Hit = null, DateTime? Time = null, FilterKind? Filter = null, Amenity? Amenity = null, int? Places = null)
{
    public static AdviceDto? Of(SearchAdvice? advice) => advice switch
    {
        SearchAdvice.FreeLater one => new("freeLater", Hit: HitDto.Of(one.Hit), Time: one.Time),
        SearchAdvice.RemoveFilter one => new("removeFilter", Filter: one.Filter, Amenity: one.Amenity, Places: one.Places),
        _ => null,
    };
}

/// <param name="Others">Other places worth seeing, when there are no hits.</param>
public sealed record SearchDto(IReadOnlyList<HitDto> Hits, AdviceDto? Advice, IReadOnlyList<HitDto>? Others)
{
    public static SearchDto Of(SearchResults results) => new(
        HitDto.Of(results.Hits), AdviceDto.Of(results.Advice), results.Others is null ? null : HitDto.Of(results.Others));
}

public sealed record HomeDto(IReadOnlyList<HitDto> Nearby, IReadOnlyList<HitDto> Popular);

public sealed record AreaDto(string Id, LocalText Name, bool IsLandmark, int Places);

public sealed record NamedWorkspaceDto(string Id, string Name, LocalText Area);

/// <summary>One of the three: an area, a type of space, or a workspace.</summary>
public sealed record SuggestionDto(int Places, AreaDto? Area, VisitorSpaceKind? Kind, NamedWorkspaceDto? Workspace)
{
    public static SuggestionDto Of(Suggestion one) => new(
        one.Places,
        one.Area is { } area ? new(area.Id, area.Name, area.IsLandmark, one.Places) : null,
        one.Kind,
        one.Place is { } place ? new(place.Id, place.Name, place.Area.Name) : null);
}

/// <param name="Longest">The longest visit from here in minutes; 0 when it is full.</param>
public sealed record StartDto(DateTime Time, int Longest);

/// <summary>Left out <paramref name="Opens"/> and <paramref name="Closes"/>: closed.</summary>
public sealed record DayTimesDto(DateTime? Opens, DateTime? Closes, IReadOnlyList<StartDto> Starts)
{
    public static DayTimesDto Of(DayTimes times) => new(
        times.Hours?.Start, times.Hours?.End,
        [.. times.Starts.Select(start => new StartDto(start.Time, (int)start.Longest.TotalMinutes))]);
}
