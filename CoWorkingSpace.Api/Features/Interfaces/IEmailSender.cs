namespace CoWorkingSpace.Api.Features.Interfaces;

public interface IEmailSender
{
    /// <summary>
    /// Sends <paramref name="htmlMessage"/>, with <paramref name="textMessage"/>
    /// as the plain-text copy when given (mail apps without HTML show it, and
    /// spam filters trust mail that has one).
    /// </summary>
    Task SendAsync(string email, string subject, string htmlMessage, string? textMessage = null);
}
