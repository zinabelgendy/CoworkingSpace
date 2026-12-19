using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Services;

/// <summary>
/// Connects a workspace's own WhatsApp number, gets its message approved,
/// and sends it after check-out with the invoice and the link button.
/// </summary>
public partial class WhatsAppService(
    AppDbContext db,
    ICurrentWorkspace workspace,
    WhatsAppClient client,
    IDataProtectionProvider protection,
    TimeProvider time)
{
    static readonly string[] Permissions = ["whatsapp_business_messaging", "whatsapp_business_management"];

    /// <summary>Each word the owner can use, with the example Meta reviews.</summary>
    static readonly Dictionary<string, string> Examples = new()
    {
        ["First name"] = "Ahmed",
        ["Full name"] = "Ahmed Samir",
        ["Workspace"] = "Dokki Workspace",
        ["Total"] = "215 EGP",
        ["Time spent"] = "4 h 30 min",
        ["Date"] = "17 Dec",
    };

    [GeneratedRegex(@"\{(First name|Full name|Workspace|Total|Time spent|Date)\}")]
    private static partial Regex Words();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>
    /// The messages and their approval. Asks WhatsApp about the ones still
    /// waiting; about all of them with <paramref name="refresh"/>.
    /// </summary>
    public async Task<WhatsAppState> StateAsync(bool refresh, CancellationToken ct)
    {
        var id = await workspace.IdAsync();
        var connection = await db.WhatsAppConnections.AsNoTracking().FirstOrDefaultAsync(c => c.WorkspaceId == id, ct);
        if (connection is null) return new WhatsAppState(false);
        var messages = await db.WhatsAppMessages.Where(m => m.WorkspaceId == id)
            .OrderByDescending(m => m.Id).ToListAsync(ct);
        var toCheck = messages.Where(m => refresh || m.Status == WhatsAppMessageStatus.Pending).ToList();
        if (toCheck.Count > 0)
        {
            try
            {
                var token = TokenOf(connection);
                foreach (var message in toCheck) await CheckAsync(message, connection, token, ct);
            }
            // Not asked for: what was saved last is still useful.
            catch (BadHttpRequestException) when (!refresh) { }
            messages = ForgetReplaced(messages);
            await db.SaveChangesAsync(ct);
        }
        return new WhatsAppState(true, connection.Number, connection.Name, connection.TokenExpiresAt,
            messages.Select(m => new WhatsAppMessageState(m.Id, m.Language, m.Body, m.LinkLabel, m.LinkUrl,
                m.HasInvoice, m.Status, m.Reason)).ToList());
    }

    async Task CheckAsync(WhatsAppMessage message, WhatsAppConnection connection, string token, CancellationToken ct)
    {
        var found = await client.TemplateAsync(connection.BusinessAccountId, message.TemplateName, token, ct);
        message.Status = found is null ? WhatsAppMessageStatus.Rejected : StatusOf(found.Value.Status);
        message.Reason = message.Status != WhatsAppMessageStatus.Rejected ? null
            : found is null ? "It was deleted in Meta."
            : found.Value.Reason ?? found.Value.Status;
    }

    public async Task<WhatsAppState> ConnectAsync(ConnectWhatsAppRequest req, CancellationToken ct)
    {
        var id = await workspace.IdAsync();
        var token = await client.InspectAsync(req.AccessToken, ct);
        if (Permissions.Any(p => !token.Permissions.Contains(p)))
            throw new BadHttpRequestException(
                $"The access token needs these permissions: {string.Join(" and ", Permissions)}.");
        if (token.ExpiresAt < time.GetUtcNow().AddDays(2))
            throw new BadHttpRequestException(
                "This is a temporary access token: it stops within two days. Make a system user token that never expires.");
        var phone = await client.PhoneAsync(req.BusinessAccountId, req.PhoneNumberId, req.AccessToken, ct)
            ?? throw new BadHttpRequestException("This phone number ID isn't in that business account. Check both IDs.");
        if (!phone.Registered)
        {
            if (req.Pin is null)
                throw new BadHttpRequestException(
                    "This number isn't registered yet. Choose a 6-digit PIN for it, type it here and keep it: Meta may ask for it later.");
            await client.RegisterAsync(req.PhoneNumberId, req.Pin, req.AccessToken, ct);
        }

        var connection = await db.WhatsAppConnections.FirstOrDefaultAsync(c => c.WorkspaceId == id, ct);
        if (connection is null)
            db.WhatsAppConnections.Add(connection = new WhatsAppConnection { WorkspaceId = id });
        else if (connection.BusinessAccountId != req.BusinessAccountId)
            // Another business account doesn't have the approved wordings.
            db.WhatsAppMessages.RemoveRange(db.WhatsAppMessages.Where(m => m.WorkspaceId == id));
        connection.PhoneNumberId = req.PhoneNumberId;
        connection.BusinessAccountId = req.BusinessAccountId;
        connection.AppId = token.AppId;
        connection.AccessToken = Protector(id).Protect(req.AccessToken);
        connection.TokenExpiresAt = token.ExpiresAt;
        connection.Number = phone.Number;
        connection.Name = phone.Name;
        connection.ConnectedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return await StateAsync(false, ct);
    }

    /// <summary>Forgets the number and its token. Nothing changes in the owner's Meta account.</summary>
    public async Task DisconnectAsync(CancellationToken ct)
    {
        var id = await workspace.IdAsync();
        await db.WhatsAppMessages.Where(m => m.WorkspaceId == id).ExecuteDeleteAsync(ct);
        await db.WhatsAppConnections.Where(c => c.WorkspaceId == id).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// Sends the owner's wording for approval: with the button when there is
    /// a link, and without it for the visits the link doesn't go with.
    /// </summary>
    public async Task<WhatsAppState> SubmitAsync(SubmitWhatsAppMessageRequest req, CancellationToken ct)
    {
        var connection = await ConnectionAsync(ct);
        var body = req.Body.Replace("\r", "").Trim();
        const char word = '\u0001';
        var edges = Words().Replace(body, $"{word}").Trim(' ', '\n', '.', ',', '!', '?', '،', '؟');
        if (edges.Length == 0 || edges[0] == word || edges[^1] == word)
            throw new BadHttpRequestException(
                "WhatsApp wants normal words at the start and at the end of the message, not a {word}.");
        var link = LinkOf(req.LinkUrl);
        var label = (req.LinkLabel ?? "").Trim();
        if (link.Length > 0 && label.Length == 0)
            throw new BadHttpRequestException("Type the text on the button.");
        // The link button is part of Pro.
        if (link.Length > 0) await workspace.RequirePlanAsync(SubscriptionPlan.Pro);

        var token = TokenOf(connection);
        var workspaceName = await db.Workspaces
            .Where(w => w.Id == connection.WorkspaceId).Select(w => w.Name).FirstAsync(ct);
        var sample = req.HasInvoice
            ? await client.UploadSampleAsync(connection.AppId, SampleInvoice(), token, ct)
            : null;
        var now = time.GetUtcNow();
        bool[] kinds = link.Length > 0 ? [false, true] : [false];
        foreach (var withLink in kinds)
        {
            var message = new WhatsAppMessage
            {
                WorkspaceId = connection.WorkspaceId,
                TemplateName = $"flatseat_{connection.WorkspaceId}_{now:yyyyMMddHHmmss}_{(withLink ? "link" : "plain")}",
                Language = req.Language,
                Body = body,
                LinkLabel = withLink ? label : "",
                LinkUrl = withLink ? link : "",
                HasInvoice = req.HasInvoice,
                CreatedAt = now,
            };
            message.Status = StatusOf(await client.CreateTemplateAsync(
                connection.BusinessAccountId, Template(message, sample, workspaceName), token, ct));
            db.WhatsAppMessages.Add(message);
            // Saved one by one: if the second is refused, the first isn't lost.
            await db.SaveChangesAsync(ct);
        }
        return await StateAsync(false, ct);
    }

    public async Task SendAsync(SendWhatsAppMessageRequest req, CancellationToken ct)
    {
        var connection = await ConnectionAsync(ct);
        var message = await db.WhatsAppMessages.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == req.MessageId && m.WorkspaceId == connection.WorkspaceId, ct);
        if (message is not { Status: WhatsAppMessageStatus.Approved })
            throw new BadHttpRequestException("WhatsApp hasn't approved this wording yet.", StatusCodes.Status409Conflict);
        if (message.LinkUrl.Length > 0) await workspace.RequirePlanAsync(SubscriptionPlan.Pro);

        var token = TokenOf(connection);
        var components = new List<object>();
        if (message.HasInvoice)
        {
            if (req.Invoice is not { } pdf || !pdf.AsSpan().StartsWith("%PDF-"u8))
                throw new BadHttpRequestException("The invoice PDF is missing.");
            var name = OneLine(req.InvoiceName ?? "");
            var media = await client.UploadPdfAsync(connection.PhoneNumberId, pdf, token, ct);
            var document = new { id = media, filename = name.Length == 0 ? "Invoice.pdf" : name };
            components.Add(new { type = "header", parameters = new[] { new { type = "document", document } } });
        }
        var words = Words().Matches(message.Body)
            .Select(w => OneLine(req.Words.GetValueOrDefault(w.Groups[1].Value) ?? ""))
            .Select(text => new { type = "text", text = text.Length == 0 ? "-" : text }).ToArray();
        if (words.Length > 0) components.Add(new { type = "body", parameters = words });

        await client.SendMessageAsync(connection.PhoneNumberId, new
        {
            messaging_product = "whatsapp",
            recipient_type = "individual",
            to = req.To.TrimStart('+'),
            type = "template",
            template = new { name = message.TemplateName, language = new { code = message.Language }, components },
        }, token, ct);
    }

    // The workspace is part of the purpose: a token copied to another
    // workspace's row can't be read.
    IDataProtector Protector(int workspaceId) => protection.CreateProtector("whatsapp-token", $"{workspaceId}");

    string TokenOf(WhatsAppConnection connection)
    {
        try
        {
            return Protector(connection.WorkspaceId).Unprotect(connection.AccessToken);
        }
        catch (CryptographicException)
        {
            throw new BadHttpRequestException("Connect WhatsApp again in Settings.", StatusCodes.Status409Conflict);
        }
    }

    async Task<WhatsAppConnection> ConnectionAsync(CancellationToken ct)
    {
        var id = await workspace.IdAsync();
        return await db.WhatsAppConnections.AsNoTracking().FirstOrDefaultAsync(c => c.WorkspaceId == id, ct)
            ?? throw new BadHttpRequestException("Connect WhatsApp first, in Settings.", StatusCodes.Status409Conflict);
    }

    static object Template(WhatsAppMessage message, string? sample, string workspaceName)
    {
        var examples = new List<string>();
        // {First name} → {{1}}; every use gets its own number.
        var text = Words().Replace(message.Body, word =>
        {
            examples.Add(Examples[word.Groups[1].Value]);
            return $"{{{{{examples.Count}}}}}";
        });
        var components = new List<object>();
        if (sample is not null)
            components.Add(new { type = "HEADER", format = "DOCUMENT", example = new { header_handle = new[] { sample } } });
        components.Add(examples.Count == 0
            ? new { type = "BODY", text }
            : new { type = "BODY", text, example = new { body_text = new[] { examples.ToArray() } } });
        if (message.LinkUrl.Length > 0)
        {
            // Its own footer: WhatsApp may refuse two wordings that are the same.
            var footer = OneLine(workspaceName);
            if (footer.Length > 0)
                components.Add(new { type = "FOOTER", text = footer.Length > 60 ? footer[..60] : footer });
            components.Add(new
            {
                type = "BUTTONS",
                buttons = new[] { new { type = "URL", text = message.LinkLabel, url = message.LinkUrl } },
            });
        }
        return new
        {
            name = message.TemplateName,
            language = message.Language,
            category = "UTILITY",
            parameter_format = "POSITIONAL",
            components,
        };
    }

    /// <summary>Drops wordings older than the newest approved one of the same kind.</summary>
    List<WhatsAppMessage> ForgetReplaced(List<WhatsAppMessage> newestFirst)
    {
        var old = newestFirst.GroupBy(m => m.LinkUrl.Length > 0)
            .SelectMany(kind => kind.SkipWhile(m => m.Status != WhatsAppMessageStatus.Approved).Skip(1)).ToList();
        db.WhatsAppMessages.RemoveRange(old);
        return newestFirst.Except(old).ToList();
    }

    static WhatsAppMessageStatus StatusOf(string status) => status switch
    {
        "APPROVED" => WhatsAppMessageStatus.Approved,
        "PENDING" or "IN_APPEAL" => WhatsAppMessageStatus.Pending,
        _ => WhatsAppMessageStatus.Rejected, // REJECTED, PAUSED, DISABLED …
    };

    /// <summary>WhatsApp refuses new lines and long gaps in the words it fills in.</summary>
    static string OneLine(string text)
    {
        var line = Spaces().Replace(text, " ").Trim();
        return line.Length > 200 ? line[..200] : line;
    }

    /// <summary>"g.page/r/…" → "https://g.page/r/…"; empty without a link.</summary>
    static string LinkOf(string? text)
    {
        var link = (text ?? "").Trim();
        if (link.Length == 0) return "";
        if (!link.Contains("://")) link = "https://" + link;
        return Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" &&
               uri.Host.Contains('.') && !link.Contains('{')
            ? uri.AbsoluteUri
            : throw new BadHttpRequestException("This doesn't look like a link. It should look like https://…");
    }

    /// <summary>A one-line PDF for Meta's reviewers.</summary>
    static byte[] SampleInvoice()
    {
        const string page = "BT /F1 18 Tf 72 720 Td (Invoice INV-0142 - Total 215 EGP) Tj ET";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {page.Length} >>\nstream\n{page}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        foreach (var (index, content) in objects.Index())
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{index + 1} 0 obj\n{content}\nendobj\n");
        }
        var table = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
