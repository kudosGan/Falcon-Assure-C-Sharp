using Falcon.Api;
using Falcon.Data;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var settings = AppSettings.Load(builder.Environment.ContentRootPath);

// "dotnet Falcon.Api.dll migrate" prepares the database and exits.
if (args is ["migrate"])
{
    await DatabaseSetup.MigrateAsync(settings);
    Console.WriteLine("Database is up to date.");
    return;
}

// Container health probe (the runtime image has no curl).
if (args is ["healthcheck"])
{
    using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
    using var answer = await probe.GetAsync("http://localhost:8000/api/health");
    Environment.ExitCode = answer.IsSuccessStatusCode ? 0 : 1;
    return;
}

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(services =>
    NpgsqlDataSource.Create(services.GetRequiredService<AppSettings>().AppConnectionString));
builder.Services.AddOpenApi();
builder.Services.AddCors();

var app = builder.Build();

// Only needed when the web app calls the API on another address instead of its /api proxy.
app.UseCors(policy => policy
    .WithOrigins(app.Services.GetRequiredService<AppSettings>().AppOrigin)
    .AllowCredentials()
    .AllowAnyMethod()
    .WithHeaders("content-type", "x-csrf-token"));
app.UseSecurityHeaders();

app.MapOpenApi("/api/openapi.json");
app.MapPublicEndpoints();

app.Run();

public partial class Program;
