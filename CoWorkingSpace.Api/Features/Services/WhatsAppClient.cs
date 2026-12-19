using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CoWorkingSpace.Api.Features.Services;

/// <summary>
/// Meta's Graph API for WhatsApp, with the owner's own token. Every failure
/// becomes a <see cref="BadHttpRequestException"/> with words the owner
/// understands. Never a 401: the app would think its own login ended.
/// </summary>
public class WhatsAppClient(HttpClient http, ILogger<WhatsAppClient> logger)
{
    /// <summary>The number, its name, and whether it is registered for sending.</summary>
    public sealed record Phone(string Number, string Name, bool Registered);

    public sealed record Token(string AppId, DateTimeOffset? ExpiresAt, HashSet<string> Permissions);

    public async Task<Token> InspectAsync(string token, CancellationToken ct)
    {
        var data = (await CallAsync(HttpMethod.Get,
            $"debug_token?input_token={Uri.EscapeDataString(token)}", token, null, ct))["data"];
        if (data?["is_valid"]?.GetValue<bool>() != true)
            throw new BadHttpRequestException("Meta says this access token isn't valid. Make a new one.");
        var expires = data["expires_at"]?.GetValue<long>() ?? 0;
        return new Token(
            Text(data["app_id"]),
            expires == 0 ? null : DateTimeOffset.FromUnixTimeSeconds(expires),
            (data["scopes"] as JsonArray ?? []).Select(Text).ToHashSet());
    }

    /// <summary>The number in that business account, or null when it isn't there.</summary>
    public async Task<Phone?> PhoneAsync(
        string businessAccountId, string phoneNumberId, string token, CancellationToken ct)
    {
        var answer = await CallAsync(HttpMethod.Get,
            $"{businessAccountId}/phone_numbers?fields=id,display_phone_number,verified_name,platform_type&limit=100",
            token, null, ct);
        return (answer["data"] as JsonArray ?? [])
            .Where(p => Text(p?["id"]) == phoneNumberId)
            .Select(p => new Phone(Text(p!["display_phone_number"]), Text(p["verified_name"]),
                Text(p["platform_type"]) == "CLOUD_API"))
            .FirstOrDefault();
    }

    public Task RegisterAsync(string phoneNumberId, string pin, string token, CancellationToken ct) =>
        CallAsync(HttpMethod.Post, $"{phoneNumberId}/register", token,
            Json(new { messaging_product = "whatsapp", pin }), ct);

    /// <summary>Uploads the example for a template's header; gives its handle.</summary>
    public async Task<string> UploadSampleAsync(string appId, byte[] pdf, string token, CancellationToken ct)
    {
        var session = Text((await CallAsync(HttpMethod.Post,
            $"{appId}/uploads?file_name=Invoice.pdf&file_length={pdf.Length}&file_type=application/pdf",
            token, null, ct))["id"]);
        var answer = await CallAsync(HttpMethod.Post, session, token, new ByteArrayContent(pdf), ct, request =>
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("OAuth", token);
            request.Headers.Add("file_offset", "0");
        });
        return Text(answer["h"]);
    }

    /// <summary>Sends a wording for approval; gives its status ("PENDING").</summary>
    public async Task<string> CreateTemplateAsync(
        string businessAccountId, object template, string token, CancellationToken ct) =>
        Text((await CallAsync(HttpMethod.Post,
            $"{businessAccountId}/message_templates", token, Json(template), ct))["status"]);

    /// <summary>Its status and why it was refused; null when Meta no longer has it.</summary>
    public async Task<(string Status, string? Reason)?> TemplateAsync(
        string businessAccountId, string name, string token, CancellationToken ct)
    {
        var answer = await CallAsync(HttpMethod.Get,
            $"{businessAccountId}/message_templates?name={Uri.EscapeDataString(name)}&fields=name,status,rejected_reason",
            token, null, ct);
        // "name" finds every template containing it.
        var found = (answer["data"] as JsonArray ?? []).FirstOrDefault(t => Text(t?["name"]) == name);
        if (found is null) return null;
        var reason = Text(found["rejected_reason"]);
        return (Text(found["status"]), reason is "" or "NONE" ? null : reason);
    }

    public async Task<string> UploadPdfAsync(string phoneNumberId, byte[] pdf, string token, CancellationToken ct)
    {
        var file = new ByteArrayContent(pdf);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        using var form = new MultipartFormDataContent
        {
            { new StringContent("whatsapp"), "messaging_product" },
            { new StringContent("application/pdf"), "type" },
            { file, "file", "invoice.pdf" },
        };
        return Text((await CallAsync(HttpMethod.Post, $"{phoneNumberId}/media", token, form, ct))["id"]);
    }

    public Task SendMessageAsync(string phoneNumberId, object message, string token, CancellationToken ct) =>
        CallAsync(HttpMethod.Post, $"{phoneNumberId}/messages", token, Json(message), ct);

    static StringContent Json(object body) =>
        new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    static string Text(JsonNode? node) => node is JsonValue value ? value.ToString() : "";

    async Task<JsonNode> CallAsync(HttpMethod method, string path, string token, HttpContent? body,
        CancellationToken ct, Action<HttpRequestMessage>? configure = null)
    {
        // "./" because an upload's path has a colon ("upload:abc"), which
        // would otherwise read as an address of its own.
        using var request = new HttpRequestMessage(method, new Uri("./" + path, UriKind.Relative)) { Content = body };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        configure?.Invoke(request);
        try
        {
            using var response = await http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            JsonNode? answer = null;
            try { answer = JsonNode.Parse(text); }
            catch (JsonException) { }
            if (response.IsSuccessStatusCode && answer is not null) return answer;
            throw Explain(answer?["error"], (int)response.StatusCode, path);
        }
        catch (Exception error) when (error is HttpRequestException ||
                                      error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning("WhatsApp didn't answer: {Reason}", error.GetType().Name);
            throw new BadHttpRequestException(
                path.EndsWith("/messages")
                    ? "WhatsApp didn't answer in time. The message may have been sent: check before sending it again."
                    : "Can't reach WhatsApp right now. Try again in a minute.",
                StatusCodes.Status502BadGateway);
        }
    }

    BadHttpRequestException Explain(JsonNode? error, int status, string path)
    {
        var code = error?["code"] is JsonValue c && c.TryGetValue<int>(out var number) ? number : 0;
        var details = new[] { error?["error_user_msg"], error?["error_data"]?["details"], error?["message"] }
            .Select(Text).FirstOrDefault(t => t.Length > 0) ?? $"error {status}";
        // Codes only: the message may hold a customer's number.
        logger.LogWarning("WhatsApp refused {Path}: {Status}, code {Code}, trace {Trace}",
            path.Split('?')[0], status, code, Text(error?["fbtrace_id"]));
        return new BadHttpRequestException(code switch
        {
            190 => "WhatsApp no longer accepts the access token. The owner has to connect WhatsApp again in Settings.",
            10 or (>= 200 and <= 299) =>
                "The access token isn't allowed to do this. Give its system user full control of the app and the WhatsApp account.",
            4 or 80007 or 130429 or 131048 or 131056 => "WhatsApp is asking to slow down. Try again in a few minutes.",
            131026 => "WhatsApp couldn't reach this number. Check that they use WhatsApp.",
            131042 => "WhatsApp needs a payment method. The owner adds it in Meta Business settings.",
            132001 or 132015 or 132016 =>
                "WhatsApp paused or removed this wording. The owner has to send it for approval again in Settings.",
            133005 => "The PIN is wrong. Type the two-step PIN this number already has.",
            _ => $"WhatsApp said: {details}",
        });
    }
}
