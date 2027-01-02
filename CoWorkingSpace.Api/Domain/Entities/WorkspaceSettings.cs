using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>Front-desk, invoice and WhatsApp settings: one row per workspace.</summary>
public class WorkspaceSettings
{
    [JsonIgnore] public int WorkspaceId { get; set; }
    [JsonIgnore] public DateTimeOffset UpdatedAt { get; set; }

    public bool AskOpeningCash { get; set; } = true;
    public bool ShowExpectedCashAtClose { get; set; }
    [MaxLength(32)] public string WhatsappNumber { get; set; } = "";
    [MaxLength(2000)] public string WhatsappMessage { get; set; } = "";
    [MaxLength(20)] public string InvoicePrefix { get; set; } = "";
    [MaxLength(500)] public string InvoiceFooter { get; set; } = "";
    public bool SendAfterCheckOut { get; set; }
    public bool AttachInvoice { get; set; } = true;
    [MaxLength(60)] public string LinkLabel { get; set; } = "";
    [MaxLength(500)] public string LinkUrl { get; set; } = "";
    [MaxLength(40)] public string TaxNumber { get; set; } = "";
    public LinkEvery LinkEvery { get; set; } = LinkEvery.Month;
    [MaxItems(30)] public List<string> InvoiceHidden { get; set; } = [];
    [MaxLength(10)] public string MessageLanguage { get; set; } = "";

    /// <summary>Changing place while inside: the place they leave is charged for the time used.</summary>
    public bool ChargeOnMove { get; set; } = true;
    /// <summary>Moving within this many minutes is free (0 = never).</summary>
    [Range(0, 600)] public int MoveFreeMinutes { get; set; }
    /// <summary>Price per hour for that time (0 = the place's own price).</summary>
    [Range(typeof(decimal), "0", "1000000")] public decimal MoveHourlyRate { get; set; }

    /// <summary>Staying past the agreed end time: the extra time is charged at check-out.</summary>
    public bool ChargeOvertime { get; set; } = true;
    /// <summary>Minutes past the end time that are free.</summary>
    [Range(0, 600)] public int OvertimeFreeMinutes { get; set; } = 10;
    /// <summary>Price per hour for extra time (0 = the place's own price).</summary>
    [Range(typeof(decimal), "0", "1000000")] public decimal OvertimeHourlyRate { get; set; }

    /// <summary>Who can change when someone came in or left.</summary>
    public ChangeTimes ChangeTimes { get; set; } = ChangeTimes.Staff;

    /// <summary>Who can add a visit that began earlier today.</summary>
    public AddPastVisits AddPastVisits { get; set; } = AddPastVisits.Staff;

    /// <summary>Staff have the Day log at the front desk (the owner always does).</summary>
    public bool StaffSeeDayLog { get; set; } = true;

    /// <summary>What to offer for a day of a long-term booking that is taken.</summary>
    public ClashHandling ClashHandling { get; set; } = ClashHandling.Both;
}
