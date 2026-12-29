using System.Globalization;
using System.Text.Json;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Places;

/// <summary>What visitors need from a workspace's setup: when it is open, and which spaces it has.</summary>
public sealed record WorkspaceSetupInfo(
    string? Name, OpeningWeek Hours, IReadOnlyDictionary<SpaceType, IReadOnlyList<SpaceUnit>> Units);

/// <summary>
/// Reads the setup the workspace app saves (setup_json.dart). Spaces have no
/// ids there: bookings and visits point to them by type and name, so they
/// must get exactly the names staff see (startup_setup_models.dart).
/// </summary>
/// <remarks>
/// Forgiving, like the app that writes it: numbers are saved as typed text,
/// and what is missing or not a number counts as nothing.
/// </remarks>
public static class WorkspaceSetupReader
{
    static readonly Dictionary<string, DayOfWeek> DayNames = new()
    {
        ["Mon"] = DayOfWeek.Monday, ["Tue"] = DayOfWeek.Tuesday, ["Wed"] = DayOfWeek.Wednesday,
        ["Thu"] = DayOfWeek.Thursday, ["Fri"] = DayOfWeek.Friday, ["Sat"] = DayOfWeek.Saturday,
        ["Sun"] = DayOfWeek.Sunday,
    };

    public static WorkspaceSetupInfo Read(string document)
    {
        using var json = JsonDocument.Parse(document);
        var setup = json.RootElement;
        var spaces = Child(setup, "spaces");
        IReadOnlyList<SpaceUnit> Of(string type, Func<JsonElement, IEnumerable<SpaceUnit>> read) =>
            Child(spaces, type) is { ValueKind: JsonValueKind.Object } space && IsTrue(space, "selected")
                ? [.. read(space)]
                : [];
        return new(
            Text(setup, "workspaceName"),
            Hours(setup),
            new Dictionary<SpaceType, IReadOnlyList<SpaceUnit>>
            {
                [SpaceType.SharedArea] = Of("sharedArea", SharedAreas),
                [SpaceType.Rooms] = Of("rooms", space => Named(space, "rooms", "Room", "seats")),
                [SpaceType.PrivateOffices] = Of("privateOffices", space => Named(space, "offices", "Office", "desks")),
                [SpaceType.Computers] = Of("computers", Computers),
                [SpaceType.Other] = Of("other", OtherUnits),
            });
    }

    static OpeningWeek Hours(JsonElement setup)
    {
        switch (Text(setup, "hoursMode"))
        {
            case "twentyFourHours":
                return OpeningWeek.Always;
            case "sameEveryDay" when Open(setup) is { } hours:
                return new(System.Enum.GetValues<DayOfWeek>().ToDictionary(day => day, _ => hours));
            case "perDay":
                var days = new Dictionary<DayOfWeek, OpenHours>();
                foreach (var day in Items(setup, "schedule"))
                    if (IsTrue(day, "isOpen") && Text(day, "day") is { } name &&
                        DayNames.TryGetValue(name, out var weekday) && Open(day) is { } open)
                        days[weekday] = open;
                return new(days);
            default:
                // Not known: closed, so nobody books a time that isn't there.
                return new(new Dictionary<DayOfWeek, OpenHours>());
        }
    }

    static OpenHours? Open(JsonElement day) =>
        Minutes(Text(day, "opensAt")) is { } opens && Minutes(Text(day, "closesAt")) is { } closes
            ? new(opens, closes)
            : null;

    /// <summary>"09:30" is 570.</summary>
    static int? Minutes(string? time) =>
        TimeOnly.TryParseExact(time, ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? t.Hour * 60 + t.Minute
            : null;

    /// <summary>An area without a name is "Area 2"; a name used twice gets its number too.</summary>
    static IEnumerable<SpaceUnit> SharedAreas(JsonElement space)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (i, area) in Items(space, "sharedAreas").Index())
        {
            var name = Name(area) ?? $"Area {i + 1}";
            if (!used.Add(name)) used.Add(name = $"{name} {i + 1}");
            yield return new(name, Number(area, "chairs"));
        }
    }

    static IEnumerable<SpaceUnit> Named(JsonElement space, string list, string word, string seats) =>
        Items(space, list).Index().Select(one =>
            new SpaceUnit(Name(one.Item) ?? $"{word} {one.Index + 1}", Number(one.Item, seats)));

    static IEnumerable<SpaceUnit> Computers(JsonElement space)
    {
        var naming = Text(space, "computerNaming");
        var names = Items(space, "computerNames").Select(n => n.ValueKind == JsonValueKind.String ? n.GetString() : null)
            .ToList();
        for (var i = 0; i < Number(space, "computerCount"); i++)
        {
            var own = naming == "Custom" && i < names.Count ? names[i]?.Trim() : null;
            yield return new(
                !string.IsNullOrEmpty(own) ? own
                    : naming == "Letters" ? $"Computer {Letters(i)}"
                    : $"Computer {i + 1}",
                Seats: 1);
        }
    }

    /// <summary>"Locker 1" … "Locker 5"; an item there is one of is just its name.</summary>
    static IEnumerable<SpaceUnit> OtherUnits(JsonElement space)
    {
        foreach (var item in Items(space, "otherItems"))
        {
            if (Name(item) is not { } name) continue;
            var count = Math.Max(1, Number(item, "quantity"));
            for (var n = 1; n <= count; n++) yield return new(count == 1 ? name : $"{name} {n}", Seats: 1);
        }
    }

    /// <summary>A, B … Z, AA, AB, like the columns of a spreadsheet.</summary>
    static string Letters(int index)
    {
        var letters = "";
        for (var n = index + 1; n > 0; n = (n - 1) / 26) letters = (char)('A' + (n - 1) % 26) + letters;
        return letters;
    }

    static string? Name(JsonElement item) => Text(item, "name")?.Trim() is { Length: > 0 } name ? name : null;

    static JsonElement Child(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var child) ? child : default;

    static string? Text(JsonElement parent, string name) =>
        Child(parent, name) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    static bool IsTrue(JsonElement parent, string name) => Child(parent, name).ValueKind == JsonValueKind.True;

    static IEnumerable<JsonElement> Items(JsonElement parent, string name) =>
        Child(parent, name) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : [];

    /// <summary>A whole number, saved as text or as a number; no more than a building can hold.</summary>
    static int Number(JsonElement parent, string name)
    {
        var child = Child(parent, name);
        var number = child.ValueKind switch
        {
            JsonValueKind.Number when child.TryGetInt32(out var n) => n,
            JsonValueKind.String when int.TryParse(
                child.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => n,
            _ => 0,
        };
        return Math.Clamp(number, 0, 10_000);
    }
}
