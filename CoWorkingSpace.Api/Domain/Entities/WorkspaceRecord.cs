using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// A row the app owns and syncs: the id is made by the app (it works
/// offline), and the row belongs to one workspace. The primary key is
/// (WorkspaceId, Id), so rows of one workspace sit together on disk and an
/// owner can never read or overwrite another workspace's row.
/// </summary>
public abstract class WorkspaceRecord
{
    public const string IdPattern = @"^[A-Za-z0-9._:\-]{1,64}$";

    [Required, MaxLength(64), RegularExpression(IdPattern, ErrorMessage = "Ids use letters, digits and . _ : - (max 64).")]
    public required string Id { get; set; }

    /// <summary>Set by the server from the signed-in owner; ignored in requests.</summary>
    [JsonIgnore]
    public int WorkspaceId { get; set; }

    /// <summary>Last time the server saved this row.</summary>
    [JsonIgnore]
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>JSON enum values in camelCase, the same names the app uses ("oneTime").</summary>
public sealed class CamelEnumConverter<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    where T : struct, System.Enum;

[JsonConverter(typeof(CamelEnumConverter<SpaceType>))]
public enum SpaceType { SharedArea, Rooms, Computers, PrivateOffices, VirtualOffice, Other }

[JsonConverter(typeof(CamelEnumConverter<BookingKind>))]
public enum BookingKind { OneTime, LongTerm }

[JsonConverter(typeof(CamelEnumConverter<BookingStatus>))]
public enum BookingStatus { Reserved, Confirmed, Cancelled, Completed }

[JsonConverter(typeof(CamelEnumConverter<TaskRepeat>))]
public enum TaskRepeat { None, Daily, Weekly, Monthly }

[JsonConverter(typeof(CamelEnumConverter<MoneyEntryKind>))]
public enum MoneyEntryKind { Income, Expense }

[JsonConverter(typeof(CamelEnumConverter<BillFrequency>))]
public enum BillFrequency { OneTime, Weekly, Monthly, Yearly }

[JsonConverter(typeof(CamelEnumConverter<QuestionType>))]
public enum QuestionType { ShortText, MultipleChoice, Checkboxes }

[JsonConverter(typeof(CamelEnumConverter<QuestionTiming>))]
public enum QuestionTiming { CheckIn, CheckOut }

[JsonConverter(typeof(CamelEnumConverter<LinkEvery>))]
public enum LinkEvery { Visit, Month, FirstVisit }

[JsonConverter(typeof(CamelEnumConverter<ChangeTimes>))]
public enum ChangeTimes { Staff, Owner, Off }

[JsonConverter(typeof(CamelEnumConverter<AddPastVisits>))]
public enum AddPastVisits { Staff, Owner }

/// <summary>What staff may offer when a day of a long-term booking is taken (another time always can be).</summary>
[JsonConverter(typeof(CamelEnumConverter<ClashHandling>))]
public enum ClashHandling { Both, OtherPlace, Skip }

/// <summary>Money range accepted from the app.</summary>
public sealed class MoneyAttribute() : RangeAttribute(typeof(decimal), "-1000000000", "1000000000");

/// <summary>Limits how many items a list in a request may have.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class MaxItemsAttribute(int max) : ValidationAttribute($"At most {max} items.")
{
    public override bool IsValid(object? value) =>
        value is not System.Collections.ICollection list || list.Count <= max;
}
