using Falcon.Data;
using Npgsql;

namespace Falcon.Tests;

/// <summary>
/// A new, empty database, migrated once per test class and dropped afterwards.
/// Needs a running PostgreSQL with pgvector (see README); without one the tests fail, not skip.
/// </summary>
public sealed class MigratedDatabase : IAsyncLifetime
{
    private readonly string _name = $"falcon_test_{Guid.NewGuid():N}";
    private readonly AppSettings _base = AppSettings.Load(AppContext.BaseDirectory);

    public AppSettings Settings => With("DB_NAME", _name);

    /// <summary>The test settings with one value replaced.</summary>
    public AppSettings With(string name, string value) => new(key =>
        key == name ? value
        : key == "DB_NAME" ? _name
        : key == "DB_HOST" ? _base.DbHost
        : key == "DB_PORT" ? _base.DbPort.ToString()
        : key == "OWNER_DB_PASSWORD" ? _base.OwnerDbPassword
        : key == "APP_DB_PASSWORD" ? _base.AppDbPassword
        : null);

    public async Task InitializeAsync()
    {
        await Admin($"CREATE DATABASE {_name}");
        await DatabaseSetup.MigrateAsync(Settings);
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await Admin($"DROP DATABASE IF EXISTS {_name} WITH (FORCE)");
    }

    public async Task<T> QueryAsync<T>(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task Admin(string sql)
    {
        var builder = new NpgsqlConnectionStringBuilder(_base.OwnerConnectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
