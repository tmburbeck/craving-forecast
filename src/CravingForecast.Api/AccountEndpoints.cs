using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CravingForecast.Core.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CravingForecast.Api;

/// <summary>What someone can do with their account while signed in, besides deleting it.</summary>
public static class AccountEndpoints
{
    // Names and typed words stay readable. It's a file to keep, never part of a web page.
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static void MapAccount(this RouteGroupBuilder me)
    {
        // Everything kept about the person, as it's stored, so nothing can be left out by forgetting to add it here.
        // Two things are described instead of included: the scrambled password, and the keys that let Salus write to a device.
        me.MapGet("/export", async (ClaimsPrincipal user, UserManager<AppUser> users, AppDbContext db, TimeProvider clock, HttpContext http) =>
        {
            if (await users.GetUserAsync(user) is not { } account) return Results.Unauthorized();
            var state = await db.States.AsNoTracking().Where(s => s.UserId == account.Id).Select(s => s.Json).FirstOrDefaultAsync();
            var devices = await db.PushSubscriptions.AsNoTracking().Where(s => s.UserId == account.Id).OrderBy(s => s.CreatedUtc).ToListAsync();
            var now = clock.GetUtcNow();
            var all = new JsonObject
            {
                ["about"] = "Everything Salus keeps about you. Your password is stored scrambled, so it can't be read and isn't here. The private keys for sending notifications to your devices are left out too.",
                ["downloadedAt"] = now.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                ["email"] = account.Email,
                ["devicesWithNotifications"] = new JsonArray([.. devices.Select(d => (JsonNode)new JsonObject
                {
                    ["service"] = Uri.TryCreate(d.Endpoint, UriKind.Absolute, out var at) ? at.Host : null,
                    ["address"] = d.Endpoint,
                    ["turnedOnAt"] = d.CreatedUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")
                })]),
                ["salus"] = state is null ? null : JsonNode.Parse(state)
            };
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(JsonSerializer.SerializeToUtf8Bytes(all, Readable), "application/json", $"salus-data-{now:yyyy-MM-dd}.json");
        }).RequireRateLimiting("auth");

        // A new password ends every other session: a phone's when it next renews its sign-in, a browser's within half an hour.
        me.MapPost("/password", async (ChangePasswordRequest r, ClaimsPrincipal user, UserManager<AppUser> users, SignInManager<AppUser> signIn, HttpContext http) =>
        {
            if (await users.GetUserAsync(user) is not { } account) return Results.Unauthorized();
            var result = await users.ChangePasswordAsync(account, r.CurrentPassword ?? "", r.NewPassword ?? "");
            if (!result.Succeeded)
                return Results.ValidationProblem(result.Errors.GroupBy(e => e.Code == "PasswordMismatch" ? "currentPassword" : "newPassword")
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Code == "PasswordMismatch" ? "That current password isn't right." : e.Description).ToArray()));
            // This browser gets a fresh cookie. The phone app, which sends a token instead, signs in again by itself.
            if (http.Request.Headers.Authorization.Count == 0) await signIn.RefreshSignInAsync(account);
            return Results.NoContent();
        }).RequireRateLimiting("auth");
    }
}
