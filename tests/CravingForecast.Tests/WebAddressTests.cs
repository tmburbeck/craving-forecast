using System.Net;
using System.Net.Http.Json;
using CravingForecast.Core.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace CravingForecast.Tests;

/// <summary>The API once the web app is served from Cloudflare instead.</summary>
public class WebAddressTests
{
    private const string Site = "https://salus.example.net";

    private static HttpClient Client(WebApplicationFactory<Program> api, params (string Key, string Value)[] settings) =>
        api.WithWebHostBuilder(b => { foreach (var (key, value) in settings) b.UseSetting(key, value); })
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task Pages_redirect_to_the_new_address_but_the_api_keeps_answering()
    {
        using var api = new SalusApi();
        var c = Client(api, ("App:WebAddress", Site));

        var page = await c.GetAsync("/reset-password?email=a%40b.c&code=x");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal($"{Site}/reset-password?email=a%40b.c&code=x", page.Headers.Location!.OriginalString);
        Assert.Equal($"{Site}/", (await c.GetAsync("/")).Headers.Location!.OriginalString);
        // A path that looks like another site stays on ours.
        Assert.StartsWith($"{Site}/", (await c.GetAsync("http://localhost//evil.example/x")).Headers.Location!.OriginalString);

        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/nope")).StatusCode);
    }

    [Fact]
    public async Task Without_a_new_address_nothing_redirects()
    {
        using var api = new SalusApi();
        Assert.Null((await Client(api).GetAsync("/today")).Headers.Location);
    }

    [Fact]
    public async Task Reset_links_use_the_new_address()
    {
        using var api = new ResetApi();
        var c = Client(api, ("App:WebAddress", Site));
        (await c.PostAsJsonAsync("/api/auth/register", new AuthRequest("moved@example.com", "correct horse battery"))).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync("/api/auth/forgot", new ForgotPasswordRequest("moved@example.com"))).EnsureSuccessStatusCode();
        Assert.StartsWith($"{Site}/reset-password?", api.Mail.LastResetLink("moved@example.com").Link);
    }

    [Fact]
    public async Task Attempts_are_counted_per_visitor_only_with_the_right_key()
    {
        async Task<HttpStatusCode> Attempt(HttpClient c, string ip, string key)
        {
            var m = new HttpRequestMessage(HttpMethod.Post, "/api/contact") { Content = JsonContent.Create(new ContactRequest("", "", null)) };
            m.Headers.Add("X-Salus-Client-IP", ip);
            m.Headers.Add("X-Salus-Proxy-Key", key);
            return (await c.SendAsync(m)).StatusCode;
        }

        using var api = new SalusApi();
        var c = Client(api, ("Proxy:Key", "secret"), ("Contact:MessagesPerHour", "1"));
        Assert.Equal(HttpStatusCode.BadRequest, await Attempt(c, "203.0.113.1", "secret"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Attempt(c, "203.0.113.1", "secret"));
        Assert.Equal(HttpStatusCode.BadRequest, await Attempt(c, "203.0.113.2", "secret"));
        // A made-up address with the wrong key doesn't get a fresh allowance.
        Assert.Equal(HttpStatusCode.BadRequest, await Attempt(c, "203.0.113.3", "guess"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Attempt(c, "203.0.113.4", "guess"));
    }
}
