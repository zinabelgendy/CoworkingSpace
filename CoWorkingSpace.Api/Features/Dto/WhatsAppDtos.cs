using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Dto;

/// <summary>From the owner's own Meta account. The token is kept encrypted.</summary>
public record ConnectWhatsAppRequest(
    [Required, RegularExpression(@"^\d{5,30}$", ErrorMessage = "The phone number ID is only digits. Copy it from Meta.")]
    string PhoneNumberId,
    [Required, RegularExpression(@"^\d{5,30}$", ErrorMessage = "The business account ID is only digits. Copy it from Meta.")]
    string BusinessAccountId,
    [Required, RegularExpression(@"^[A-Za-z0-9_\-|.]{20,2000}$", ErrorMessage = "The access token doesn't look right. Copy all of it from Meta.")]
    string AccessToken,
    [RegularExpression(@"^\d{6}$", ErrorMessage = "The PIN is 6 digits.")]
    string? Pin);

/// <summary>The message after check-out, with {First name} and the other words in it.</summary>
public record SubmitWhatsAppMessageRequest(
    [Required, RegularExpression("^(ar|en)$")] string Language,
    [Required, MaxLength(1024, ErrorMessage = "WhatsApp allows 1024 characters in a message.")] string Body,
    [MaxLength(25, ErrorMessage = "WhatsApp allows 25 characters on a button.")] string? LinkLabel,
    [MaxLength(2000)] string? LinkUrl,
    bool HasInvoice);

/// <summary>Words: "First name" → "Ahmed". Invoice: the PDF in base64.</summary>
public record SendWhatsAppMessageRequest(
    int MessageId,
    [Required, RegularExpression(@"^\+?\d{8,15}$", ErrorMessage = "Type their WhatsApp number.")] string To,
    [Required] Dictionary<string, string> Words,
    [MaxLength(120)] string? InvoiceName,
    byte[]? Invoice);

/// <summary>Messages: newest first.</summary>
public record WhatsAppState(
    bool Connected,
    string? Number = null,
    string? Name = null,
    DateTimeOffset? TokenExpiresAt = null,
    List<WhatsAppMessageState>? Messages = null);

public record WhatsAppMessageState(
    int Id, string Language, string Body, string LinkLabel, string LinkUrl,
    bool HasInvoice, WhatsAppMessageStatus Status, string? Reason);
