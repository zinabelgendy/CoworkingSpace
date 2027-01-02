using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Features.Visitors.Account;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using CoWorkingSpace.Api.Features.Visitors.Places;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CoWorkingSpace.Api.Features.Visitors.Api;

public sealed record SessionDto(string Token);

public sealed record SendCodeDto([Required, MaxLength(30)] string Phone);

/// <param name="NextAt">When another code can be sent (rule 14.4).</param>
public sealed record CodeSentDto(DateTime NextAt, int SecondsLeft);

public sealed record EnterCodeDto([Required, MaxLength(30)] string Phone, [Required, MaxLength(10)] string Code);

/// <summary>Only what isn't left out is changed.</summary>
public sealed record ChangeMeDto([MaxLength(120)] string? Name, bool? WantsReminders);

/// <param name="Name">Left out when the number is new: ask for it (rule 14.2).</param>
/// <param name="WantsReminders">Left out until they were asked (rule 15.1).</param>
public sealed record MeDto(bool IsSignedIn, string? Name = null, string? Phone = null, bool? WantsReminders = null)
{
    public static MeDto Of(Visitor? visitor) =>
        visitor is null ? new(false) : new(true, visitor.Name, visitor.Phone, visitor.WantsReminders);
}

/// <param name="Answer">"right", "wrong", "blocked" until a time (rule 14.5), or "numberInUse".</param>
public sealed record CodeAnswerDto(string Answer, MeDto? Me = null, DateTime? Until = null, int? SecondsLeft = null);

/// <summary>
/// Signing in with a mobile number and a code, and what is kept about them.
/// Looking around works without it. Booking needs it, so that a workspace can
/// call the number (this replaces rule 14.1).
/// </summary>
public class VisitorAccountController(
    VisitorSessions sessions, LoginCodes codes, VisitorAccounts accounts, SavedPlaces saved, ListedPlaces places,
    TimeProvider time)
    : VisitorController
{
    /// <summary>Called once, when the app opens for the first time. The phone keeps the token and sends it with everything.</summary>
    [AllowAnonymous]
    [HttpPost("session")]
    [EnableRateLimiting(VisitorLimits.Start)]
    public async Task<SessionDto> Start(CancellationToken ct) => new(await sessions.StartAsync(ct));

    /// <summary>Signs out. The phone stays a guest's.</summary>
    [HttpDelete("session")]
    public async Task<IActionResult> SignOutHere(CancellationToken ct)
    {
        await accounts.SignOutAsync(Who, ct);
        return NoContent();
    }

    [HttpPost("codes")]
    [EnableRateLimiting(VisitorLimits.SendCode)]
    public async Task<ActionResult<CodeSentDto>> SendCode(SendCodeDto request, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        switch (await codes.SendAsync(CleanPhone(request.Phone), ct))
        {
            case SendAnswer.Sent(var next):
                return new CodeSentDto(CairoTime.FromInstant(next), HoldDto.SecondsTo(next, now));
            case SendAnswer.TooMany(var until):
                Response.Headers.RetryAfter = HoldDto.SecondsTo(until, now).ToString();
                return Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many codes for this number. Try again later.");
            default:
                throw new InvalidOperationException("Unknown answer.");
        }
    }

    /// <summary>Signs in on this phone.</summary>
    [HttpPost("codes/check")]
    [EnableRateLimiting(VisitorLimits.EnterCode)]
    public async Task<CodeAnswerDto> EnterCode(EnterCodeDto request, CancellationToken ct)
    {
        var (check, visitor) = await accounts.SignInAsync(Who, CleanPhone(request.Phone), request.Code, ct);
        return Show(check, visitor);
    }

    [HttpGet("me")]
    public async Task<MeDto> Me(CancellationToken ct) => MeDto.Of(await accounts.FindAsync(Who, ct));

    [HttpPatch("me")]
    public async Task<ActionResult<MeDto>> ChangeMe(ChangeMeDto request, CancellationToken ct)
    {
        if (Who.VisitorId is not { } visitor) return NotSignedIn();
        var name = request.Name is null ? null : CleanName(request.Name);
        return MeDto.Of(await accounts.UpdateAsync(visitor, name, request.WantsReminders, ct));
    }

    /// <summary>Moves the account to a new number, with a code that was sent to it (rule 14.12).</summary>
    [HttpPut("me/phone")]
    [EnableRateLimiting(VisitorLimits.EnterCode)]
    public async Task<ActionResult<CodeAnswerDto>> ChangePhone(EnterCodeDto request, CancellationToken ct)
    {
        if (Who.VisitorId is not { } visitor) return NotSignedIn();
        var (check, isFree) = await accounts.ChangePhoneAsync(visitor, CleanPhone(request.Phone), request.Code, ct);
        return isFree ? Show(check, await accounts.FindAsync(Who, ct)) : new CodeAnswerDto("numberInUse");
    }

    /// <summary>Removes the account for good (rule 14.13).</summary>
    [HttpDelete("me")]
    public async Task<IActionResult> DeleteMe(CancellationToken ct)
    {
        await accounts.DeleteAsync(Who, ct);
        return NoContent();
    }

    /// <summary>The ids of saved workspaces, newest first.</summary>
    [HttpGet("saved")]
    public Task<List<string>> Saved(CancellationToken ct) => saved.ListAsync(Who, ct);

    [HttpPut("saved/{workspaceId}")]
    public async Task<IActionResult> Save(string workspaceId, CancellationToken ct)
    {
        if (await places.FindAsync(workspaceId, ct) is not { } place) return NotFound();
        await saved.SaveAsync(Who, place.WorkspaceId, ct);
        return NoContent();
    }

    [HttpDelete("saved/{workspaceId}")]
    public async Task<IActionResult> Unsave(string workspaceId, CancellationToken ct)
    {
        await saved.RemoveAsync(Who, workspaceId, ct);
        return NoContent();
    }

    CodeAnswerDto Show(CodeCheck check, Visitor? visitor) => check.Result switch
    {
        CodeResult.Right => new("right", MeDto.Of(visitor)),
        CodeResult.Wrong => new("wrong"),
        _ => new("blocked", Until: CairoTime.FromInstant(check.Until!.Value),
            SecondsLeft: HoldDto.SecondsTo(check.Until.Value, time.GetUtcNow())),
    };

    ObjectResult NotSignedIn() => Problem(statusCode: StatusCodes.Status403Forbidden, title: "Sign in first.");
}
