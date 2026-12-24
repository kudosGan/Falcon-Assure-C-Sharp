using Microsoft.EntityFrameworkCore;

namespace Falcon.Data;

/// <summary>
/// Entities are mapped onto the contract's schema as each phase needs them.
/// Phase 0 only uses it to run migrations.
/// </summary>
public sealed class FalconDbContext(DbContextOptions<FalconDbContext> options) : DbContext(options)
{
    public static DbContextOptions<FalconDbContext> Options(string connectionString) =>
        new DbContextOptionsBuilder<FalconDbContext>()
            // Outside "public", so the app role gets no rights on the migration history.
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("migrations_history", "ef"))
            .Options;
}
