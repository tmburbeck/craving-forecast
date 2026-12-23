using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace CravingForecast.Api;

/// <summary>
/// ConnectionStrings:Salus picks the database: a Postgres address (postgresql://...) for the live server, whose own
/// disk is wiped on every restart, or a SQLite file for development and tests.
/// </summary>
public static class Database
{
    public static IServiceCollection AddSalusDatabase(this IServiceCollection services)
    {
        // Read when a context is first created (not at startup) so hosts and tests can point it elsewhere.
        services.AddDbContext<AppDbContext>((sp, o) => o.UseSqlite(ConnectionString(sp) ?? "Data Source=salus.db"));
        services.AddDbContext<PostgresDbContext>((sp, o) => UsePostgres(o, NpgsqlAddress(ConnectionString(sp)!)));
        // Everything asks for AppDbContext; this decides which one it gets. The last registration wins.
        services.AddScoped<AppDbContext>(sp => IsPostgres(ConnectionString(sp))
            ? sp.GetRequiredService<PostgresDbContext>()
            : new AppDbContext(sp.GetRequiredService<DbContextOptions<AppDbContext>>()));
        return services;
    }

    /// <summary>Creates or updates the tables.</summary>
    public static async Task PrepareAsync(AppDbContext db)
    {
        if (db is PostgresDbContext)
        {
            await db.Database.MigrateAsync();
            return;
        }
        // SQLite creates the file but not its folder.
        if (Path.GetDirectoryName(db.Database.GetDbConnection().DataSource) is { Length: > 0 } folder)
            Directory.CreateDirectory(folder);
        await db.Database.MigrateAsync();
    }

    public static void UsePostgres(DbContextOptionsBuilder o, string connection) =>
        o.UseNpgsql(connection, n => n.MigrationsHistoryTable("__EFMigrationsHistory", PostgresDbContext.Schema));

    public static bool IsPostgres(string? connection) =>
        connection is not null && (connection.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
                                   || connection.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase));

    /// <summary>Hosts hand out a postgresql:// address; Npgsql wants Host=...;Username=... instead.</summary>
    public static string NpgsqlAddress(string address)
    {
        var uri = new Uri(address.Trim());
        var user = uri.UserInfo.Split(':', 2);
        return new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Username = Uri.UnescapeDataString(user[0]),
            Password = user.Length > 1 ? Uri.UnescapeDataString(user[1]) : null,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/')) is { Length: > 0 } name ? name : "postgres",
            SslMode = uri.IsLoopback ? SslMode.Prefer : SslMode.Require,
            // Free database plans allow few connections, and an old and a new server overlap during a deploy.
            MaxPoolSize = 6
        }.ConnectionString;
    }

    private static string? ConnectionString(IServiceProvider sp) => sp.GetRequiredService<IConfiguration>().GetConnectionString("Salus");
}

/// <summary>
/// The same tables in Postgres, with their own migrations. They live in a schema of their own because Supabase
/// can publish the default one ("public") through its web API.
/// </summary>
public sealed class PostgresDbContext(DbContextOptions<PostgresDbContext> options) : AppDbContext(options)
{
    public const string Schema = "salus";

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        base.OnModelCreating(builder);
    }
}

/// <summary>Lets `dotnet ef migrations add NAME --context AppDbContext` build the context without starting the API.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=design-time.db").Options);
}

/// <summary>The same for `dotnet ef migrations add NAME --context PostgresDbContext -o Migrations/Postgres`.</summary>
public sealed class DesignTimePostgresDbContextFactory : IDesignTimeDbContextFactory<PostgresDbContext>
{
    public PostgresDbContext CreateDbContext(string[] args)
    {
        var o = new DbContextOptionsBuilder<PostgresDbContext>();
        Database.UsePostgres(o, "Host=localhost;Database=design-time");
        return new PostgresDbContext(o.Options);
    }
}
