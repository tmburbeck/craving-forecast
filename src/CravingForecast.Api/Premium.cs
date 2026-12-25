using System.Security.Claims;

namespace CravingForecast.Api;

/// <summary>That an account has Premium, and where it came from. Kept with the account, so deleting the account removes it.</summary>
/// <param name="Until">When it ends. Null has no end.</param>
public sealed record PremiumAccess(string Source, DateTimeOffset? Until = null);

/// <summary>
/// The one place that says whether someone has Premium. Nothing is sold yet, so today that means the testers named in the server's
/// Premium:Testers setting, by sign-in email and separated by commas. The addresses stay in that setting, never in the repository.
/// </summary>
public sealed class Premium(IConfiguration config, TimeProvider clock)
{
    public bool Has(UserState u, ClaimsPrincipal user) =>
        u.Premium is { } p && (p.Until is not { } end || end > clock.GetUtcNow()) || IsTester(user);

    private bool IsTester(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.Email) is { Length: > 0 } email
        && (config["Premium:Testers"] ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Contains(email, StringComparer.OrdinalIgnoreCase);
}
