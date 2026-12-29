using System.Text.Json.Serialization;
using CoWorkingSpace.Api.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Features.Visitors.Rules;

namespace CoWorkingSpace.Api.Features.Visitors.Entities;

/// <summary>
/// A place kept for someone while they check out (rule 9.1). It ends by its
/// time, so nothing has to run to free the place.
/// </summary>
public class Hold
{
    public Guid Id { get; set; }
    /// <summary>One hold for each phone (rule 9.15).</summary>
    public Guid SessionId { get; set; }
    public int SpaceListingId { get; set; }
    public int People { get; set; }
    /// <summary>In piastres, from when Checkout opened (rule 2.10).</summary>
    public int Price { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public List<HoldTime> Times { get; set; } = [];
}

/// <summary>One visit of a hold.</summary>
public class HoldTime
{
    public long Id { get; set; }
    public Guid HoldId { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    /// <summary>The room, the shared area, or which computers.</summary>
    public List<string> Units { get; set; } = [];
}

/// <summary>
/// Something booked in the app. The front desk has it too, as a normal
/// <see cref="Domain.Entities.Booking"/> for each day, and that one is what
/// counts: if staff move or cancel it, the visitor sees that.
/// </summary>
public class AppBooking
{
    public Guid Id { get; set; }
    [MaxLength(RandomId.Length)] public string PublicId { get; set; } = RandomId.New();

    /// <summary>The account it is in. Null while it is only a guest's.</summary>
    public Guid? VisitorId { get; set; }
    /// <summary>The phone a guest booked it on, which keeps seeing it. Null when they were signed in.</summary>
    public Guid? SessionId { get; set; }

    public AppBookingKind Kind { get; set; }
    public int WorkspaceId { get; set; }
    public int SpaceListingId { get; set; }
    // As they were then, so an old booking can still be read when the
    // workspace is no longer listed.
    [MaxLength(120)] public string WorkspaceName { get; set; } = "";
    [MaxLength(120)] public string SpaceName { get; set; } = "";
    public VisitorSpaceKind SpaceKind { get; set; }

    public int People { get; set; }
    [MaxLength(120)] public string ContactName { get; set; } = "";
    [MaxLength(11)] public string ContactPhone { get; set; } = "";
    public DateTimeOffset BookedAt { get; set; }
    public List<AppBookingDay> Days { get; set; } = [];
}

/// <summary>One day of an <see cref="AppBooking"/>: each can change alone (rule 6.3).</summary>
public class AppBookingDay
{
    public long Id { get; set; }
    public Guid AppBookingId { get; set; }
    /// <summary>The front desk's booking (with <see cref="AppBooking.WorkspaceId"/>).</summary>
    [MaxLength(64)] public string BookingId { get; set; } = "";
    /// <summary>The time agreed with the visitor. Only used when the front desk's booking is gone.</summary>
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    /// <summary>What was paid, in piastres.</summary>
    public int Price { get; set; }
    /// <summary>When the visitor cancelled it. A workspace cancels the front desk's booking instead.</summary>
    public DateTimeOffset? CancelledAt { get; set; }
}

[JsonConverter(typeof(CamelEnumConverter<VisitorMessageKind>))]
public enum VisitorMessageKind { Reminder, WorkspaceCancelled }

/// <summary>An Inbox message about a booking. Never an ad (rule 15.3).</summary>
public class VisitorMessage
{
    public Guid Id { get; set; }
    public Guid AppBookingId { get; set; }
    public VisitorMessageKind Kind { get; set; }
    /// <summary>The visit it is about. With the booking and the kind it is unique, so nothing is ever sent twice.</summary>
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
