using System.Net.Mail;
using System.Text;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using CoWorkingSpace.Api.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;

namespace CoWorkingSpace.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    UserManager<ApplicationUser> users,
    AuthSessions sessions,
    IAccountEmailService accountEmailService,
    AuthAbuseGuard abuseGuard,
    ILogger<AuthController> logger) : ControllerBase
{
    /// <summary>Random id the app keeps per device (X-Device-Id header).</summary>
    string? DeviceId =>
        Request.Headers["X-Device-Id"].ToString() is { Length: > 0 and <= 64 } id ? id : null;

    string ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    Task<bool> IsAdminAsync(ApplicationUser user) => users.IsInRoleAsync(user, AdminAccount.Role);

    IActionResult TooManyRequests(string message, TimeSpan retryAfter)
    {
        Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        return StatusCode(StatusCodes.Status429TooManyRequests, message);
    }

    [HttpPost("register")]
    [EnableRateLimiting(RateLimits.AuthEmail)]
    public async Task<IActionResult> Register(RegisterRequest req)
    {
        // Signed up before but never opened the email: start that sign-up
        // again instead of saying the email is taken.
        if (await users.FindByEmailAsync(req.Email) is { EmailConfirmed: false } unfinished &&
            !await IsAdminAsync(unfinished))
            return await RestartSignUp(unfinished, req.Password);

        var refusal = abuseGuard.CheckRegistration(DeviceId, ClientIp, req.Email);
        if (refusal is not null)
            return StatusCode(StatusCodes.Status403Forbidden, refusal);

        var user = new ApplicationUser { UserName = req.Email, Email = req.Email };
        var result = await users.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(result.Errors.Select(e => e.Description));
        abuseGuard.RecordRegistration(DeviceId, ClientIp, req.Email, confirmed: false);

        var roleResult = await users.AddToRoleAsync(user, "Owner");
        if (!roleResult.Succeeded)
            return BadRequest(roleResult.Errors.Select(e => e.Description));

        return await SendSignUpEmail(user, restarted: false);
    }

    /// <summary>
    /// The same email signs up again before confirming it. Nobody could log in
    /// to this account yet, so the newest password counts. A changed password
    /// also ends the links sent before it: only the newest email confirms it.
    /// </summary>
    async Task<IActionResult> RestartSignUp(ApplicationUser user, string password)
    {
        if (!await users.CheckPasswordAsync(user, password))
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var changed = await users.ResetPasswordAsync(user, token, password);
            if (!changed.Succeeded)
                return BadRequest(changed.Errors.Select(e => e.Description));
        }
        // Wrong tries with the old password must not lock out the new one.
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        if (!await users.IsInRoleAsync(user, "Owner"))
            await users.AddToRoleAsync(user, "Owner");

        return await SendSignUpEmail(user, restarted: true);
    }

    async Task<IActionResult> SendSignUpEmail(ApplicationUser user, bool restarted)
    {
        try
        {
            await accountEmailService.SendConfirmationAsync(user);
        }
        catch (Exception ex) when (ex is InvalidOperationException or SmtpException or FormatException)
        {
            logger.LogError(ex, "Could not send email confirmation for user {UserId}.", user.Id);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "Your account was created, but the confirmation email could not be sent. Please retry using the resend-confirmation endpoint.");
        }

        return Accepted(new { message = "Registration created. Confirm your email before logging in.", restarted });
    }

    [HttpGet("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(string userId, string token)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
            return BadRequest("The email confirmation link is invalid or expired.");

        string decodedToken;
        try
        {
            decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return BadRequest("The email confirmation link is invalid or expired.");
        }

        var wasConfirmed = user.EmailConfirmed;
        var result = await users.ConfirmEmailAsync(user, decodedToken);
        if (!result.Succeeded)
            return BadRequest("The email confirmation link is invalid or expired.");
        if (!wasConfirmed)
            abuseGuard.RecordConfirmation(DeviceId, user.Email!);

        return Ok("Email confirmed. You can now log in and complete workspace setup.");
    }

    /// <summary>
    /// The app's confirm page (Email:ConfirmEmailUrl) sends the link's userId
    /// and token here. The first time, the email is confirmed and the owner is
    /// logged in, so sign-up goes on in the tab the link opened. Opening the
    /// same link again only confirms; the owner then logs in normally.
    /// </summary>
    [HttpPost("confirm-email")]
    [EnableRateLimiting(RateLimits.AuthLogin)]
    public async Task<IActionResult> ConfirmEmailAndSignIn(ConfirmEmailRequest req)
    {
        const string invalid = "The email confirmation link is invalid or expired.";
        var user = await users.FindByIdAsync(req.UserId ?? "");
        if (user is null)
            return BadRequest(invalid);

        string decodedToken;
        try
        {
            decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(req.Token ?? ""));
        }
        catch (FormatException)
        {
            return BadRequest(invalid);
        }

        var wasConfirmed = user.EmailConfirmed;
        var result = await users.ConfirmEmailAsync(user, decodedToken);
        if (!result.Succeeded)
            return BadRequest(invalid);

        if (!wasConfirmed)
            abuseGuard.RecordConfirmation(DeviceId, user.Email!);

        if (wasConfirmed || await users.IsLockedOutAsync(user))
            return Ok(new ConfirmEmailResponse(user.Email!, false, null));

        var (_, expires) = await SignInAsync(user);
        return Ok(new ConfirmEmailResponse(user.Email!, true, expires, user.Id));
    }

    [HttpPost("resend-confirmation")]
    [EnableRateLimiting(RateLimits.AuthEmail)]
    public async Task<IActionResult> ResendConfirmation(EmailRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        if (user is null || user.EmailConfirmed)
            return Ok(new { message = "If the account needs confirmation, a new link will be sent." });

        try
        {
            await accountEmailService.SendConfirmationAsync(user);
        }
        catch (Exception ex) when (ex is InvalidOperationException or SmtpException or FormatException)
        {
            logger.LogError(ex, "Could not resend email confirmation for user {UserId}.", user.Id);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "The confirmation email could not be sent. Please try again later.");
        }

        return Ok(new { message = "If the account needs confirmation, a new link will be sent." });
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting(RateLimits.AuthEmail)]
    public async Task<IActionResult> ForgotPassword(EmailRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        // Never for the admin: whoever reads that mailbox would get in.
        // An unconfirmed email gets the link too: opening it proves the email.
        if (user is not null && !await IsAdminAsync(user))
        {
            try
            {
                await accountEmailService.SendPasswordResetAsync(user);
            }
            catch (Exception ex) when (ex is InvalidOperationException or SmtpException or FormatException)
            {
                logger.LogError(ex, "Could not send password reset email for user {UserId}.", user.Id);
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    "The password reset email could not be sent. Please try again later.");
            }
        }

        return Ok(new { message = "If an account with that email exists, a password reset link will be sent." });
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting(RateLimits.AuthLogin)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        if (user is null || await IsAdminAsync(user))
            return BadRequest("The password reset link is invalid or expired.");

        string decodedToken;
        try
        {
            decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(req.Token));
        }
        catch (FormatException)
        {
            return BadRequest("The password reset link is invalid or expired.");
        }

        var result = await users.ResetPasswordAsync(user, decodedToken, req.NewPassword);
        if (!result.Succeeded)
            return BadRequest(result.Errors.Select(error => error.Description));

        // The link was in their inbox, so the email is theirs.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await users.UpdateAsync(user);
            abuseGuard.RecordConfirmation(DeviceId, user.Email!);
        }

        // A new password ends every login, in case the old one was stolen.
        await sessions.RevokeAllAsync(user.Id);

        return Ok(new { message = "Password reset successfully. You can now log in." });
    }

    [HttpPost("login")]
    [EnableRateLimiting(RateLimits.AuthLogin)]
    public async Task<IActionResult> Login(LoginRequest req)
    {
        // Wrong logins for several different emails: this device/IP waits 10 minutes.
        if (abuseGuard.LoginBlockedFor(DeviceId, ClientIp) is { } wait)
            return TooManyRequests(
                "Too many sign-in attempts with different emails. Try again in 10 minutes.", wait);

        var user = await users.FindByEmailAsync(req.Email);
        if (user is null)
            return await FailedLogin(req.Email, "No account uses this email.");

        // 5 wrong passwords in a row lock this account for 5 minutes (see
        // Program.cs); for the admin they lock the address they came from.
        var isAdmin = await IsAdminAsync(user);
        var locked = isAdmin ? abuseGuard.AdminBlockedFor(ClientIp)
            : await users.IsLockedOutAsync(user)
                ? (await users.GetLockoutEndDateAsync(user) ?? DateTimeOffset.UtcNow) - DateTimeOffset.UtcNow
                : null;
        if (locked is { } left)
            return TooManyRequests("Too many wrong attempts. Try again in a few minutes.", left);

        if (!await users.CheckPasswordAsync(user, req.Password))
        {
            if (isAdmin)
            {
                abuseGuard.RecordAdminLogin(ClientIp, succeeded: false);
                logger.LogWarning("Wrong password for the admin account from {Ip}", ClientIp);
            }
            else await users.AccessFailedAsync(user);
            return await FailedLogin(req.Email);
        }
        await users.ResetAccessFailedCountAsync(user);

        if (!user.EmailConfirmed)
            return Unauthorized("Confirm your email before logging in.");

        var (_, expires) = await SignInAsync(user);
        if (isAdmin)
        {
            abuseGuard.RecordAdminLogin(ClientIp, succeeded: true);
            logger.LogWarning("The admin logged in from {Ip}", ClientIp);
        }
        return Ok(new AuthResponse(user.Email!, expires, isAdmin, isAdmin ? null : user.Id));
    }

    /// <summary>
    /// Sign up or log in with Google. The app sends the ID token from
    /// "Sign in with Google"; Google has already verified the email, so the
    /// account needs no confirmation email.
    /// </summary>
    [HttpPost("google")]
    [EnableRateLimiting(RateLimits.AuthLogin)]
    public async Task<IActionResult> Google(GoogleLoginRequest req, [FromServices] GoogleTokenValidator google)
    {
        if (!google.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "Google sign-in is not set up on the server yet.");

        if (abuseGuard.LoginBlockedFor(DeviceId, ClientIp) is { } wait)
            return TooManyRequests(
                "Too many sign-in attempts with different emails. Try again in 10 minutes.", wait);

        var identity = await google.ValidateAsync(req.IdToken);
        if (identity is null)
            return Unauthorized("Google sign-in failed. Please try again.");
        if (!identity.EmailVerified)
            return Unauthorized("Your Google account email is not verified.");

        const string provider = "Google";
        var user = await users.FindByLoginAsync(provider, identity.Subject)
                   ?? await users.FindByEmailAsync(identity.Email);
        var isNew = false;

        if (user is null)
        {
            var refusal = abuseGuard.CheckRegistration(DeviceId, ClientIp, identity.Email);
            if (refusal is not null)
                return StatusCode(StatusCodes.Status403Forbidden, refusal);

            user = new ApplicationUser
            {
                UserName = identity.Email,
                Email = identity.Email,
                EmailConfirmed = true,
            };
            var created = await users.CreateAsync(user);
            if (!created.Succeeded)
                return BadRequest(created.Errors.Select(e => e.Description));
            abuseGuard.RecordRegistration(DeviceId, ClientIp, identity.Email, confirmed: true);

            var role = await users.AddToRoleAsync(user, "Owner");
            if (!role.Succeeded)
                return BadRequest(role.Errors.Select(e => e.Description));
            isNew = true;
        }
        else
        {
            // The admin logs in with the password only.
            if (await IsAdminAsync(user))
                return Unauthorized("Google sign-in failed. Please try again.");

            if (await users.IsLockedOutAsync(user))
            {
                var end = await users.GetLockoutEndDateAsync(user) ?? DateTimeOffset.UtcNow;
                return TooManyRequests("Too many wrong attempts. Try again in a few minutes.",
                    end - DateTimeOffset.UtcNow);
            }

            if (!user.EmailConfirmed)
            {
                // Someone may have signed up with this email and a password
                // without owning it. Google proves the real owner, so that
                // unconfirmed password must not keep working.
                if (await users.HasPasswordAsync(user))
                    await users.RemovePasswordAsync(user);
                user.EmailConfirmed = true;
                await users.UpdateAsync(user);
            }
        }

        var logins = await users.GetLoginsAsync(user);
        if (!logins.Any(l => l.LoginProvider == provider))
        {
            var linked = await users.AddLoginAsync(user,
                new UserLoginInfo(provider, identity.Subject, provider));
            if (!linked.Succeeded)
                return BadRequest(linked.Errors.Select(e => e.Description));
        }

        var (_, expires) = await SignInAsync(user);
        return Ok(new GoogleAuthResponse(user.Email!, expires, isNew, user.Id));
    }

    /// <summary>
    /// An unknown email is told apart from a wrong password, so a mistyped one
    /// is noticed (the owner's choice). What stops someone from looking up
    /// many emails is the limit on different ones in RecordFailedLogin. The
    /// app reads "No account": keep those words.
    /// </summary>
    async Task<IActionResult> FailedLogin(string email, string why = "Wrong email or password.")
    {
        await Task.Delay(Random.Shared.Next(150, 350));
        if (abuseGuard.RecordFailedLogin(DeviceId, ClientIp, email) is { } block)
            return TooManyRequests(
                "Too many sign-in attempts with different emails. Try again in 10 minutes.", block);
        return Unauthorized(why);
    }

    /// <summary>Starts a server session and sets the HttpOnly login cookie.</summary>
    async Task<(string Token, DateTimeOffset ExpiresAt)> SignInAsync(ApplicationUser user)
    {
        var (token, expires) = await sessions.StartAsync(user, await users.GetRolesAsync(user),
            DeviceId, Request.Headers.UserAgent.ToString());
        sessions.WriteCookie(HttpContext, token, expires);
        return (token, expires);
    }

    /// <summary>
    /// The admin picks a new password, proving the old one first. Wrong tries
    /// count like wrong logins. Every other login ends; this one continues.
    /// </summary>
    [HttpPost("admin-password")]
    [Authorize(Roles = AdminAccount.Role)]
    [EnableRateLimiting(RateLimits.AuthLogin)]
    public async Task<IActionResult> ChangeAdminPassword(ChangePasswordRequest req)
    {
        if (abuseGuard.AdminBlockedFor(ClientIp) is { } left)
            return TooManyRequests("Too many wrong attempts. Try again in a few minutes.", left);
        var admin = await users.GetUserAsync(User);
        if (admin is null) return Unauthorized();

        if (!await users.CheckPasswordAsync(admin, req.CurrentPassword))
        {
            abuseGuard.RecordAdminLogin(ClientIp, succeeded: false);
            logger.LogWarning("Wrong current password for the admin account from {Ip}", ClientIp);
            return BadRequest("The current password is wrong.");
        }
        if (req.NewPassword.Length < AdminAccount.MinPasswordLength)
            return BadRequest(AdminAccount.TooShort);
        if (req.NewPassword == req.CurrentPassword)
            return BadRequest("Use a password you don't have now.");

        var result = await users.ChangePasswordAsync(admin, req.CurrentPassword, req.NewPassword);
        if (!result.Succeeded)
            return BadRequest(string.Join(" ", result.Errors.Select(e => e.Description)));

        abuseGuard.RecordAdminLogin(ClientIp, succeeded: true);
        await sessions.RevokeAllAsync(admin.Id);
        await SignInAsync(admin);
        logger.LogWarning("The admin's password was changed from {Ip}", ClientIp);
        return NoContent();
    }

    /// <summary>Who is logged in (the app calls this on start to check the cookie).</summary>
    [HttpGet("me")]
    [Authorize]
    public ActionResult<MeResponse> Me()
    {
        var exp = long.TryParse(User.FindFirstValue("exp"), out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : (DateTimeOffset?)null;
        return new MeResponse(
            User.FindFirstValue(ClaimTypes.Email) ?? "",
            User.FindAll(ClaimTypes.Role).Select(c => c.Value),
            exp,
            User.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    /// <summary>Ends this login on the server and removes the cookie.</summary>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout()
    {
        var result = await HttpContext.AuthenticateAsync();
        if (result.Succeeded &&
            Guid.TryParse(result.Principal.FindFirstValue(AuthSessions.SessionClaim), out var id))
            await sessions.RevokeAsync(id);
        sessions.DeleteCookie(HttpContext);
        return NoContent();
    }

    /// <summary>Ends every login of this owner, on all devices.</summary>
    [HttpPost("logout-everywhere")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LogoutEverywhere()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is not null) await sessions.RevokeAllAsync(userId);
        sessions.DeleteCookie(HttpContext);
        return NoContent();
    }
}

