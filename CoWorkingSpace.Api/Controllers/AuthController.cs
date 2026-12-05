using System.Net.Mail;
using System.Text;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace CoWorkingSpace.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    UserManager<ApplicationUser> users,
    TokenService tokens,
    IAccountEmailService accountEmailService,
    ILogger<AuthController> logger) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest req)
    {
        var user = new ApplicationUser { UserName = req.Email, Email = req.Email };
        var result = await users.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(result.Errors.Select(e => e.Description));

        var roleResult = await users.AddToRoleAsync(user, "Owner");
        if (!roleResult.Succeeded)
            return BadRequest(roleResult.Errors.Select(e => e.Description));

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

        return Accepted(new { message = "Registration created. Confirm your email before logging in." });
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

        var result = await users.ConfirmEmailAsync(user, decodedToken);
        if (!result.Succeeded)
            return BadRequest("The email confirmation link is invalid or expired.");

        return Ok("Email confirmed. You can now log in and complete workspace setup.");
    }

    [HttpPost("resend-confirmation")]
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
    public async Task<IActionResult> ForgotPassword(EmailRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        if (user is not null && user.EmailConfirmed)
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

        return Ok(new { message = "If an account with that email exists and is verified, a password reset link will be sent." });
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        if (user is null || !user.EmailConfirmed)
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

        return Ok(new { message = "Password reset successfully. You can now log in." });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        if (user is null || !await users.CheckPasswordAsync(user, req.Password))
            return Unauthorized("Wrong email or password.");
        if (!user.EmailConfirmed)
            return Unauthorized("Confirm your email before logging in.");

        return Ok(new AuthResponse(tokens.Create(user, await users.GetRolesAsync(user))));
    }


}

