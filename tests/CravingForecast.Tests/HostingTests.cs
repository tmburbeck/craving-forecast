using System.Net;
using System.Text.Json;
using CravingForecast.Api;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace CravingForecast.Tests;

/// <summary>The pieces that depend on where Salus is hosted: the database address and the email service.</summary>
public class HostingTests
{
    [Fact]
    public void A_postgres_address_becomes_an_encrypted_npgsql_connection()
    {
        const string address = "postgresql://postgres.abc:p%40ss%3Aword@aws-0-us-west-1.pooler.supabase.com:5432/postgres";
        Assert.True(Database.IsPostgres(address));
        Assert.False(Database.IsPostgres("Data Source=salus.db"));
        Assert.False(Database.IsPostgres(null));

        var c = new NpgsqlConnectionStringBuilder(Database.NpgsqlAddress(address));
        Assert.Equal(("aws-0-us-west-1.pooler.supabase.com", 5432, "postgres.abc", "p@ss:word", "postgres", SslMode.Require),
            (c.Host, c.Port, c.Username, c.Password, c.Database, c.SslMode));
    }

    private sealed class Recorder(HttpStatusCode answer) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public JsonElement Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement;
            return new HttpResponseMessage(answer) { Content = new StringContent("""{"message":"nope"}""") };
        }
    }

    private static BrevoEmailSender Brevo(Recorder recorder) => new(new HttpClient(recorder), new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Email:BrevoApiKey"] = "key-1", ["Email:Sender"] = "salus@example.org" }).Build(),
        TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<BrevoEmailSender>.Instance);

    [Fact]
    public async Task Email_goes_to_brevo_with_the_key_and_a_reply_address()
    {
        var recorder = new Recorder(HttpStatusCode.Created);
        await Brevo(recorder).SendAsync(new OutgoingEmail("ana@example.com", "Hi", "text", "<b>html</b>", "reply@example.com"));

        Assert.Equal("https://api.brevo.com/v3/smtp/email", recorder.Request!.RequestUri!.ToString());
        Assert.Equal("key-1", recorder.Request.Headers.GetValues("api-key").Single());
        Assert.Equal("salus@example.org", recorder.Body.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("ana@example.com", recorder.Body.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("text", recorder.Body.GetProperty("textContent").GetString());
        Assert.Equal("<b>html</b>", recorder.Body.GetProperty("htmlContent").GetString());
        Assert.Equal("reply@example.com", recorder.Body.GetProperty("replyTo").GetProperty("email").GetString());
    }

    [Fact]
    public async Task A_refused_email_is_an_error()
    {
        var e = await Assert.ThrowsAsync<HttpRequestException>(() =>
            Brevo(new Recorder(HttpStatusCode.Unauthorized)).SendAsync(new OutgoingEmail("a@example.com", "Hi", "t", "h")));
        Assert.Contains("401", e.Message);
    }
}
