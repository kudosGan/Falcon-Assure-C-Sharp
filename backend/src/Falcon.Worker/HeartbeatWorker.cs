using Falcon.Data;
using StackExchange.Redis;

namespace Falcon.Worker;

/// <summary>
/// Phase 0: proves the worker reaches Redis by writing a short-lived key.
/// The daily jobs (snapshots and reminders) arrive with the features they serve.
/// </summary>
public sealed class HeartbeatWorker(AppSettings settings, ILogger<HeartbeatWorker> log) : BackgroundService
{
    public const string Key = "falcon:worker:heartbeat";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (settings.RedisUrl.Length == 0)
        {
            log.LogWarning("REDIS_URL is not set; the worker is idle.");
            return;
        }

        var options = Parse(settings.RedisUrl);
        await using var redis = await ConnectionMultiplexer.ConnectAsync(options);
        var connected = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await redis.GetDatabase().StringSetAsync(Key, DateTimeOffset.UtcNow.ToString("O"),
                    TimeSpan.FromMinutes(2));
                if (!connected) log.LogInformation("Worker connected to Redis.");
                connected = true;
            }
            catch (RedisException error)
            {
                log.LogWarning("Redis is unreachable, retrying: {Message}", error.Message);
                connected = false;
            }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    /// <summary>Turns redis://host:port/db into client options.</summary>
    private static ConfigurationOptions Parse(string url)
    {
        var uri = new Uri(url);
        var options = new ConfigurationOptions { AbortOnConnectFail = false };
        options.EndPoints.Add(uri.Host, uri.Port > 0 ? uri.Port : 6379);
        if (int.TryParse(uri.AbsolutePath.Trim('/'), out var database)) options.DefaultDatabase = database;
        return options;
    }
}
