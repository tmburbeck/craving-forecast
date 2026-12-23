using Microsoft.Data.Sqlite;
using Npgsql;

namespace CravingForecast.Tests;

/// <summary>
/// A throwaway database for one test: a SQLite file, or, when SALUS_TEST_POSTGRES holds a server's address
/// (postgresql://user:password@host:port), a new database on that server.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("SALUS_TEST_POSTGRES") is { Length: > 0 } s ? s.TrimEnd('/') : null;
    private readonly string _name = $"salus_test_{Guid.NewGuid():N}";
    private readonly string _file;

    public TestDatabase()
    {
        _file = Path.Combine(Path.GetTempPath(), $"{_name}.db");
        if (Server is not null) OnServer($"CREATE DATABASE {_name}");
    }

    /// <summary>What to set ConnectionStrings:Salus to.</summary>
    public string Address => Server is null ? $"Data Source={_file}" : $"{Server}/{_name}";

    public void Dispose()
    {
        if (Server is not null)
        {
            OnServer($"DROP DATABASE IF EXISTS {_name} WITH (FORCE)");
            return;
        }
        SqliteConnection.ClearAllPools();
        File.Delete(_file);
    }

    private static void OnServer(string sql)
    {
        using var connection = new NpgsqlConnection(Api.Database.NpgsqlAddress($"{Server}/postgres"));
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }
}
