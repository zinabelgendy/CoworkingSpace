using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// The workspace's own number on Meta's WhatsApp Business Platform: messages
/// go out from it and Meta bills the owner. One row per workspace.
/// </summary>
public class WhatsAppConnection
{
    public int WorkspaceId { get; set; }
    [MaxLength(32)] public string PhoneNumberId { get; set; } = "";
    [MaxLength(32)] public string BusinessAccountId { get; set; } = "";
    [MaxLength(32)] public string AppId { get; set; } = "";

    /// <summary>Encrypted (see WhatsAppService); never sent back to the app.</summary>
    [MaxLength(4000)] public string AccessToken { get; set; } = "";
    /// <summary>When Meta ends the token; null when it never does.</summary>
    public DateTimeOffset? TokenExpiresAt { get; set; }

    /// <summary>"+20 100 123 4567", and below it the name customers see.</summary>
    [MaxLength(32)] public string Number { get; set; } = "";
    [MaxLength(200)] public string Name { get; set; } = "";
    public DateTimeOffset ConnectedAt { get; set; }
}

/// <summary>
/// A wording sent to WhatsApp for approval (a "template"). Only approved
/// wordings can be sent to customers. An older approved one is used while
/// the newest waits.
/// </summary>
public class WhatsAppMessage
{
    public int Id { get; set; }
    public int WorkspaceId { get; set; }
    [MaxLength(100)] public string TemplateName { get; set; } = "";
    /// <summary>"ar" or "en".</summary>
    [MaxLength(10)] public string Language { get; set; } = "";
    /// <summary>With {First name} and the other words, as the owner typed it.</summary>
    [MaxLength(2000)] public string Body { get; set; } = "";
    /// <summary>The button under the message; both empty without one.</summary>
    [MaxLength(60)] public string LinkLabel { get; set; } = "";
    [MaxLength(2000)] public string LinkUrl { get; set; } = "";
    public bool HasInvoice { get; set; }
    public WhatsAppMessageStatus Status { get; set; }
    /// <summary>Why WhatsApp refused it.</summary>
    [MaxLength(500)] public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

[JsonConverter(typeof(CamelEnumConverter<WhatsAppMessageStatus>))]
public enum WhatsAppMessageStatus { Pending, Approved, Rejected }
