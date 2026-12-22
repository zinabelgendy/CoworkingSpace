using System.Net;
using System.Net.Mime;
using System.Text;
using System.Net.Mail;
using CoWorkingSpace.Api.Features.Interfaces;

namespace CoWorkingSpace.Api.Features.Services;

public sealed class SmtpEmailSender(IConfiguration configuration) : IEmailSender
{
    public async Task SendAsync(string email, string subject, string htmlMessage, string? textMessage = null)
    {
        var host = configuration["Email:SmtpHost"];
        var fromAddress = configuration["Email:FromAddress"];
        var port = configuration.GetValue<int?>("Email:SmtpPort");
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(fromAddress) || port is null)
            throw new InvalidOperationException("Email SMTP configuration is incomplete.");

        var fromName = configuration["Email:FromName"] ?? "Flatseat";
        var username = configuration["Email:Username"];
        var password = configuration["Email:Password"];
        if (port is < 1 or > 65535 ||
            (string.IsNullOrWhiteSpace(username) != string.IsNullOrWhiteSpace(password)))
            throw new InvalidOperationException("Email SMTP configuration is invalid.");

        using var message = new MailMessage
        {
            From = new MailAddress(fromAddress, fromName),
            Subject = subject,
            Body = htmlMessage,
            IsBodyHtml = true
        };
        if (textMessage is not null)
        {
            // Plain text first, HTML last: mail apps show the last they can.
            message.Body = textMessage;
            message.IsBodyHtml = false;
            message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                htmlMessage, Encoding.UTF8, MediaTypeNames.Text.Html));
        }
        message.To.Add(email);

        using var client = new SmtpClient(host, port.Value)
        {
            EnableSsl = configuration.GetValue("Email:EnableSsl", true),
            UseDefaultCredentials = false,
            Credentials = string.IsNullOrWhiteSpace(username)
                ? null
                : new NetworkCredential(username, password)
        };

        await client.SendMailAsync(message);
    }
}
