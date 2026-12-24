using System.Net;
using System.Text.Json;
using Falcon.Api;
using Falcon.Data;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var settings = AppSettings.Load(builder.Environment.ContentRootPath);

// "dotnet Falcon.Api.dll <command>" runs one maintenance task and exits.
if (args is [var command, ..] && await Commands.TryRunAsync(command, args[1..], settings))
{
    return;
}

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(services =>
    NpgsqlDataSource.Create(services.GetRequiredService<AppSettings>().AppConnectionString));
builder.Services.AddSingleton(services => FalconDbContext.Options(services.GetRequiredService<NpgsqlDataSource>()));
builder.Services.AddSingleton<Mail>();
builder.Services.AddSingleton<Storage>();
builder.Services.AddSingleton<EvidenceFiles>();
builder.Services.AddSingleton<AiProviders>();
builder.Services.AddSingleton(new RateLimiter(limit: 20, seconds: 60));
builder.Services.AddSingleton<IPasswordHasher<User>, Argon2PasswordHasher>();
builder.Services.AddSingleton<UserManagers>();
builder.Services.AddScoped<Ctx>();
builder.Services.AddOpenApi();
builder.Services.AddCors();
builder.Services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    json.SerializerOptions.DictionaryKeyPolicy = null;
});
// A badly formed parameter is reported like any other validation problem.
builder.Services.Configure<RouteHandlerOptions>(routes => routes.ThrowOnBadRequest = true);
// The web container's proxy passes the caller's address on; trust it only from private networks.
builder.Services.Configure<ForwardedHeadersOptions>(forwarded =>
{
    forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    foreach (var network in new[] { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16" })
    {
        forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

var app = builder.Build();

app.UseForwardedHeaders();
// Only needed when the web app calls the API on another address instead of its /api proxy.
app.UseCors(policy => policy
    .WithOrigins(app.Services.GetRequiredService<AppSettings>().AppOrigin)
    .AllowCredentials()
    .AllowAnyMethod()
    .WithHeaders("content-type", "x-csrf-token"));
app.UseSecurityHeaders();
app.UseApiErrors();

app.MapOpenApi("/api/openapi.json");
app.MapPublicEndpoints();
app.MapAccounts();
app.MapFrameworks();
app.MapSystems();
app.MapWork();
app.MapReports();
app.MapAssistant();
app.MapBilling();

app.Run();

public partial class Program;
