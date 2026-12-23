using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace CravingForecast.Api;

/// <summary>
/// Settings for serving the web app from another host (Cloudflare Pages), which passes /api requests on to this one.
/// With none of them set, this API serves the web app itself.
/// </summary>
public static class WebAddress
{
    /// <summary>Where people open Salus: App:WebAddress once the web app has moved, otherwise App:BaseUrl.</summary>
    public static string Site(IConfiguration config) =>
        (Moved(config) ?? config["App:BaseUrl"] ?? "http://localhost:5077").TrimEnd('/');

    /// <summary>
    /// Once App:WebAddress is set, pages and files here redirect there, so visits to the old address don't use up
    /// this server's daily download allowance. The API itself keeps answering: the phone and Windows apps use it.
    /// </summary>
    public static IApplicationBuilder UseMovedWebApp(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        var request = context.Request;
        if (Moved(context.RequestServices.GetRequiredService<IConfiguration>()) is not { } site
            || request.Path.StartsWithSegments("/api")
            || !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)))
            return next(context);
        context.Response.Redirect(site.TrimEnd('/') + request.Path.ToUriComponent() + request.QueryString.ToUriComponent());
        return Task.CompletedTask;
    });

    /// <summary>
    /// Who to count a request against when limiting attempts. Requests passed on by Cloudflare all come from its
    /// addresses, so it sends the visitor's own, believed only alongside the shared Proxy:Key.
    /// </summary>
    public static string Visitor(HttpContext context)
    {
        var key = context.RequestServices.GetRequiredService<IConfiguration>()["Proxy:Key"];
        if (!string.IsNullOrEmpty(key)
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(context.Request.Headers["X-Salus-Proxy-Key"].ToString()))
            && IPAddress.TryParse(context.Request.Headers["X-Salus-Client-IP"].ToString(), out var visitor))
            return visitor.ToString();
        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    private static string? Moved(IConfiguration config) =>
        config["App:WebAddress"] is { Length: > 0 } address ? address : null;
}
