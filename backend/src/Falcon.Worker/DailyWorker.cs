using Falcon.Data;
using StackExchange.Redis;

namespace Falcon.Worker;

/// <summary>
/// Runs the daily jobs once per day. With REDIS_URL set, a Redis key makes sure only one
/// worker runs the day's jobs.
/// </summary>
public sealed class DailyWorker(AppSettings settings, DailyJobs jobs, ILogger<DailyWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var redis = settings.RedisUrl.Length == 0
            ? null
            : await ConnectionMultiplexer.ConnectAsync(Parse(settings.RedisUrl));
        DateOnly? done = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var today = Compliance.Today;
                if (done != today)
                {
                    if (await ClaimAsync(redis, today))
                    {
                        log.LogInformation("Daily jobs: {Count} reminders", await jobs.RunAsync(today));
                    }
                    done = today;
                }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                log.LogError(error, "Daily jobs failed; retrying");
            }
            await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
        }
    }

    private static async Task<bool> ClaimAsync(IConnectionMultiplexer? redis, DateOnly day) =>
        redis is null || await redis.GetDatabase()
            .StringSetAsync($"falcon:daily:{day:yyyy-MM-dd}", "1", TimeSpan.FromDays(2), When.NotExists);

    /// <summary>Turns redis://host:port/db into client options.</summary>
    private static ConfigurationOptions Parse(string url)
    {
        var uri = new Uri(url);
        var options = new ConfigurationOptions { AbortOnConnectFail = false };
        options.EndPoints.Add(uri.Host, uri.Port > 0 ? uri.Port : 6379);
        if (int.TryParse(uri.AbsolutePath.Trim('/'), out var database))
        {
            options.DefaultDatabase = database;
        }
        return options;
    }
}
