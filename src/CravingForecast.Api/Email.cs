using System.Net;
using System.Text.Json;

namespace CravingForecast.Api;

/// <summary>An email to send. <c>ReplyTo</c>, when set, is where a reply goes instead of the sender.</summary>
public sealed record OutgoingEmail(string To, string Subject, string Text, string Html, string? ReplyTo = null);

/// <summary>Whether email can go out: <c>Off</c> means none is set up, and <c>Unknown</c> that the email service didn't answer.</summary>
public enum EmailState { Ok, Off, KeyRefused, AccountOff, SenderUnverified, Unknown }

public interface IEmailSender
{
    Task SendAsync(OutgoingEmail email, CancellationToken ct = default);

    /// <summary>Asks whether an email would go out, without sending one.</summary>
    Task<EmailState> CheckAsync(CancellationToken ct = default) => Task.FromResult(EmailState.Ok);
}

/// <summary>
/// Sends through Brevo's web API (free hosts block ordinary email ports). Configured with Email:BrevoApiKey, a
/// private server setting, never in the repo, and Email:Sender, an address verified with Brevo.
/// </summary>
public sealed class BrevoEmailSender(HttpClient http, IConfiguration config, TimeProvider clock, ILogger<BrevoEmailSender> log) : IEmailSender
{
    // Pasted settings often bring a space or a line break along.
    private string? Key => config["Email:BrevoApiKey"]?.Trim();
    private string? Sender => config["Email:Sender"]?.Trim();

    private sealed record Checked(EmailState State, DateTimeOffset Until);
    private Checked? _checked;

    /// <summary>
    /// Brevo's answer is kept for ten minutes, or for one after a problem, so a fix shows soon. Brevo accepts emails from a
    /// sender it doesn't know and then drops them, so the sender is looked up too.
    /// </summary>
    public async Task<EmailState> CheckAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(Key) || string.IsNullOrEmpty(Sender)) return EmailState.Off;
        if (_checked is { } last && clock.GetUtcNow() < last.Until) return last.State;

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        EmailState state;
        try { state = await AskBrevoAsync(limit.Token); }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Couldn't ask Brevo whether email works");
            state = EmailState.Unknown;
        }
        _checked = new(state, clock.GetUtcNow() + TimeSpan.FromMinutes(state == EmailState.Ok ? 10 : 1));
        return state;
    }

    private async Task<EmailState> AskBrevoAsync(CancellationToken ct)
    {
        using var account = await GetAsync("account", ct);
        if (account is null) return EmailState.KeyRefused;
        if (account.RootElement.TryGetProperty("relay", out var relay) && relay.TryGetProperty("enabled", out var enabled) && !enabled.GetBoolean())
        {
            log.LogWarning("Brevo hasn't turned on sending for this account (Transactional emails).");
            return EmailState.AccountOff;
        }

        var domain = Sender![(Sender!.IndexOf('@') + 1)..];
        if (await ListsAsync("senders", "senders", "email", Sender!, "active", ct) ||
            await ListsAsync("senders/domains", "domains", "domain_name", domain, "authenticated", ct))
            return EmailState.Ok;
        log.LogWarning("The address in Email:Sender isn't a verified sender in Brevo, so Brevo drops what it's asked to send.");
        return EmailState.SenderUnverified;
    }

    /// <summary>Whether a list from Brevo has this value with the given mark on it.</summary>
    private async Task<bool> ListsAsync(string path, string list, string name, string value, string mark, CancellationToken ct)
    {
        using var answer = await GetAsync(path, ct);
        return answer is not null && answer.RootElement.TryGetProperty(list, out var items) && items.EnumerateArray().Any(x =>
            string.Equals(x.GetProperty(name).GetString(), value, StringComparison.OrdinalIgnoreCase) && x.GetProperty(mark).GetBoolean());
    }

    /// <summary>Brevo's answer, or null when it refuses the key, which it also does when it blocks the server's IP address.</summary>
    private async Task<JsonDocument?> GetAsync(string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.brevo.com/v3/{path}");
        request.Headers.TryAddWithoutValidation("api-key", Key);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            log.LogWarning("Brevo refused the key in Email:BrevoApiKey: {Answer}", body);
            return null;
        }
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(body);
    }

    public async Task SendAsync(OutgoingEmail email, CancellationToken ct = default)
    {
        var sender = Sender is { Length: > 0 } s ? s
            : throw new InvalidOperationException("Email:Sender must be set with Email:BrevoApiKey.");
        var body = new Dictionary<string, object>
        {
            ["sender"] = new { name = "Salus", email = sender },
            ["to"] = new[] { new { email = email.To } },
            ["subject"] = email.Subject,
            ["textContent"] = email.Text,
            ["htmlContent"] = email.Html
        };
        if (email.ReplyTo is { } replyTo) body["replyTo"] = new { email = replyTo };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email") { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("api-key", Key);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Brevo answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(ct)}");
    }
}

/// <summary>Writes each email to a folder as JSON instead of sending it. Used by the browser walk-through.</summary>
public sealed class FolderEmailSender(string folder) : IEmailSender
{
    public async Task SendAsync(OutgoingEmail email, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(email), ct);
    }
}

/// <summary>With no email service configured, nothing is sent; a warning says so (without the link).</summary>
public sealed class NotConfiguredEmailSender(ILogger<NotConfiguredEmailSender> log) : IEmailSender
{
    public Task SendAsync(OutgoingEmail email, CancellationToken ct = default)
    {
        log.LogWarning("Email isn't set up (Email:BrevoApiKey), so \"{Subject}\" wasn't sent.", email.Subject);
        return Task.CompletedTask;
    }

    public Task<EmailState> CheckAsync(CancellationToken ct = default) => Task.FromResult(EmailState.Off);
}

public static class Emails
{
    /// <summary>Whether it's certain that nothing can be sent. An unverified sender isn't: Brevo may know it another way.</summary>
    public static bool CantSend(this EmailState state) => state is EmailState.Off or EmailState.KeyRefused or EmailState.AccountOff;

    /// <summary>A contact-form message, sent to the owner's own inbox; replying answers the person who wrote.</summary>
    public static OutgoingEmail ContactMessage(string to, string from, string message, DateTimeOffset at)
    {
        var html = WebUtility.HtmlEncode(message).Replace("\n", "<br>");
        return new OutgoingEmail(to, $"Salus contact form: message from {from}",
            $"""
             {from} wrote through the Salus contact form on {at:yyyy-MM-dd HH:mm} UTC:

             {message}

             Reply to this email to answer them.
             """,
            $"""
             <div style="font-family:system-ui,-apple-system,'Segoe UI',sans-serif;color:#1E2A24;line-height:1.5">
               <p style="margin:0 0 12px"><b>{WebUtility.HtmlEncode(from)}</b> wrote through the Salus contact form on {at:yyyy-MM-dd HH:mm} UTC:</p>
               <blockquote style="margin:0 0 12px;padding:12px 16px;background:#F4EDE2;border-radius:12px">{html}</blockquote>
               <p style="margin:0;color:#5E5448;font-size:13px">Reply to this email to answer them.</p>
             </div>
             """,
            ReplyTo: from);
    }

    public static OutgoingEmail PasswordReset(string to, string link)
    {
        var safe = WebUtility.HtmlEncode(link);
        return new OutgoingEmail(to, "Reset your Salus password",
            $"""
             Someone, hopefully you, asked to reset the password for your Salus account.

             Choose a new password here. The link works once, for the next hour:
             {link}

             If you didn't ask for this, you can ignore this email. Your password stays the same.

             Salus
             """,
            $"""
             <div style="font-family:system-ui,-apple-system,'Segoe UI',sans-serif;background:#F4EDE2;padding:32px 16px">
               <div style="max-width:480px;margin:0 auto;background:#FFFCF7;border-radius:20px;padding:28px;color:#1E2A24">
                 <p style="margin:0 0 4px;font-size:20px;font-weight:800">Salus</p>
                 <h1 style="margin:0 0 12px;font-size:22px">Reset your password</h1>
                 <p style="margin:0 0 20px;line-height:1.5;color:#4A4238">Someone, hopefully you, asked to reset the password for your Salus account. The button works once, for the next hour.</p>
                 <a href="{safe}" style="display:inline-block;background:#3F6B4E;color:#fff;text-decoration:none;font-weight:700;padding:14px 22px;border-radius:14px">Choose a new password</a>
                 <p style="margin:20px 0 0;font-size:13px;line-height:1.5;color:#5E5448">If you didn't ask for this, you can ignore this email. Your password stays the same.</p>
               </div>
             </div>
             """);
    }
}
