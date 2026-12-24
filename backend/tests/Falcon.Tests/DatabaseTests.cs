using Falcon.Data;
using Npgsql;

namespace Falcon.Tests;

public sealed class DatabaseTests(MigratedDatabase database) : IClassFixture<MigratedDatabase>
{
    private Task<T> AsOwner<T>(string sql) =>
        database.QueryAsync<T>(database.Settings.OwnerConnectionString, sql);

    [Fact]
    public async Task Migrating_twice_is_harmless()
    {
        await DatabaseSetup.MigrateAsync(database.Settings);

        Assert.Equal(1L, await AsOwner<long>("SELECT count(*) FROM ef.migrations_history"));
    }

    [Fact]
    public async Task Every_table_has_row_level_security()
    {
        var unprotected = await AsOwner<long>(
            "SELECT count(*) FROM pg_class WHERE relnamespace = 'public'::regnamespace " +
            "AND relkind = 'r' AND NOT relrowsecurity");

        Assert.Equal(0L, unprotected);
    }

    [Fact]
    public async Task App_role_cannot_bypass_row_level_security()
    {
        Assert.False(await AsOwner<bool>(
            "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = 'falcon_app'"));
        Assert.Equal(0L, await AsOwner<long>("SELECT count(*) FROM pg_tables WHERE tableowner = 'falcon_app'"));
    }

    [Fact]
    public async Task App_role_cannot_read_the_migration_history()
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => database.QueryAsync<long>(
            database.Settings.AppConnectionString, "SELECT count(*) FROM ef.migrations_history"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public void Initial_migration_matches_the_contract_schema()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root.FullName, "contracts"))) root = root.Parent!;
        static string Read(params string[] path) => File.ReadAllText(Path.Combine(path)).ReplaceLineEndings("\n");

        Assert.Equal(
            Read(root.FullName, "contracts", "schema.sql"),
            Read(root.FullName, "backend", "src", "Falcon.Data", "Migrations", "0001_initial.sql"));
    }
}
