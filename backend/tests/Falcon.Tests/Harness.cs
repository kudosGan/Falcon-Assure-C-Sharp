using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Falcon.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Falcon.Tests;

/// <summary>
/// The API in memory, on one freshly migrated throwaway database for the whole collection,
/// with a small invented framework so tests do not depend on a download.
/// </summary>
public sealed class Server : IAsyncLifetime
{
    public const string Password = "Test-Password-123!";

    private readonly MigratedDatabase _database = new();
    private readonly string _uploads = Directory.CreateTempSubdirectory("falcon-test-").FullName;
    private WebApplicationFactory<Program> _factory = null!;

    public AppSettings Settings { get; private set; } = null!;
    public IServiceProvider Services => _factory.Services;

    public async Task InitializeAsync()
    {
        await _database.InitializeAsync();
        var overrides = new Dictionary<string, string>
        {
            ["DEMO_MODE"] = "true",
            ["DEPLOYMENT_MODE"] = "multi",
            ["UPLOAD_DIR"] = _uploads,
            ["STRIPE_WEBHOOK_SECRET"] = "whsec_test",
        };
        var db = _database.Settings;
        Settings = new AppSettings(key => overrides.GetValueOrDefault(key) ?? key switch
        {
            "DB_HOST" => db.DbHost,
            "DB_PORT" => db.DbPort.ToString(),
            "DB_NAME" => db.DbName,
            "OWNER_DB_PASSWORD" => db.OwnerDbPassword,
            "APP_DB_PASSWORD" => db.AppDbPassword,
            _ => null,
        });

        await using (var owner = new FalconDbContext(FalconDbContext.Options(Settings.OwnerConnectionString)))
        {
            var controls = Enumerable.Range(1, 4).Select(i =>
                new SourceControl($"TC-{i}", "", $"Test control {i}", $"Do thing {i}.", "", null, false)).ToList();
            var framework = new Framework { Key = "test", Name = "Test Framework", Version = "1" };
            var pks = await Catalog.InsertFrameworkAsync(owner, framework, controls);
            await Catalog.AddBaselineAsync(owner, framework.Id, "All", pks.Values);
            await Catalog.ImportCpcscAsync(owner);
        }

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            services.AddSingleton(Settings);
            services.AddSingleton(NpgsqlDataSource.Create(Settings.AppConnectionString));
            // Many organizations sign up from one address here; the limiter has its own test.
            services.AddSingleton(new RateLimiter(limit: 100_000, seconds: 60));
        }));
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _database.DisposeAsync();
        Directory.Delete(_uploads, true);
    }

    public Api NewClient() => new(_factory.CreateClient());

    public async Task<Org> NewOrgAsync() => await Org.CreateAsync(this);
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<Server>;

/// <summary>A client that sends the CSRF header like the web app does.</summary>
public sealed class Api(HttpClient http)
{
    public HttpClient Http => http;
    public int UserId { get; set; }
    public string Email { get; set; } = "";

    public async Task<Api> AuthorizeAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        http.DefaultRequestHeaders.Remove("x-csrf-token");
        http.DefaultRequestHeaders.Add("x-csrf-token", JsonNode.Parse(text)!["csrf_token"]!.GetValue<string>());
        return this;
    }

    public Task<HttpResponseMessage> SendAsync(string method, string path, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null)
        {
            request.Content = body as HttpContent ?? JsonContent.Create(body);
        }
        return http.SendAsync(request);
    }

    public async Task<HttpStatusCode> StatusAsync(string method, string path, object? body = null) =>
        (await SendAsync(method, path, body)).StatusCode;

    /// <summary>Asserts success and returns the JSON answer (null for empty answers).</summary>
    public async Task<JsonNode> OkAsync(string method, string path, object? body = null)
    {
        var response = await SendAsync(method, path, body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{method} {path}: {(int)response.StatusCode} {text}");
        return text.Length == 0 ? null! : JsonNode.Parse(text)!;
    }

    public Task<JsonNode> GetAsync(string path) => OkAsync("GET", path);

    public async Task<string> TextAsync(string path) => await (await SendAsync("GET", path)).Content.ReadAsStringAsync();

    public async Task<byte[]> BytesAsync(string path)
    {
        var response = await SendAsync("GET", path);
        Assert.True(response.IsSuccessStatusCode, $"GET {path}: {(int)response.StatusCode}");
        return await response.Content.ReadAsByteArrayAsync();
    }

    public static MultipartFormDataContent Form(string filename, byte[] data, params (string, object)[] fields)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(data), "file", filename } };
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value.ToString()!), name);
        }
        return form;
    }

    public static MultipartFormDataContent Form(string filename, string text, params (string, object)[] fields) =>
        Form(filename, Encoding.UTF8.GetBytes(text), fields);

    public Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        SendAsync("POST", "/api/auth/login", new { email, password });
}

/// <summary>A freshly signed-up organization and its administrator.</summary>
public sealed class Org
{
    private Server _server = null!;

    public Api Admin { get; private set; } = null!;
    public string Email { get; private set; } = "";
    public int Id { get; private set; }
    public int AdminId { get; private set; }
    public int FrameworkId { get; private set; }
    public int BaselineId { get; private set; }
    public Dictionary<string, int> Roles { get; } = [];

    public static async Task<Org> CreateAsync(Server server)
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var org = new Org { _server = server, Admin = server.NewClient(), Email = $"admin-{tag}@example.com" };
        await org.Admin.AuthorizeAsync(await org.Admin.SendAsync("POST", "/api/auth/signup", new
        {
            organization = $"Org {tag}", name = "Admin", email = org.Email, password = Server.Password,
        }));
        var me = await org.Admin.GetAsync("/api/me");
        org.AdminId = (int)me["id"]!;
        org.Id = (int)me["organization"]!["id"]!;
        foreach (var role in (await org.Admin.GetAsync("/api/roles")).AsArray())
        {
            org.Roles[(string)role!["name"]!] = (int)role["id"]!;
        }
        var framework = (await org.Admin.GetAsync("/api/frameworks")).AsArray().First(f => (string)f!["key"]! == "test")!;
        org.FrameworkId = (int)framework["id"]!;
        org.BaselineId = (int)framework["baselines"]![0]!["id"]!;
        return org;
    }

    /// <summary>A new signed-in member with the given role.</summary>
    public async Task<Api> UserAsync(string role, params string[] attributes)
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var record = await Admin.OkAsync("POST", "/api/users",
            new { name = role, email, role_id = Roles[role], password = Server.Password, attributes });
        var client = _server.NewClient();
        await client.AuthorizeAsync(await client.LoginAsync(email, Server.Password));
        (client.UserId, client.Email) = ((int)record["id"]!, email);
        return client;
    }

    public async Task<int> SystemAsync(string name = "System", bool isCommonService = false, string scope = "Everything",
        string[]? attributes = null) =>
        (int)(await Admin.OkAsync("POST", "/api/systems", new
        {
            name, framework_id = FrameworkId, baseline_id = BaselineId, owner_id = AdminId, scope,
            is_common_service = isCommonService, attributes = attributes ?? [],
        }))["id"]!;

    public async Task<List<JsonNode>> AssessmentsAsync(int systemId) =>
        [.. (await Admin.GetAsync($"/api/systems/{systemId}/assessments")).AsArray().Select(a => a!)];

    public async Task<int> FirstAssessmentAsync(int systemId) => (int)(await AssessmentsAsync(systemId))[0]["id"]!;
}
