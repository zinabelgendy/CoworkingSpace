using Google.Apis.Auth;

namespace CoWorkingSpace.Api.Features.Services;

/// <summary>
/// Checks the ID token the app gets from "Sign in with Google": signed by
/// Google, not expired, and issued for our OAuth client id (Google:ClientId).
/// </summary>
public class GoogleTokenValidator(IConfiguration config, ILogger<GoogleTokenValidator> logger)
{
    string? ClientId => config["Google:ClientId"] is { Length: > 0 } id ? id : null;

    public bool IsConfigured => ClientId is not null;

    /// <summary>The verified Google account, or null when the token is not valid.</summary>
    public virtual async Task<GoogleIdentity?> ValidateAsync(string idToken)
    {
        if (ClientId is null || string.IsNullOrWhiteSpace(idToken) || idToken.Length > 4096)
            return null;
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = [ClientId] });
            if (string.IsNullOrEmpty(payload.Subject) || string.IsNullOrEmpty(payload.Email))
                return null;
            return new GoogleIdentity(payload.Subject, payload.Email, payload.EmailVerified);
        }
        catch (InvalidJwtException ex)
        {
            logger.LogInformation("Rejected Google ID token: {Reason}", ex.Message);
            return null;
        }
    }
}

public record GoogleIdentity(string Subject, string Email, bool EmailVerified);
