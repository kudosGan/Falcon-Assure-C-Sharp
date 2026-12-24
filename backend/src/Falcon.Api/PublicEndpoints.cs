using System.Text.Json.Serialization;
using Falcon.Data;
using Npgsql;

namespace Falcon.Api;

/// <summary>The endpoints that need no sign-in. Field names follow the contract (snake_case).</summary>
public static class PublicEndpoints
{
    public sealed record Health(
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("database")] string Database);

    public sealed record PublicConfig(
        [property: JsonPropertyName("product_name")] string ProductName,
        [property: JsonPropertyName("academy_url")] string AcademyUrl,
        [property: JsonPropertyName("deployment_mode")] string DeploymentMode,
        [property: JsonPropertyName("demo_mode")] bool DemoMode,
        [property: JsonPropertyName("signup_open")] bool SignupOpen);

    public static void MapPublicEndpoints(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api").WithTags("public");

        // Liveness plus a real database round trip.
        api.MapGet("/health", async (NpgsqlDataSource database, ILogger<Health> log, CancellationToken cancel) =>
        {
            try
            {
                await using var command = database.CreateCommand("SELECT 1");
                await command.ExecuteScalarAsync(cancel);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                log.LogWarning(error, "Health check could not reach the database");
                return Results.Json(new Health("degraded", "unreachable"), statusCode: 503);
            }
            return Results.Ok(new Health("ok", "ok"));
        });

        api.MapGet("/config", async (AppSettings settings, NpgsqlDataSource database, CancellationToken cancel) =>
        {
            // A SECURITY DEFINER function: row-level security hides organizations from an anonymous caller.
            await using var command = database.CreateCommand("SELECT org_count()");
            var organizations = (long)(await command.ExecuteScalarAsync(cancel))!;
            return new PublicConfig(settings.ProductName, settings.AcademyUrl, settings.DeploymentMode,
                settings.DemoMode, settings.DeploymentMode == "multi" || organizations == 0);
        });
    }
}
