namespace CoWorkingSpace.Api.Features.Dto
{
    public record RegisterRequest(string Email, string Password);
    public record LoginRequest(string Email, string Password);
    public record AuthResponse(string Token);
}
