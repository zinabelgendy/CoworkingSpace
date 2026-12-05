namespace CoWorkingSpace.Api.Features.Interfaces;

public interface IEmailSender
{
    Task SendAsync(string email, string subject, string htmlMessage);
}
