using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoWorkingSpace.Api.Features.Services;

public sealed class LocationCatalog
{
    public const int EgyptCountryId = 65;

    private readonly Dictionary<int, IReadOnlyList<LocationOption>> _statesByCountry;
    private readonly Dictionary<int, IReadOnlyList<LocationOption>> _citiesByState;
    private readonly Dictionary<int, HashSet<int>> _cityIdsByState;
    private readonly HashSet<int> _stateIds;
    private readonly Dictionary<int, int> _countryByState;
    private readonly Dictionary<int, string> _currencyByCountry = [];

    private LocationCatalog(List<CatalogCountry> countries)
    {
        // The catalog has no currencies, so match each country's English name
        // to .NET's region data (ISO 4217 code). Unmatched countries get none.
        var currencyByName = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(TryGetRegion)
            .OfType<RegionInfo>()
            .GroupBy(region => region.EnglishName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().ISOCurrencySymbol, StringComparer.OrdinalIgnoreCase);
        foreach (var country in countries)
            if (currencyByName.TryGetValue(country.Name, out var currency))
                _currencyByCountry[country.Id] = currency;
        _currencyByCountry[EgyptCountryId] = "EGP";

        var countryIds = new HashSet<int>();
        _statesByCountry = [];
        _citiesByState = [];
        _cityIdsByState = [];
        _stateIds = [];
        _countryByState = [];

        foreach (var country in countries)
        {
            if (country.Id <= 0 || string.IsNullOrWhiteSpace(country.Name) || !countryIds.Add(country.Id))
                throw new InvalidDataException("The location catalog contains an invalid or duplicate country.");

            var stateIds = new HashSet<int>();
            var states = new List<LocationOption>();
            foreach (var state in country.States)
            {
                if (state.Id <= 0 || string.IsNullOrWhiteSpace(state.Name) || !stateIds.Add(state.Id) || !_stateIds.Add(state.Id))
                    throw new InvalidDataException($"The location catalog contains an invalid or duplicate state in {country.Name}.");

                var cityIds = new HashSet<int>();
                var cities = state.Cities.Select(city =>
                {
                    if (city.Id <= 0 || string.IsNullOrWhiteSpace(city.Name) || !cityIds.Add(city.Id))
                        throw new InvalidDataException($"The location catalog contains an invalid or duplicate city in {state.Name}.");

                    return new LocationOption(city.Id, city.Name, city.NameAr ?? city.Name);
                }).OrderBy(city => city.Name, StringComparer.OrdinalIgnoreCase).ToArray();

                states.Add(new LocationOption(state.Id, state.Name, state.NameAr ?? state.Name));
                _citiesByState.Add(state.Id, cities);
                _cityIdsByState.Add(state.Id, cities.Select(city => city.Id).ToHashSet());
                _countryByState.Add(state.Id, country.Id);
            }

            _statesByCountry.Add(country.Id, states.OrderBy(state => state.Name, StringComparer.OrdinalIgnoreCase).ToArray());
        }

        Countries = countries
            .Select(country => new LocationOption(country.Id, country.Name, country.NameAr ?? country.Name))
            .OrderBy(country => country.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<LocationOption> Countries { get; }

    public static LocationCatalog Load(string filePath)
    {
        var json = File.ReadAllText(filePath);
        var countries = JsonSerializer.Deserialize<List<CatalogCountry>>(
            json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (countries is null || countries.Count == 0)
            throw new InvalidDataException("The bundled location catalog is empty or invalid.");

        return new LocationCatalog(countries);
    }

    public bool TryGetStates(int countryId, out IReadOnlyList<LocationOption> states) =>
        TryGet(_statesByCountry, countryId, out states);

    public bool TryGetCities(int stateId, out IReadOnlyList<LocationOption> cities) =>
        TryGet(_citiesByState, stateId, out cities);

    public bool ContainsState(int stateId) => _stateIds.Contains(stateId);

    public bool ContainsCity(int stateId, int cityId) =>
        _cityIdsByState.TryGetValue(stateId, out var cityIds) && cityIds.Contains(cityId);

    public bool TryGetCountryId(int stateId, out int countryId) =>
        _countryByState.TryGetValue(stateId, out countryId);

    /// <summary>English names; null for what isn't set or isn't known.</summary>
    public (string? Country, string? State, string? City) NamesOf(int? countryId, int? stateId, int? cityId)
    {
        static string? Name(IEnumerable<LocationOption> options, int? id) =>
            options.FirstOrDefault(o => o.Id == id)?.Name;
        return (
            Name(Countries, countryId),
            TryGetStates(countryId ?? 0, out var states) ? Name(states, stateId) : null,
            TryGetCities(stateId ?? 0, out var cities) ? Name(cities, cityId) : null);
    }

    public bool TryGetCurrency(int countryId, out string currency) =>
        _currencyByCountry.TryGetValue(countryId, out currency!);

    private static RegionInfo? TryGetRegion(CultureInfo culture)
    {
        try { return new RegionInfo(culture.Name); }
        catch (ArgumentException) { return null; }
    }

    private static bool TryGet(
        IReadOnlyDictionary<int, IReadOnlyList<LocationOption>> source,
        int id,
        out IReadOnlyList<LocationOption> items)
    {
        if (source.TryGetValue(id, out var found))
        {
            items = found;
            return true;
        }

        items = Array.Empty<LocationOption>();
        return false;
    }

    private sealed record CatalogCountry(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("nameAr")] string? NameAr,
        [property: JsonPropertyName("states")] List<CatalogState> States);

    private sealed record CatalogState(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("nameAr")] string? NameAr,
        [property: JsonPropertyName("cities")] List<CatalogCity> Cities);

    private sealed record CatalogCity(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("nameAr")] string? NameAr);
}

public sealed record LocationOption(int Id, string Name, string NameAr);
