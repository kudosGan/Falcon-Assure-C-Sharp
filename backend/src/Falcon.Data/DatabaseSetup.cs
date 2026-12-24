using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Falcon.Data;

/// <summary>Creates the application role and applies migrations. Runs as the owner account.</summary>
public static class DatabaseSetup
{
    public static async Task MigrateAsync(AppSettings settings, CancellationToken cancel = default)
    {
        if (settings.AppDbPassword.Length == 0 || settings.OwnerDbPassword.Length == 0)
            throw new InvalidOperationException("Set OWNER_DB_PASSWORD and APP_DB_PASSWORD (see .env.example).");

        await EnsureAppRoleAsync(settings, cancel);
        await using var db = new FalconDbContext(FalconDbContext.Options(settings.OwnerConnectionString));
        await db.Database.MigrateAsync(cancel);
    }

    /// <summary>
    /// The app role is not a superuser, cannot bypass row-level security and owns no tables.
    /// </summary>
    private static async Task EnsureAppRoleAsync(AppSettings settings, CancellationToken cancel)
    {
        // Roles belong to the server, and on a first run the application database does not exist yet.
        var server = new NpgsqlConnectionStringBuilder(settings.OwnerConnectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(server.ConnectionString);
        await connection.OpenAsync(cancel);
        await using var transaction = await connection.BeginTransactionAsync(cancel);

        // DDL takes no parameters, so the password goes through a transaction-local setting
        // and is quoted by PostgreSQL's format(%L).
        await using (var pass = new NpgsqlCommand("SELECT set_config('falcon.app_password', $1, true)", connection))
        {
            pass.Parameters.AddWithValue(settings.AppDbPassword);
            await pass.ExecuteNonQueryAsync(cancel);
        }
        const string sql = """
            DO $$
            DECLARE verb text := CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'falcon_app')
                                      THEN 'ALTER' ELSE 'CREATE' END;
            BEGIN
              EXECUTE format('%s ROLE falcon_app LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD %L',
                             verb, current_setting('falcon.app_password'));
            END $$
            """;
        await using (var role = new NpgsqlCommand(sql, connection))
            await role.ExecuteNonQueryAsync(cancel);

        await transaction.CommitAsync(cancel);
    }
}
