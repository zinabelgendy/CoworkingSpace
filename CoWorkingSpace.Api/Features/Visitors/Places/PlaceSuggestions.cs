using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>A line under the search field while they type: an area, a type of space or a workspace.</summary>
/// <param name="Places">How many places it finds. Nothing with none is suggested.</param>
public sealed record Suggestion(int Places, SearchArea? Area = null, VisitorSpaceKind? Kind = null, ListedPlace? Place = null);

public sealed class PlaceSuggestions(IReadOnlyList<ListedPlace> places, IReadOnlyList<SearchArea> areas)
{
    static readonly Dictionary<VisitorSpaceKind, string[]> Words = new()
    {
        [VisitorSpaceKind.SharedArea] = ["shared area desk seat", "مساحة مشتركة مكتب"],
        [VisitorSpaceKind.MeetingRoom] = ["meeting room", "غرفة اجتماعات"],
        [VisitorSpaceKind.PrivateRoom] = ["private room office", "غرفة خاصة مكتب"],
        [VisitorSpaceKind.Computer] = ["computer", "كمبيوتر"],
        [VisitorSpaceKind.EventHall] = ["event hall", "قاعة مناسبات"],
    };

    public IReadOnlyList<Suggestion> For(string typed)
    {
        if (string.IsNullOrWhiteSpace(typed)) return [];
        var found = areas.Where(area => SearchText.HasWords(typed, area.Name.En, area.Name.Ar ?? ""))
            .Select(area => new Suggestion(PlacesNear(area), Area: area))
            .Concat(Words.Where(kind => SearchText.HasWords(typed, kind.Value))
                .Select(kind => new Suggestion(PlacesWith(kind.Key), Kind: kind.Key)))
            .Concat(places.Where(place => SearchText.HasWords(typed, place.Name))
                .Select(place => new Suggestion(1, Place: place)));
        return [.. found.Where(one => one.Places > 0).Take(VisitorRules.MostSuggestions)];
    }

    /// <summary>The areas that have places, for before they type anything.</summary>
    public IReadOnlyList<Suggestion> PopularAreas() =>
        [.. areas.Where(area => !area.IsLandmark).Select(area => new Suggestion(PlacesNear(area), Area: area))
            .Where(one => one.Places > 0).OrderByDescending(one => one.Places)];

    int PlacesNear(SearchArea area) => places.Count(place => place.IsNear(area));

    int PlacesWith(VisitorSpaceKind kind) => places.Count(place => place.Spaces.Any(space => space.Kind == kind));
}
