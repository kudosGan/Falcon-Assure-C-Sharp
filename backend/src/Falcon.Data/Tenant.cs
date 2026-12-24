using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Falcon.Data;

/// <summary>
/// One unit of work: a context inside a transaction that tells PostgreSQL which organization
/// and user it is for. The row-level security policies read those settings. They are
/// transaction-local, so a pooled connection never carries one tenant into the next request.
/// Nothing is kept unless <see cref="CommitAsync"/> is called.
/// </summary>
public sealed class Tenant : IAsyncDisposable
{
    private readonly IDbContextTransaction _transaction;

    public FalconDbContext Db { get; }

    private Tenant(FalconDbContext db, IDbContextTransaction transaction)
    {
        Db = db;
        _transaction = transaction;
    }

    public static async Task<Tenant> OpenAsync(DbContextOptions<FalconDbContext> options, int? orgId, int? userId = null)
    {
        var db = new FalconDbContext(options);
        var transaction = await db.Database.BeginTransactionAsync();
        await SetAsync(db, orgId, userId);
        return new Tenant(db, transaction);
    }

    public static Task SetAsync(FalconDbContext db, int? orgId, int? userId = null)
    {
        var org = orgId?.ToString() ?? "";
        var user = userId?.ToString() ?? "";
        return db.Database.ExecuteSqlAsync(
            $"SELECT set_config('app.org_id', {org}, true), set_config('app.user_id', {user}, true)");
    }

    public async Task CommitAsync()
    {
        await Db.SaveChangesAsync();
        await _transaction.CommitAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _transaction.DisposeAsync();
        await Db.DisposeAsync();
    }
}

/// <summary>Calls to the narrow SECURITY DEFINER functions, for use before a tenant is known.</summary>
public static class Lookups
{
    public sealed record Found(int UserId, int? OrgId);

    public static async Task<Found?> FindUserAsync(FalconDbContext db, string email) =>
        (await db.Database.SqlQuery<Found>(
            $"SELECT user_id AS \"UserId\", org_id AS \"OrgId\" FROM auth_find_user({email})").ToListAsync())
        .FirstOrDefault();

    public static async Task<Found?> FindSessionAsync(FalconDbContext db, string tokenHash) =>
        (await db.Database.SqlQuery<Found>(
            $"SELECT user_id AS \"UserId\", org_id AS \"OrgId\" FROM auth_find_session({tokenHash})").ToListAsync())
        .FirstOrDefault();

    public static async Task<long> OrgCountAsync(FalconDbContext db) =>
        (await db.Database.SqlQuery<long>($"SELECT org_count() AS \"Value\"").ToListAsync())[0];

    public static bool IsUniqueViolation(Exception error) => Postgres(error)?.SqlState == PostgresErrorCodes.UniqueViolation;

    /// <summary>Any broken constraint: unique, foreign key, check.</summary>
    public static bool IsConflict(Exception error) => Postgres(error)?.SqlState.StartsWith("23") == true;

    private static PostgresException? Postgres(Exception? error) =>
        error as PostgresException ?? (error?.InnerException is { } inner ? Postgres(inner) : null);
}
