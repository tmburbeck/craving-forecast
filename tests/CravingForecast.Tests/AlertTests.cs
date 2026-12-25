using System.Net;
using CravingForecast.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CravingForecast.Tests;

public class AlertTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class BrokenMailbox : IEmailSender
    {
        public Task SendAsync(OutgoingEmail email, CancellationToken ct = default) => throw new HttpRequestException("no");
    }

    private readonly AlertLog _errors = new();
    private readonly FakeMailbox _mail = new();
    private readonly Clock _clock = new();

    private AlertSender Sender(string? alertsTo = null, string? contact = "owner@example.com", IEmailSender? mail = null) => new(_errors, mail ?? _mail,
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Alerts:To"] = alertsTo, ["Contact:ForwardTo"] = contact }).Build(),
        _clock, NullLogger<AlertSender>.Instance);

    private ILogger Log => _errors.CreateLogger("Salus.Test");

    [Fact]
    public async Task An_error_reaches_the_owner_once_and_the_next_ones_wait_an_hour()
    {
        var sender = Sender();
        await sender.SendDueAsync();
        Assert.Empty(_mail.Sent);

        Log.LogError("Nudge dispatch failed");
        await sender.SendDueAsync();
        Assert.Equal("owner@example.com", Assert.Single(_mail.Sent).To);
        Assert.Contains("Nudge dispatch failed", _mail.Sent[0].Text);

        for (var i = 0; i < 59; i++)
        {
            Log.LogError("Nudge dispatch failed");
            _clock.Now += TimeSpan.FromMinutes(1);
            await sender.SendDueAsync();
        }
        Assert.Single(_mail.Sent);
        _clock.Now += TimeSpan.FromMinutes(1);
        await sender.SendDueAsync();
        Assert.Equal(2, _mail.Sent.Count);
        Assert.Contains("59 times", _mail.Sent[1].Text);
    }

    [Fact]
    public async Task An_alert_says_where_it_went_wrong_and_nothing_about_a_person()
    {
        try { ThrowAbout("ana@example.com"); }
        catch (Exception e) { Log.LogError(e, "Couldn't write to {Address}", "ana@example.com"); }
        await Sender().SendDueAsync();

        var mail = Assert.Single(_mail.Sent);
        Assert.Contains("Couldn't write to {Address}", mail.Text);
        Assert.Contains("InvalidOperationException, FormatException", mail.Text);
        Assert.Contains(nameof(ThrowAbout), mail.Text);
        Assert.DoesNotContain("ana@", mail.Text);
        Assert.DoesNotContain("ana@", mail.Html);
    }

    private static void ThrowAbout(string person) => throw new InvalidOperationException(person, new FormatException(person));

    [Fact]
    public async Task Warnings_and_people_leaving_early_raise_no_alert()
    {
        Log.LogWarning("Keep-awake visit failed");
        Log.LogError(new TaskCanceledException(), "Stopped");
        await Sender().SendDueAsync();
        Assert.Empty(_mail.Sent);
    }

    [Fact]
    public async Task Alerts_can_have_their_own_address_or_none()
    {
        Log.LogError("One");
        await Sender("alerts@example.com").SendDueAsync();
        Assert.Equal("alerts@example.com", Assert.Single(_mail.Sent).To);

        Log.LogError("Two");
        await Sender(contact: null).SendDueAsync();
        Assert.Single(_mail.Sent);
    }

    [Fact]
    public async Task Email_being_down_doesnt_stop_the_server()
    {
        Log.LogError("One");
        await Sender(mail: new BrokenMailbox()).SendDueAsync();
    }

    [Fact]
    public async Task Many_kinds_of_error_still_make_one_short_email()
    {
        for (var i = 0; i < 50; i++) _errors.CreateLogger($"Part {i}").LogError("Broken");
        await Sender().SendDueAsync();
        Assert.Contains("And 30 more of other kinds", Assert.Single(_mail.Sent).Text);
    }

    [Fact]
    public async Task The_running_server_collects_its_own_errors()
    {
        using var api = new ContactApi();
        api.CreateClient();
        api.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Salus.Test").LogError("Something broke");
        await api.Services.GetRequiredService<AlertSender>().SendDueAsync();
        Assert.Contains(api.Mail.Sent, m => m.To == "owner@example.com" && m.Text.Contains("Something broke"));
    }

    [Fact]
    public async Task The_health_check_covers_the_database()
    {
        using var api = new SalusApi();
        Assert.Equal(HttpStatusCode.OK, (await api.CreateClient().GetAsync("/api/health/database")).StatusCode);
    }
}
