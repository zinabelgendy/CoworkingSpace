using System.Net;
using System.Text;

namespace CoWorkingSpace.Api.Features.Services;

/// <summary>
/// The account emails (confirm email, reset password) in Flatseat's look.
/// Tables and inline styles, because mail apps ignore most other CSS; and a
/// plain-text copy, which mail apps without HTML show and spam filters like.
/// </summary>
public static class AccountEmailTemplate
{
    public sealed record Email(string Subject, string Html, string Text);

    // The app's colours (GridColors).
    const string Brand = "#0F6E5C";
    const string Ink = "#1A1A1A";
    const string Muted = "#5F6368";
    const string Canvas = "#F6F6F3";
    const string Border = "#E4E4E0";
    const string Font = "Inter,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";

    /// <summary>Identity's links last one day (its default, not changed).</summary>
    const string LinkLife = "24 hours";

    public static Email ConfirmEmail(string link, string? support) => Build(
        subject: "Confirm your email for Flatseat",
        preview: "Confirm your email address to finish setting up your workspace.",
        heading: "Confirm your email address",
        intro: "Thanks for signing up for Flatseat. Please confirm your email " +
               "address to activate your account and continue setting up your workspace.",
        button: "Confirm email address",
        link: link,
        note: $"This link expires in {LinkLife}. If you didn't create a Flatseat " +
              "account, you can safely ignore this email.",
        support: support);

    public static Email ResetPassword(string link, string? support) => Build(
        subject: "Reset your Flatseat password",
        preview: "Use this link to choose a new password for your account.",
        heading: "Reset your password",
        intro: "We received a request to reset the password for your Flatseat " +
               "account. Click the button below to choose a new one.",
        button: "Reset password",
        link: link,
        note: $"This link expires in {LinkLife} and works once. If you didn't ask " +
              "to reset your password, you can ignore this email; your password " +
              "stays the same.",
        support: support);

    static Email Build(string subject, string preview, string heading, string intro,
        string button, string link, string note, string? support)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        var href = E(link);
        var help = string.IsNullOrWhiteSpace(support)
            ? ""
            : $"""Questions? Write to us at <a href="mailto:{E(support)}" style="color:{Brand};text-decoration:none;">{E(support)}</a>.""";

        var html = $"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{E(subject)}</title>
            </head>
            <body style="margin:0;padding:0;background:{Canvas};">
            <div style="display:none;max-height:0;overflow:hidden;">{E(preview)}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:{Canvas};">
              <tr><td align="center" style="padding:32px 16px;">
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:520px;">
                  <tr><td style="padding:0 4px 20px;">
                    <table role="presentation" cellpadding="0" cellspacing="0"><tr>
                      <td width="32" height="32" align="center" style="background:{Brand};border-radius:8px;color:#FFFFFF;font:700 17px {Font};">F</td>
                      <td style="padding-left:10px;font:600 17px {Font};color:{Ink};">Flatseat</td>
                    </tr></table>
                  </td></tr>
                  <tr><td style="background:#FFFFFF;border:1px solid {Border};border-radius:16px;padding:32px;">
                    <h1 style="margin:0 0 12px;font:700 22px/1.35 {Font};color:{Ink};">{E(heading)}</h1>
                    <p style="margin:0 0 24px;font:400 15px/1.6 {Font};color:{Ink};">{E(intro)}</p>
                    <table role="presentation" cellpadding="0" cellspacing="0"><tr>
                      <td style="background:{Brand};border-radius:10px;">
                        <a href="{href}" style="display:inline-block;padding:13px 24px;font:600 15px {Font};color:#FFFFFF;text-decoration:none;">{E(button)}</a>
                      </td>
                    </tr></table>
                    <p style="margin:24px 0 0;font:400 13px/1.6 {Font};color:{Muted};">{E(note)}</p>
                    <p style="margin:16px 0 0;font:400 13px/1.6 {Font};color:{Muted};">If the button doesn't work, copy this link into your browser:<br>
                      <a href="{href}" style="color:{Brand};word-break:break-all;">{href}</a></p>
                  </td></tr>
                  <tr><td style="padding:20px 4px 0;font:400 12px/1.6 {Font};color:{Muted};">
                    {help}<br>Flatseat · Coworking space management
                  </td></tr>
                </table>
              </td></tr>
            </table>
            </body>
            </html>
            """;

        var text = new StringBuilder()
            .AppendLine(heading).AppendLine()
            .AppendLine(intro).AppendLine()
            .AppendLine($"{button}: {link}").AppendLine()
            .AppendLine(note);
        if (!string.IsNullOrWhiteSpace(support))
            text.AppendLine().AppendLine($"Questions? Write to us at {support}.");
        text.AppendLine().Append("Flatseat · Coworking space management");

        return new Email(subject, html, text.ToString());
    }
}
