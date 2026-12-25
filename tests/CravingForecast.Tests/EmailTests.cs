using System.Net;
using System.Net.Http.Json;
using CravingForecast.Api;
using CravingForecast.Core.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CravingForecast.Tests;

/// <summary>Stands in for Brevo, with answers in the shape its documentation gives.</summary>
public sealed class FakeBrevo : HttpMessageHandler
{
    public bool KeyWorks { get; set; } = true;
    public bool AccountOn { get; set; } = true;
    public string Senders { get; set; } = """{"senders":[{"id":1,"name":"Salus","email":"Hello@example.com","active":true}]}""";
    public string Domains { get; set; } = """{"domains":[]}""";
    public List<string> Asked { get; } = [];
    public List<string> Keys { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Asked.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
        Keys.Add(request.Headers.GetValues("api-key").Single());
        var (status, body) = request.RequestUri.AbsolutePath switch
        {
            _ when !KeyWorks => (HttpStatusCode.Unauthorized, """{"message":"Key not found","code":"unauthorized"}"""),
            "/v3/account" => (HttpStatusCode.OK, $$"""{"email":"owner@example.com","relay":{"enabled":{{(AccountOn ? "true" : "false")}},"data":{ } } }"""),
            "/v3/senders" => (HttpStatusCode.OK, Senders),
            "/v3/senders/domains" => (HttpStatusCode.OK, Domains),
            _ => (HttpStatusCode.Created, """{"messageId":"1"}""")
        };
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}

public sealed class BrevoApi(string? key = "a-key", string? sender = "hello@example.com") : WebApplicationFactory<Program>
{
    private readonly TestDatabase _db = new();
    public FakeBrevo Brevo { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Salus"] = _db.Address,
            ["Auth:RequestsPerMinute"] = "1000",
            ["Push:DispatchEnabled"] = "false",
            ["App:BaseUrl"] = "https://salus.example.org",
            ["Contact:ForwardTo"] = "owner@example.com",
            ["Email:BrevoApiKey"] = key,
            ["Email:Sender"] = sender
        }));
        builder.ConfigureTestServices(s => s.AddHttpClient<BrevoEmailSender>().ConfigurePrimaryHttpMessageHandler(() => Brevo));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _db.Dispose();
    }
}

public class EmailTests
{
    private static async Task<(HttpStatusCode Code, string Says)> Health(HttpClient c)
    {
        var res = await c.GetAsync("/api/health/email");
        return (res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> Forgot(HttpClient c, string email) =>
        c.PostAsJsonAsync("/api/auth/forgot", new ForgotPasswordRequest(email));

    [Fact]
    public async Task With_everything_set_up_a_reset_link_goes_to_brevo()
    {
        using var api = new BrevoApi();
        var c = api.CreateClient();
        (await c.PostAsJsonAsync("/api/auth/register", new AuthRequest("ana@example.com", "correct horse battery"))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.OK, (await Health(c)).Code);
        Assert.Equal(HttpStatusCode.OK, (await Forgot(c, "ana@example.com")).StatusCode);
        Assert.Equal(1, api.Brevo.Asked.Count(x => x == "POST /v3/smtp/email"));
        Assert.Equal(1, api.Brevo.Asked.Count(x => x == "GET /v3/account")); // asked once, then remembered
    }

    [Fact]
    public async Task A_refused_key_is_said_out_loud_and_the_same_to_everyone()
    {
        using var api = new BrevoApi();
        api.Brevo.KeyWorks = false;
        var c = api.CreateClient();
        (await c.PostAsJsonAsync("/api/auth/register", new AuthRequest("ana@example.com", "correct horse battery"))).EnsureSuccessStatusCode();

        var (code, says) = await Health(c);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, code);
        Assert.Contains("refuses the key", says);

        var known = await Forgot(c, "ana@example.com");
        var unknown = await Forgot(c, "nobody@example.com");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, known.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unknown.StatusCode);
        Assert.Contains("no link on its way", await known.Content.ReadAsStringAsync());
        Assert.Contains("no link on its way", await unknown.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task With_no_email_set_up_neither_a_reset_nor_a_message_pretends_to_be_sent()
    {
        using var api = new BrevoApi(key: null);
        var c = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await Health(c)).Code); // a choice, not a fault
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Forgot(c, "ana@example.com")).StatusCode);
        var message = await c.PostAsJsonAsync("/api/contact", new ContactRequest("ana@example.com", "Hi, could you help me please?"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, message.StatusCode);
        Assert.Empty(api.Brevo.Asked);
    }

    [Fact]
    public async Task An_account_or_a_sender_brevo_wont_send_for_is_named()
    {
        using (var api = new BrevoApi())
        {
            api.Brevo.AccountOn = false;
            Assert.Contains("turned on sending", (await Health(api.CreateClient())).Says);
        }
        using (var api = new BrevoApi(sender: "someone-else@example.com"))
        {
            var (code, says) = await Health(api.CreateClient());
            Assert.Equal(HttpStatusCode.ServiceUnavailable, code);
            Assert.Contains("sender isn't verified", says);
            Assert.DoesNotContain("someone-else", says); // the page is public
        }
        using (var api = new BrevoApi(sender: "anything@salus.example"))
        {
            api.Brevo.Domains = """{"domains":[{"id":1,"domain_name":"salus.example","authenticated":true,"verified":true}]}""";
            Assert.Equal(HttpStatusCode.OK, (await Health(api.CreateClient())).Code);
        }
    }

    [Fact]
    public async Task Spaces_pasted_around_the_settings_do_no_harm()
    {
        using var api = new BrevoApi(key: " a-key\n", sender: "hello@example.com ");
        Assert.Equal(HttpStatusCode.OK, (await Health(api.CreateClient())).Code);
        Assert.All(api.Brevo.Keys, k => Assert.Equal("a-key", k));
    }
}
