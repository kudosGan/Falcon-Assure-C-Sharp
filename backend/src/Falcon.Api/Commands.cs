using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

/// <summary>Maintenance commands: migrate, catalog, canada, seed [--reset], setup, healthcheck.</summary>
public static class Commands
{
    public static async Task<bool> TryRunAsync(string command, string[] rest, AppSettings settings)
    {
        switch (command)
        {
            case "migrate":
                await MigrateAsync(settings);
                return true;
            case "catalog":
                await CatalogAsync(settings);
                return true;
            case "canada":
                await CanadaAsync(settings);
                return true;
            case "seed":
                Console.WriteLine(await new Seed(settings).RunAsync(rest.Contains("--reset")));
                return true;
            case "setup": // what a fresh installation needs: schema, NIST catalogue, demo data in demo mode
                await MigrateAsync(settings);
                await CatalogAsync(settings);
                if (settings.DemoMode)
                {
                    Console.WriteLine(await new Seed(settings).RunAsync());
                }
                return true;
            case "healthcheck": // container health probe: the runtime image has no curl
                using (var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(8) })
                {
                    using var answer = await probe.GetAsync("http://localhost:8000/api/health");
                    Environment.ExitCode = answer.IsSuccessStatusCode ? 0 : 1;
                }
                return true;
            default:
                return false;
        }
    }

    private static async Task MigrateAsync(AppSettings settings)
    {
        await DatabaseSetup.MigrateAsync(settings);
        Console.WriteLine("Database is up to date.");
    }

    /// <summary>The shared catalogue is written by the owner account, in one transaction.</summary>
    private static async Task InOwnerTransactionAsync(AppSettings settings, Func<FalconDbContext, Task> work)
    {
        await using var db = new FalconDbContext(FalconDbContext.Options(settings.OwnerConnectionString));
        await using var transaction = await db.Database.BeginTransactionAsync();
        await work(db);
        await transaction.CommitAsync();
    }

    private static Task CatalogAsync(AppSettings settings) => InOwnerTransactionAsync(settings, async db =>
    {
        var catalog = new Catalog(settings);
        await Catalog.ImportCpcscAsync(db);
        var framework = await catalog.ImportNistAsync(db);
        Console.WriteLine(
            $"NIST SP 800-53: {await db.Controls.CountAsync(c => c.FrameworkId == framework)} controls and enhancements");
        foreach (var (name, count) in await catalog.ImportMoreNistAsync(db))
        {
            Console.WriteLine($"{name} imported: {count} entries");
        }
    });

    private static async Task CanadaAsync(AppSettings settings)
    {
        await InOwnerTransactionAsync(settings, async db =>
        {
            foreach (var (name, count) in await new Canada(settings).ImportAllAsync(db))
            {
                Console.WriteLine($"{name}: {(count > 0 ? $"{count} controls imported" : "already present")}");
            }
        });
        Console.WriteLine("Government of Canada text: non-commercial reproduction only, unless you have written permission.");
    }
}
