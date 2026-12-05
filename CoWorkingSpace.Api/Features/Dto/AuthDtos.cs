namespace CoWorkingSpace.Api.Features.Dto
{
    public record RegisterRequest(string Email, string Password);
    public record LoginRequest(string Email, string Password);
    public record EmailRequest(string Email);
    public record ResetPasswordRequest(string Email, string Token, string NewPassword);
    public record AuthResponse(string Token);
}
