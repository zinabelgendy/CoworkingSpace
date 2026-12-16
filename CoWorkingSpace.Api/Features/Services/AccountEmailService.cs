using System.Text;
using System.Text.Encodings.Web;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace CoWorkingSpace.Api.Features.Services;

public sealed class AccountEmailService(
    UserManager<ApplicationUser> users,
    IEmailSender emailSender,
    IConfiguration configuration) : IAccountEmailService
{
    public async Task SendConfirmationAsync(ApplicationUser user)
    {
        var apiBaseUrl = configuration["Email:PublicApiBaseUrl"];
        if (!Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp))
            throw new InvalidOperationException("Email:PublicApiBaseUrl must be an absolute HTTP or HTTPS URL.");

        // Email:ConfirmEmailUrl: the app's own page, which confirms and
        // continues sign-up. Without it the link opens the API endpoint.
        var appPage = configuration["Email:ConfirmEmailUrl"];
        if (!string.IsNullOrWhiteSpace(appPage) &&
            (!Uri.TryCreate(appPage, UriKind.Absolute, out var pageUri) ||
             (pageUri.Scheme != Uri.UriSchemeHttps && pageUri.Scheme != Uri.UriSchemeHttp)))
            throw new InvalidOperationException("Email:ConfirmEmailUrl must be an absolute HTTP or HTTPS URL.");

        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var confirmationUrl = QueryHelpers.AddQueryString(
            string.IsNullOrWhiteSpace(appPage)
                ? $"{apiBaseUrl.TrimEnd('/')}/api/auth/confirm-email"
                : appPage,
            new Dictionary<string, string?> { ["userId"] = user.Id, ["token"] = encodedToken });
        var safeUrl = HtmlEncoder.Default.Encode(confirmationUrl);

        await emailSender.SendAsync(user.Email!, "Verify your email",
            $"<p>Confirm your email address to activate your owner account.</p><p><a href=\"{safeUrl}\">Verify email</a></p>");
    }

    public async Task SendPasswordResetAsync(ApplicationUser user)
    {
        var resetUrl = configuration["Email:PasswordResetUrl"];
        if (!Uri.TryCreate(resetUrl, UriKind.Absolute, out var resetUri) ||
            (resetUri.Scheme != Uri.UriSchemeHttps && resetUri.Scheme != Uri.UriSchemeHttp))
            throw new InvalidOperationException("Email:PasswordResetUrl must be an absolute HTTP or HTTPS URL.");

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var url = QueryHelpers.AddQueryString(resetUrl,
            new Dictionary<string, string?> { ["email"] = user.Email, ["token"] = encodedToken });
        var safeUrl = HtmlEncoder.Default.Encode(url);

        await emailSender.SendAsync(user.Email!, "Reset your password",
            $"<p>Use the link below to reset your owner account password. If you did not request this, you can ignore this email.</p><p><a href=\"{safeUrl}\">Reset password</a></p>");
    }
}
