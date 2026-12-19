using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>
/// The workspace's own WhatsApp number: connect it, get the message approved,
/// send it. All of that needs a paid plan.
/// </summary>
[ApiController]
[Route("api/whatsapp")]
[Authorize(Roles = "Owner")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
public class WhatsAppController(WhatsAppService whatsApp, ICurrentWorkspace workspace) : ControllerBase
{
    /// <summary>refresh=true asks WhatsApp about every wording, not only the waiting ones.</summary>
    [HttpGet]
    public Task<WhatsAppState> Get(CancellationToken ct, [FromQuery] bool refresh = false) =>
        whatsApp.StateAsync(refresh, ct);

    [HttpPut]
    [EnableRateLimiting(RateLimits.WhatsAppSetup)]
    public async Task<WhatsAppState> Connect(ConnectWhatsAppRequest req, CancellationToken ct)
    {
        await workspace.RequirePlanAsync(SubscriptionPlan.Plus);
        return await whatsApp.ConnectAsync(req, ct);
    }

    [HttpDelete]
    public async Task<IActionResult> Disconnect(CancellationToken ct)
    {
        await whatsApp.DisconnectAsync(ct);
        return NoContent();
    }

    /// <summary>Sends the wording to WhatsApp for approval.</summary>
    [HttpPost("messages")]
    [EnableRateLimiting(RateLimits.WhatsAppSetup)]
    public async Task<WhatsAppState> Submit(SubmitWhatsAppMessageRequest req, CancellationToken ct)
    {
        await workspace.RequirePlanAsync(SubscriptionPlan.Plus);
        return await whatsApp.SubmitAsync(req, ct);
    }

    /// <summary>
    /// Sends an approved message to one customer. An answer means WhatsApp
    /// took it; whether it arrived isn't known here.
    /// </summary>
    [HttpPost("send")]
    [EnableRateLimiting(RateLimits.WhatsAppSend)]
    [RequestSizeLimit(8_000_000)] // the invoice PDF
    public async Task<IActionResult> Send(SendWhatsAppMessageRequest req, CancellationToken ct)
    {
        await workspace.RequirePlanAsync(SubscriptionPlan.Plus);
        await whatsApp.SendAsync(req, ct);
        return NoContent();
    }
}
