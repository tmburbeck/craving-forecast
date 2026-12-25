using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using CravingForecast.Core;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CravingForecast.Api;

/// <summary>Everything the engine needs for one user.</summary>
public sealed class UserState
{
    public Guid Id { get; init; }
    public required OnboardingProfile Profile { get; set; }
    public List<CheckIn> CheckIns { get; set; } = [];

    /// <summary>Keyed by yyyy-MM-dd in the user's time zone.</summary>
    public Dictionary<string, DailyContext> Contexts { get; set; } = [];
    public Dictionary<string, RuleStats> RuleStats { get; set; } = [];

    /// <summary>"yyyy-MM-dd@startHour" for zones an evening checkout (or, before it, "Was this accurate?") already settled.</summary>
    public HashSet<string> FeedbackGiven { get; set; } = [];

    /// <summary>Send times (UTC, round-trip format) of nudges already pushed, so each goes out once.</summary>
    public HashSet<string> NudgesSent { get; set; } = [];

    /// <summary>The days (yyyy-MM-dd) whose evening checkout was answered or skipped, so it's asked once.</summary>
    public HashSet<string> Checkouts { get; set; } = [];

    /// <summary>Send times (UTC, round-trip format) of checkout notifications already pushed.</summary>
    public HashSet<string> CheckoutsSent { get; set; } = [];

    /// <summary>Null until someone has been asked. Nothing below is recorded without a yes, and a no erases it.</summary>
    public AnswerConsent? Consent { get; set; }
    public List<HungerAnswer> Hunger { get; set; } = [];
    public List<CravingLoop> Loops { get; set; } = [];
    public List<FullnessAnswer> Fullness { get; set; } = [];

    /// <summary>Keyed by yyyy-MM-dd, like Contexts. Answers to an evening question that isn't asked any more, kept until someone erases them.</summary>
    public Dictionary<string, NightAnswer> Nights { get; set; } = [];

    /// <summary>What someone chose to try after a weekly story: at most last week's, for its result, and the current one.</summary>
    public List<Experiment> Experiments { get; set; } = [];

    /// <summary>Null unless someone turned the GLP-1 mode on. Turning it off deletes it.</summary>
    public GlpMode? Glp { get; set; }

    /// <summary>Send times (UTC, round-trip format) of meal reminders already pushed.</summary>
    public HashSet<string> MealsSent { get; set; } = [];

    /// <summary>Null for a free account. Ask <see cref="Api.Premium"/>, which also knows the testers.</summary>
    public PremiumAccess? Premium { get; set; }

    /// <summary>What someone with Premium picked. Without Premium it waits here unused.</summary>
    public SalusLook Look { get; set; }

    public NotificationChoices Notifications { get; set; } = new();

    /// <summary>When someone last changed the hours they sleep (see <see cref="Moved.Fitting"/>).</summary>
    public DateTimeOffset? HoursChangedAt { get; set; }

    /// <summary>Changes the quiz answers. What Salus has learned stays, except what it learned about hours that are different now.</summary>
    public void ChangeProfile(OnboardingProfile next, DateTimeOffset at)
    {
        if (next.TimeZoneId != Profile.TimeZoneId) CheckIns = Moved.Freeze(CheckIns, Profile.TimeZone);
        if ((next.WakeHour, next.BedHour) != (Profile.WakeHour, Profile.BedHour)) HoursChangedAt = at;
        var moved = Moved.Rules(Profile, next);
        RuleStats = RuleStats.Where(r => !moved.Contains(r.Key)).ToDictionary();
        Glp = Glp?.Forget(moved);
        Profile = next;
    }

    public void SetConsent(bool keep, DateTimeOffset at)
    {
        Consent = new AnswerConsent(keep, at, AnswerConsent.Latest);
        if (keep) return;
        Hunger.Clear();
        Loops.Clear();
        Fullness.Clear();
        Nights.Clear();
        Experiments.Clear(); // one can be about a feeling
        CheckIns = [.. CheckIns.Select(c => c with { Mood = null, Cues = c.Cues is { } cues ? [.. cues.Where(x => !Core.Cues.NeedsPermission(x))] : null })];
    }

    public DailyContext? ContextFor(DateOnly date) => Contexts.GetValueOrDefault(Key(date));
    public static string Key(DateOnly d) => d.ToString("yyyy-MM-dd");
}

public interface IUserStore
{
    Task<UserState?> GetAsync(Guid id);
    Task CreateAsync(UserState state);

    /// <summary>Read-modify-write under a lock so concurrent check-ins aren't lost.</summary>
    Task<T?> UpdateAsync<T>(Guid id, Func<UserState, T> mutate);
}

/// <summary>A signed-in person. The id is also the key of their forecast state.</summary>
public sealed class AppUser : IdentityUser<Guid>;

/// <summary>One row per user holding their engine state as JSON, deleted with the account.</summary>
public sealed class StoredState
{
    public Guid UserId { get; set; }
    public string Json { get; set; } = "";
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>One browser or device that has said yes to notifications.</summary>
public sealed class PushSubscriptionRow
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public string Endpoint { get; set; } = "";
    public string P256dh { get; set; } = "";
    public string Auth { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
}

/// <summary>Small values the server makes once and keeps, such as the keys that sign notifications.</summary>
public sealed class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>Accounts (Identity), forecast state and the data-protection keys that sign sign-in tokens.</summary>
public class AppDbContext(DbContextOptions options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    public DbSet<StoredState> States => Set<StoredState>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<PushSubscriptionRow> PushSubscriptions => Set<PushSubscriptionRow>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<StoredState>(e =>
        {
            e.HasKey(s => s.UserId);
            e.HasOne<AppUser>().WithOne().HasForeignKey<StoredState>(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<PushSubscriptionRow>(e =>
        {
            e.HasIndex(s => s.Endpoint).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<AppSetting>().HasKey(s => s.Key);
    }
}

/// <summary>
/// Stores each user's engine state as a JSON document in the database. Writes are serialized per user: in-process,
/// and on Postgres by locking the row too, since an old and a new server overlap briefly during a deploy.
/// </summary>
public sealed class DbUserStore(AppDbContext db) : IUserStore
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Locks = new();

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static SemaphoreSlim LockFor(Guid id) => Locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));

    public async Task<UserState?> GetAsync(Guid id)
    {
        var row = await db.States.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == id);
        return row is null ? null : JsonSerializer.Deserialize<UserState>(row.Json, Json);
    }

    public async Task CreateAsync(UserState state)
    {
        db.States.Add(new StoredState { UserId = state.Id, Json = JsonSerializer.Serialize(state, Json), UpdatedUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }

    public async Task<T?> UpdateAsync<T>(Guid id, Func<UserState, T> mutate)
    {
        var gate = LockFor(id);
        await gate.WaitAsync();
        try
        {
            var postgres = db is PostgresDbContext;
            await using var transaction = postgres ? await db.Database.BeginTransactionAsync() : null;
            var rows = postgres
                ? db.States.FromSql($"""SELECT * FROM salus."States" WHERE "UserId" = {id} FOR UPDATE""")
                : db.States.Where(s => s.UserId == id);
            var row = (await rows.ToListAsync()).SingleOrDefault();
            if (row is null) return default;
            var state = JsonSerializer.Deserialize<UserState>(row.Json, Json)!;
            var result = mutate(state);
            row.Json = JsonSerializer.Serialize(state, Json);
            row.UpdatedUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
            if (transaction is not null) await transaction.CommitAsync();
            return result;
        }
        finally { gate.Release(); }
    }
}
