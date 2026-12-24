using System.Net;
using System.Text.Json;
using Falcon.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Falcon.Tests;

public sealed class ApiTests(MigratedDatabase database) : IClassFixture<MigratedDatabase>
{
    private HttpClient Client(AppSettings settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            services.AddSingleton(settings);
            services.AddSingleton(NpgsqlDataSource.Create(settings.AppConnectionString));
        })).CreateClient();

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Health_reports_ok_when_the_database_answers()
    {
        var response = await Client(database.Settings).GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await Json(response);
        Assert.Equal("ok", body.GetProperty("status").GetString());
        Assert.Equal("ok", body.GetProperty("database").GetString());
    }

    [Fact]
    public async Task Health_reports_degraded_when_the_database_is_unreachable()
    {
        var response = await Client(database.With("DB_PORT", "1")).GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("degraded", (await Json(response)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Config_uses_the_contract_field_names()
    {
        var body = await Json(await Client(database.Settings).GetAsync("/api/config"));

        Assert.Equal("Falcon Assure", body.GetProperty("product_name").GetString());
        Assert.True(body.GetProperty("signup_open").GetBoolean());
        Assert.True(body.TryGetProperty("academy_url", out _));
        Assert.True(body.TryGetProperty("deployment_mode", out _));
        Assert.True(body.TryGetProperty("demo_mode", out _));
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await Client(database.Settings).GetAsync("/api/health");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("same-origin", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
    }
}
