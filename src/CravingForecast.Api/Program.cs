using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CravingForecast.Api;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<JsonOptions>(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false))); // a number could name an answer that doesn't exist
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Premium>();
builder.Services.AddSingleton<ForecastService>();

// ---------- Database: accounts, forecast state and token keys ----------
builder.Services.AddSalusDatabase();
builder.Services.AddScoped<IUserStore, DbUserStore>();

// ---------- Web notifications: keys, sender, and the once-a-minute nudge dispatcher ----------
builder.Services.AddSingleton<VapidKeyStore>();
builder.Services.AddSingleton<IPushSender, WebPushSender>();
builder.Services.AddSingleton<NudgeDispatcher>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<NudgeDispatcher>());
builder.Services.AddHostedService<KeepAwake>();

// ---------- Accounts: email + password, bearer tokens for the apps, cookies for a future web front end ----------
builder.Services.AddAuthorization();
builder.Services.AddIdentityApiEndpoints<AppUser>(o =>
    {
        // Long passwords over composition rules (NIST SP 800-63B); lock out after repeated failures.
        o.Password.RequiredLength = 10;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.User.RequireUniqueEmail = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AppDbContext>();

// The web app signs in with a cookie. An API answers "not signed in" with 401/403, never a redirect to a login page.
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "salus.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});

// Password-reset links work for an hour, and only once (using one changes the account's security stamp).
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));

// ---------- Email: Brevo when configured; a folder for the walk-through; otherwise nothing ----------
builder.Services.AddHttpClient<BrevoEmailSender>(c => c.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddSingleton<IEmailSender>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    if (config["Email:BrevoApiKey"] is { Length: > 0 })
        return sp.GetRequiredService<BrevoEmailSender>();
    if (config["Email:PickupDirectory"] is { Length: > 0 } folder)
        return new FolderEmailSender(folder);
    return ActivatorUtilities.CreateInstance<NotConfiguredEmailSender>(sp);
});

// ---------- Error alerts: what the server logs as an error reaches the owner's inbox ----------
builder.Services.AddSingleton<AlertLog>();
builder.Services.AddSingleton<ILoggerProvider>(sp => sp.GetRequiredService<AlertLog>());
builder.Services.AddSingleton<AlertSender>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AlertSender>());

// Tokens are signed with data-protection keys; keeping them in the database means a restart doesn't sign everyone out.
builder.Services.AddDataProtection().PersistKeysToDbContext<AppDbContext>().SetApplicationName("Salus");

// Slow down password guessing on the sign-in and sign-up endpoints, per client address.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        WebAddress.Visitor(ctx),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = ctx.RequestServices.GetRequiredService<IConfiguration>().GetValue("Auth:RequestsPerMinute", 10),
            Window = TimeSpan.FromMinutes(1)
        }));
    // The contact form: a few messages an hour from any one address keeps spam out of the owner's inbox.
    o.AddPolicy("contact", ctx => RateLimitPartition.GetFixedWindowLimiter(
        WebAddress.Visitor(ctx),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = ctx.RequestServices.GetRequiredService<IConfiguration>().GetValue("Contact:MessagesPerHour", 3),
            Window = TimeSpan.FromHours(1)
        }));
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await Database.PrepareAsync(db);
}

if (!app.Environment.IsDevelopment())
    app.UseHsts(); // browsers then insist on HTTPS for this site

// Hosts like Render end HTTPS in front of this server and pass plain HTTP on; ASPNETCORE_FORWARDEDHEADERS_ENABLED
// (set in the Dockerfile) restores the original scheme, which marks the sign-in cookie Secure.
app.UseMovedWebApp();
app.UseRateLimiter();

// The Blazor WebAssembly web app's files (compressed, cache-busted and served with ETags).
app.MapStaticAssets();

var api = app.MapGroup("/api");

// For checking a deployment: answers without touching the database.
api.MapGet("/health", () => Results.Ok(new { status = "ok", version = typeof(Program).Assembly.GetName().Version?.ToString() }));

// For the outside check that Salus is up (.github/workflows/uptime.yml), which needs to know the database answers too.
api.MapGet("/health/database", async (AppDbContext db, CancellationToken ct) =>
{
    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
    limit.CancelAfter(TimeSpan.FromSeconds(20));
    bool up;
    try { up = await db.Database.CanConnectAsync(limit.Token); }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { up = false; }
    return up ? Results.Ok(new { status = "ok" }) : Results.Json(new { status = "no database" }, statusCode: StatusCodes.Status503ServiceUnavailable);
}).RequireRateLimiting("auth");

// Says what's wrong with the email setup, never which address or key it is. No email set up at all is a choice, not a fault.
api.MapGet("/health/email", async (IEmailSender email, CancellationToken ct) => await email.CheckAsync(ct) switch
{
    EmailState.Ok => Results.Ok(new { status = "ok" }),
    EmailState.Off => Results.Ok(new { status = "email isn't set up" }),
    EmailState.KeyRefused => EmailTrouble("the email service refuses the key or the server's address"),
    EmailState.AccountOff => EmailTrouble("the email service hasn't turned on sending for the account"),
    EmailState.SenderUnverified => EmailTrouble("the sender isn't verified with the email service"),
    _ => EmailTrouble("the email service isn't answering")
}).RequireRateLimiting("auth");

static IResult EmailTrouble(string what) => Results.Json(new { status = what }, statusCode: StatusCodes.Status503ServiceUnavailable);

api.MapGet("/archetypes", () => ArchetypeCatalog.All.Select(a => new { a.Id, a.Name, a.Description }));

// /api/auth/register, /login, /refresh and the account-management endpoints.
var auth = api.MapGroup("/auth");
auth.MapIdentityApi<AppUser>().RequireRateLimiting("auth");

// ---------- Password reset ----------
// Identity's own /forgotPassword and /resetPassword only work for confirmed email addresses, and Salus doesn't
// ask people to confirm theirs, so these two do the same job for any account. Using a reset link proves the
// person owns the address, so it marks it confirmed.

// Always the same answer, so the page can't be used to find out who has an account. When no email can go out,
// everyone hears that, whichever address they typed.
auth.MapPost("/forgot", async (ForgotPasswordRequest r, UserManager<AppUser> users, IEmailSender email, IConfiguration config, ILogger<Program> log) =>
{
    if ((await email.CheckAsync()).CantSend())
    {
        log.LogError("A password-reset email couldn't be sent, because email isn't working. /api/health/email says why.");
        return Results.Problem("Salus can't send email right now, so there's no link on its way. Please try again later.", statusCode: 503);
    }
    if (await users.FindByEmailAsync((r.Email ?? "").Trim()) is { Email: { } address } user)
    {
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(await users.GeneratePasswordResetTokenAsync(user)));
        // The link uses the configured address, never the request's Host header, which an attacker could set to their own site.
        var site = WebAddress.Site(config);
        var link = $"{site}/reset-password?email={Uri.EscapeDataString(address)}&code={code}";
        try { await email.SendAsync(Emails.PasswordReset(address, link)); }
        catch (Exception e) { log.LogError(e, "Couldn't send a password-reset email"); }
    }
    return Results.Ok();
}).RequireRateLimiting("auth");

auth.MapPost("/reset", async (ResetPasswordRequest r, UserManager<AppUser> users) =>
{
    static IResult LinkNoGood() => Results.ValidationProblem(new Dictionary<string, string[]>
        { ["code"] = ["This reset link has expired or was already used. Ask for a new one."] });

    var user = await users.FindByEmailAsync((r.Email ?? "").Trim());
    if (user is null) return LinkNoGood();
    string token;
    try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(r.Code ?? "")); }
    catch (FormatException) { return LinkNoGood(); }

    var result = await users.ResetPasswordAsync(user, token, r.NewPassword ?? "");
    if (!result.Succeeded)
        return result.Errors.Any(e => e.Code == "InvalidToken")
            ? LinkNoGood()
            : Results.ValidationProblem(result.Errors.GroupBy(e => e.Code).ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));

    // A new password also lifts the lock from too many wrong guesses.
    await users.SetLockoutEndDateAsync(user, null);
    await users.ResetAccessFailedCountAsync(user);
    if (!user.EmailConfirmed)
    {
        user.EmailConfirmed = true;
        await users.UpdateAsync(user);
    }
    return Results.NoContent();
}).RequireRateLimiting("auth");

// ---------- Contact form ----------
// Messages go to Contact:ForwardTo, a private server setting holding the owner's own inbox, so no address is ever
// shown on the site. Replying to the email answers the person who wrote.
api.MapPost("/contact", async (ContactRequest r, IEmailSender email, IConfiguration config, ForecastService svc, ILogger<Program> log) =>
{
    // Bots fill in every field, including the hidden one; act as if it worked so they move on.
    if (!string.IsNullOrEmpty(r.Website)) return Results.NoContent();

    var from = (r.Email ?? "").Trim();
    var message = (r.Message ?? "").Trim();
    var errors = new Dictionary<string, string[]>();
    if (from.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(from, out var parsed) || parsed.Address != from)
        errors["email"] = ["Enter the email address you'd like a reply at."];
    if (message.Length < 10) errors["message"] = ["Write a little more so we can help."];
    else if (message.Length > 4000) errors["message"] = ["Keep it under 4,000 characters."];
    if (errors.Count > 0) return Results.ValidationProblem(errors);

    if (config["Contact:ForwardTo"] is not { Length: > 0 } to)
    {
        log.LogError("A contact-form message couldn't be delivered: Contact:ForwardTo isn't set.");
        return Results.Problem("The contact form isn't working right now. Please try again later.", statusCode: 503);
    }
    if ((await email.CheckAsync()).CantSend())
    {
        log.LogError("A contact-form message couldn't be delivered, because email isn't working. /api/health/email says why.");
        return Results.Problem("The contact form isn't working right now. Please try again later.", statusCode: 503);
    }
    try { await email.SendAsync(Emails.ContactMessage(to, from, message, svc.Now)); }
    catch (Exception e)
    {
        log.LogError(e, "Couldn't send a contact-form message");
        return Results.Problem("Your message couldn't be sent. Please try again later.", statusCode: 503);
    }
    return Results.NoContent();
}).RequireRateLimiting("contact");

// Ends a web (cookie) session. The apps forget their tokens instead.
auth.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
{
    await signIn.SignOutAsync();
    return Results.NoContent();
}).RequireAuthorization();

// Everything about a person lives under /api/me and is always the signed-in user's own data.
var me = api.MapGroup("/me").RequireAuthorization()
    // A sign-in token stays valid until it expires, so check the account still exists: after it's
    // deleted, an old token on another device is simply signed out.
    .AddEndpointFilter(async (context, next) =>
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var id = UserId(context.HttpContext.User);
        return await db.Users.AnyAsync(u => u.Id == id) ? await next(context) : Results.Unauthorized();
    });

static Guid UserId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

// Deletes the account and everything stored with it: forecast state, check-ins and notification subscriptions.
// It can't be undone, so it asks for the password again.
me.MapPost("/delete", async (DeleteAccountRequest r, ClaimsPrincipal user, UserManager<AppUser> users,
    SignInManager<AppUser> signIn, AppDbContext db, ILogger<Program> log) =>
{
    if (await users.GetUserAsync(user) is not { } account) return Results.Unauthorized();
    if (!await users.CheckPasswordAsync(account, r.Password ?? ""))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = ["That password isn't right."] });

    // The database removes these with the account too; deleting them first doesn't rely on that.
    await db.PushSubscriptions.Where(s => s.UserId == account.Id).ExecuteDeleteAsync();
    await db.States.Where(s => s.UserId == account.Id).ExecuteDeleteAsync();
    var result = await users.DeleteAsync(account);
    if (!result.Succeeded)
    {
        log.LogError("Couldn't delete an account: {Errors}", string.Join("; ", result.Errors.Select(e => e.Code)));
        return Results.Problem("Couldn't delete the account. Please try again.");
    }
    await signIn.SignOutAsync();
    return Results.NoContent();
}).RequireRateLimiting("auth");

me.MapAccount();

me.MapGet("", async (ClaimsPrincipal user, IUserStore store) =>
    Results.Ok(new MeResponse(user.FindFirstValue(ClaimTypes.Email) ?? user.Identity?.Name ?? "", await store.GetAsync(UserId(user)) is not null)));

// ---------- Onboarding (Layer 1) ----------
me.MapPost("/profile", async (OnboardingRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    var tzId = string.IsNullOrWhiteSpace(r.TimeZoneId) ? "America/Chicago" : r.TimeZoneId;
    if (Problem(r, tzId) is { } problem) return problem;
    var tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);

    var id = UserId(user);
    if (await store.GetAsync(id) is not null)
        return Results.Conflict(new { message = "This account has already done the quiz." });

    var start = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(svc.Now, tz).DateTime);
    var profile = new OnboardingProfile(r.WakeHour, r.BedHour, r.Schedule, r.LargestMeal, r.Graze, r.Skip,
        r.Triggers ?? [], r.CravingType, r.NudgeStyle, start, tzId);

    var state = new UserState { Id = id, Profile = profile };
    await store.CreateAsync(state);
    return Results.Created("/api/me", new OnboardingResponse(id, svc.Dto(state, start)));
});

static IResult? Problem(OnboardingRequest r, string tzId) =>
    r.WakeHour is < 0 or > 23 || r.BedHour is < 0 or > 23 ? Invalid("hours", "Wake and bed hours must be 0–23.")
    : r.WakeHour == r.BedHour ? Invalid("hours", AnswersText.SameHour)
    : !TimeZoneInfo.TryFindSystemTimeZoneById(tzId, out _) ? Invalid("timeZoneId", $"Unknown time zone '{tzId}'.")
    : null;

// ---------- Changing what the quiz and the go-tos say, any time ----------
me.MapGet("/profile", async (ClaimsPrincipal user, IUserStore store) =>
    await store.GetAsync(UserId(user)) is { } u ? Results.Ok(ForecastService.AboutMe(u)) : Results.NotFound());

me.MapPut("/profile", async (OnboardingRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    if (!string.IsNullOrWhiteSpace(r.TimeZoneId) && Problem(r, r.TimeZoneId) is { } wrong) return wrong;
    if (Problem(r, "UTC") is { } problem) return problem;
    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        u.ChangeProfile(u.Profile with
        {
            WakeHour = r.WakeHour, BedHour = r.BedHour, Schedule = r.Schedule, LargestMeal = r.LargestMeal, Graze = r.Graze, Skip = r.Skip,
            Triggers = r.Triggers ?? [], CravingType = r.CravingType, NudgeStyle = r.NudgeStyle,
            TimeZoneId = string.IsNullOrWhiteSpace(r.TimeZoneId) ? u.Profile.TimeZoneId : r.TimeZoneId
        }, svc.Now);
        return svc.Dto(u, svc.Today(u.Profile));
    });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

// The apps send this when the device is in another time zone than the account, such as after a flight.
me.MapPut("/time-zone", async (TimeZoneRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    if (string.IsNullOrWhiteSpace(r.TimeZoneId) || !TimeZoneInfo.TryFindSystemTimeZoneById(r.TimeZoneId, out _)) return Invalid("timeZoneId", "Unknown time zone.");
    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        u.ChangeProfile(u.Profile with { TimeZoneId = r.TimeZoneId }, svc.Now);
        return svc.Dto(u, svc.Today(u.Profile));
    });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

me.MapPut("/go-tos", async (GoTosRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    var (foods, activities) = (GoTos.Tidy(r.Foods ?? []), GoTos.Tidy(r.Activities ?? []));
    if (foods.Count > GoTos.Most || activities.Count > GoTos.Most) return Invalid("list", $"Keep each list to {GoTos.Most} or fewer.");
    if (foods.Concat(activities).Any(t => t.Length > GoTos.Longest)) return Invalid("text", $"Keep each one to {GoTos.Longest} letters or fewer.");
    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        u.Profile = u.Profile with { GoTos = foods.Count + activities.Count == 0 ? null : new GoTos(foods, activities) };
        return svc.Dto(u, svc.Today(u.Profile));
    });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

me.MapPut("/notifications", async (NotificationsRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        var now = u.Notifications;
        u.Notifications = new(r.HeadsUps ?? now.HeadsUps, r.Checkout ?? now.Checkout,
            r.Paused is { } pause ? pause ? svc.Now + NotificationChoices.Pause : null : now.PausedUntil);
        return svc.Asks(u, user);
    });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

// ---------- Forecast ----------
me.MapGet("/forecast", async (DateOnly? date, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    await store.GetAsync(UserId(user)) is { } u
        ? Results.Ok(svc.Dto(u, date ?? svc.Today(u.Profile)))
        : Results.NotFound());

// ---------- Check-ins (Layer 3 input) ----------
me.MapPost("/checkins", async (CheckInRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    if (r.Level is < 1 or > 10)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["level"] = ["Level must be 1–10."] });
    if (r.Cues?.Any(c => !Enum.IsDefined(c)) == true || r.Mood is { } m && !Enum.IsDefined(m))
        return Invalid("cues", "Pick from the listed cues and feelings.");

    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        // Without permission the craving still counts; the feeling and anything about hunger are left out.
        var may = u.Consent?.Now == true;
        u.CheckIns.Add(new CheckIn(r.At ?? svc.Now, r.Level, r.Context ?? [],
            Cues: r.Cues?.Where(c => may || !Cues.NeedsPermission(c)).Distinct().ToList(), Mood: may ? r.Mood : null));
        return svc.Dto(u, svc.Today(u.Profile));
    });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

// ---------- Answers kept only with permission: hunger, fullness, the choice after the wave, and its follow-up ----------
me.MapGet("/asks", async (ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    await store.GetAsync(UserId(user)) is { } u ? Results.Ok(svc.Asks(u, user)) : Results.NotFound());

// Saying no, now or later, erases what was kept.
me.MapPut("/keep-answers", async (KeepAnswersRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    var dto = await store.UpdateAsync(UserId(user), u => { u.SetConsent(r.Keep, svc.Now); return svc.Asks(u, user); });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

me.MapPost("/hunger", (HungerRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    Enum.IsDefined(r.Answer)
        ? RecordAsync(user, store, svc, u => u.Hunger.Add(new HungerAnswer(svc.Now, r.Answer)))
        : Task.FromResult(Invalid("answer", "Pick one of the answers.")));

me.MapPost("/fullness", (FullnessRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    Enum.IsDefined(r.Moment) && Enum.IsDefined(r.Feeling)
        ? RecordAsync(user, store, svc, u => u.Fullness.Add(new FullnessAnswer(svc.Now, r.Moment, r.Feeling)))
        : Task.FromResult(Invalid("feeling", "Pick one of the answers.")));

me.MapPost("/loops", (LoopRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    !Enum.IsDefined(r.Choice) ? Task.FromResult(Invalid("choice", "Pick one of the choices."))
    : r.Level is < 1 or > 10 ? Task.FromResult(Invalid("level", "Level must be 1–10."))
    : RecordAsync(user, store, svc, u => u.Loops.Add(new CravingLoop(Guid.NewGuid(), svc.Now, r.Choice, r.Level))));

me.MapPost("/loops/{id:guid}/follow-up", async (Guid id, FollowUpRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    IResult? problem = null;
    var result = await RecordAsync(user, store, svc, u =>
    {
        var i = u.Loops.FindIndex(l => l.Id == id);
        if (i < 0) problem = Results.NotFound();
        else if (!FollowUps.Fits(u.Loops[i].Choice, r.Answer)) problem = Invalid("answer", "That answer doesn't fit the question.");
        else if (u.Loops[i].After is null) u.Loops[i] = u.Loops[i] with { After = r.Answer, AfterAt = svc.Now }; // a double tap keeps the first answer
    });
    return problem ?? result;
});

me.MapPost("/loops/{id:guid}/helped", async (Guid id, HelpedRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    IResult? problem = null;
    var result = await RecordAsync(user, store, svc, u =>
    {
        var i = u.Loops.FindIndex(l => l.Id == id);
        if (i < 0) { problem = Results.NotFound(); return; }
        var loop = u.Loops[i];
        var own = Helping.OwnFor(loop.Choice, u.Profile.GoTos).FirstOrDefault(x => string.Equals(x, r.Own, StringComparison.OrdinalIgnoreCase));
        if (!Helping.Asks(loop.After) || (r.Help is { } help ? r.Own is not null || !Helping.AnswersFor(loop.Choice).Contains(help) : own is null))
            problem = Invalid("help", "That answer doesn't fit the question.");
        else if (loop is { Helped: null, HelpedOwn: null }) u.Loops[i] = loop with { Helped = r.Help, HelpedOwn = own }; // a double tap keeps the first answer
    });
    return problem ?? result;
});

static IResult Invalid(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

// The permission is checked here too, not only on the screens.
static async Task<IResult> RecordAsync(ClaimsPrincipal user, IUserStore store, ForecastService svc, Action<UserState> record)
{
    var refused = false;
    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        if (u.Consent?.Now is not true) refused = true;
        else record(u);
        return svc.Asks(u, user);
    });
    return dto is null ? Results.NotFound()
        : refused ? Results.Conflict(new { message = "This account hasn't agreed to keep these answers." })
        : Results.Ok(dto);
}

// ---------- GLP-1 mode: off until someone turns it on, and turning it off erases it ----------
me.MapPut("/glp", async (GlpStageRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    if (!Enum.IsDefined(r.Stage)) return Invalid("stage", "Pick one of the stages.");
    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        u.Glp = u.Glp?.MoveTo(r.Stage, svc.Now, u.RuleStats) ?? GlpMode.Start(r.Stage, svc.Now, u.RuleStats);
        return svc.Asks(u, user);
    });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

me.MapDelete("/glp", async (ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    var dto = await store.UpdateAsync(UserId(user), u => { u.Glp = null; u.MealsSent.Clear(); return svc.Asks(u, user); });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

me.MapPut("/glp/meals", (MealHoursRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    r.Hours is null || r.Hours.Any(h => h is < 0 or > 23) || r.Hours.Distinct().Count() > GlpMode.MostMeals
        ? Task.FromResult(Invalid("hours", $"Pick up to {GlpMode.MostMeals} hours, each 0–23."))
        : ChangeGlpAsync(user, store, svc, g => g with { MealHours = [.. r.Hours.Distinct().Order()] }));

me.MapPost("/glp/comfort", (ComfortRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    Enum.IsDefined(r.Answer)
        ? ChangeGlpAsync(user, store, svc, g => g.Add(r.Answer, svc.Now))
        : Task.FromResult(Invalid("answer", "Pick one of the answers.")));

// "Has anything changed with your medicine?" No.
me.MapPost("/glp/same", (ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    ChangeGlpAsync(user, store, svc, g => g with { AskedAt = svc.Now }));

static async Task<IResult> ChangeGlpAsync(ClaimsPrincipal user, IUserStore store, ForecastService svc, Func<GlpMode, GlpMode> change)
{
    var off = false;
    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        if (u.Glp is { } g) u.Glp = change(g);
        else off = true;
        return svc.Asks(u, user);
    });
    return dto is null ? Results.NotFound()
        : off ? Results.Conflict(new { message = "The GLP-1 mode is off." })
        : Results.Ok(dto);
}

// ---------- Daily context (Layer 2): sleep tap / HealthKit / Health Connect / calendar ----------
me.MapPut("/context/{date}", async (DateOnly date, ContextRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        var cur = u.ContextFor(date) ?? new DailyContext(date);
        u.Contexts[UserState.Key(date)] = cur with
        {
            Sleep = r.Sleep ?? cur.Sleep,
            BackToBackMeetings = r.BackToBackMeetings ?? cur.BackToBackMeetings,
            Activity = r.Activity ?? cur.Activity
        };
        return svc.Dto(u, date);
    });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

// ---------- The evening checkout: one broad answer in place of one after every window ----------
me.MapPost("/checkout", async (CheckoutRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    if (r.Parts?.Any(p => !Enum.IsDefined(p)) == true) return Invalid("parts", "Pick from the listed times of day.");
    IResult? problem = null;
    var dto = await store.UpdateAsync(UserId(user), u =>
    {
        var today = svc.Today(u.Profile);
        if (r.Date > today || r.Date < today.AddDays(-1)) { problem = Invalid("date", "That day has passed."); return null; }
        if (u.Checkouts.Add(UserState.Key(r.Date)) && !r.Passed) // a double tap keeps the first answer
        {
            var forecast = svc.ForecastFor(u, r.Date);
            string Rated(int start) => $"{UserState.Key(r.Date)}@{start}";
            var rated = forecast.Zones.Select(z => z.StartHour).Where(h => u.FeedbackGiven.Contains(Rated(h))).ToHashSet();
            var result = Checkout.Apply(u.Profile, forecast, r.Parts ?? [], rated, svc.LocalNow(u.Profile).DateTime, u.RuleStats);
            u.RuleStats = new Dictionary<string, RuleStats>(result.RuleStats);
            u.CheckIns.AddRange(result.NewCheckIns);
            u.FeedbackGiven.UnionWith(result.Answered.Select(Rated));
        }
        return svc.Dto(u, today);
    });
    return problem ?? (dto is null ? Results.NotFound() : Results.Ok(dto));
});

// ---------- The weekly look back, worked out on request and never stored ----------
me.MapGet("/week", async (ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    await store.GetAsync(UserId(user)) is { } u ? Results.Ok(svc.Week(u)) : Results.NotFound());

// Takes on the last slide's idea, or lets it go. The server works out which idea that is, so nothing about it comes from the app.
me.MapPut("/week/experiment", async (TryRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    var dto = await store.UpdateAsync(UserId(user), u => { svc.Try(u, r.Try); return svc.Week(u); });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

// ---------- Vesta, for people with Premium. Nothing said to her is stored ----------
me.MapGet("/vesta", async (ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    await store.GetAsync(UserId(user)) is not { } u ? Results.NotFound()
    : svc.HasPremium(u, user) ? Results.Ok(VestaChats.For(svc.VestaNow(u)))
    : Results.StatusCode(StatusCodes.Status403Forbidden));

me.MapPost("/vesta/typed", async (VestaTypedRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    await store.GetAsync(UserId(user)) is not { } u ? Results.NotFound()
    : !svc.HasPremium(u, user) ? Results.StatusCode(StatusCodes.Status403Forbidden)
    : !Enum.IsDefined(r.Time) || string.IsNullOrWhiteSpace(r.Text) || r.Text.Length > VestaReply.Longest ? Invalid("text", "Type a few words.")
    : Results.Ok(VestaFoods.Answer(r.Text, svc.VestaNow(u, r.Time))));

// ---------- How Salus looks, for people with Premium ----------
me.MapPut("/look", async (LookRequest r, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
{
    if (!Enum.IsDefined(r.Look)) return Invalid("look", "Pick one of the looks.");
    if (await store.GetAsync(UserId(user)) is not { } now) return Results.NotFound();
    if (!svc.HasPremium(now, user)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    var dto = await store.UpdateAsync(UserId(user), u => { u.Look = r.Look; return svc.Asks(u, user); });
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});

// ---------- Nudges for the device to schedule as local notifications ----------
me.MapGet("/nudges", async (int? days, ClaimsPrincipal user, IUserStore store, ForecastService svc) =>
    await store.GetAsync(UserId(user)) is { } u
        ? Results.Ok(svc.UpcomingNudges(u, days ?? 2).Select(Map.Nudge))
        : Results.NotFound());

// ---------- Web notifications ----------
// The public half of the key browsers need to subscribe; safe to share.
api.MapGet("/push/public-key", async (VapidKeyStore keys) => Results.Ok(new PushPublicKeyResponse((await keys.GetAsync()).Public)));

me.MapPost("/push/subscriptions", async (PushSubscriptionRequest r, ClaimsPrincipal user, AppDbContext db) =>
{
    if (!Uri.TryCreate(r.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
        || string.IsNullOrWhiteSpace(r.Keys?.P256dh) || string.IsNullOrWhiteSpace(r.Keys?.Auth))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["endpoint"] = ["That isn't a valid push subscription."] });

    var id = UserId(user);
    var row = await db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == r.Endpoint);
    if (row is null)
        db.PushSubscriptions.Add(new PushSubscriptionRow { UserId = id, Endpoint = r.Endpoint, P256dh = r.Keys.P256dh, Auth = r.Keys.Auth, CreatedUtc = DateTime.UtcNow });
    else
    {
        // The same browser, now signed in as this person: it gets their nudges, not the last account's.
        row.UserId = id;
        row.P256dh = r.Keys.P256dh;
        row.Auth = r.Keys.Auth;
        row.CreatedUtc = DateTime.UtcNow;
    }
    await db.SaveChangesAsync();

    // Keep each person's 10 most recent devices.
    var stale = await db.PushSubscriptions.Where(s => s.UserId == id).OrderByDescending(s => s.CreatedUtc).Skip(10).Select(s => s.Id).ToListAsync();
    if (stale.Count > 0) await db.PushSubscriptions.Where(s => stale.Contains(s.Id)).ExecuteDeleteAsync();
    return Results.NoContent();
});

me.MapPost("/push/unsubscribe", async (PushUnsubscribeRequest r, ClaimsPrincipal user, AppDbContext db) =>
{
    var id = UserId(user);
    await db.PushSubscriptions.Where(s => s.UserId == id && s.Endpoint == r.Endpoint).ExecuteDeleteAsync();
    return Results.NoContent();
});

me.MapPost("/push/test", async (ClaimsPrincipal user, AppDbContext db, IPushSender sender) =>
{
    var id = UserId(user);
    var sent = 0;
    foreach (var s in await db.PushSubscriptions.Where(s => s.UserId == id).ToListAsync())
        if (await sender.SendAsync(s, new PushMessage("Notifications are on",
                "Salus will give you a heads-up 30 minutes before each craving window.", "/today", "salus-test")) == PushResult.Sent)
            sent++;
    return Results.Ok(new PushTestResponse(sent));
});

// Unknown API paths are a plain 404; every other path belongs to the web app's client-side router.
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
