using System.Net;
using System.Text.RegularExpressions;
using Falcon.Data;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Falcon.Tests;

/// <summary>Sign-in, MFA, CSRF, lockout, roles, attributes and uploads.</summary>
[Collection("api")]
public sealed class SecurityTests(Server server)
{
    private static string Code(string secret) => Security.TotpCode(secret, DateTimeOffset.UtcNow);

    private static async Task<string> EnrolAsync(Api client)
    {
        var secret = (string)(await client.OkAsync("POST", "/api/auth/mfa/setup"))["secret"]!;
        await client.OkAsync("POST", "/api/auth/mfa/enable", new { code = Code(secret) });
        return secret;
    }

    private static List<string> Actions(System.Text.Json.Nodes.JsonNode audit) =>
        [.. audit.AsArray().Select(a => (string)a!["action"]!)];

    [Fact]
    public async Task The_session_cookie_is_httponly_and_csrf_is_required()
    {
        var org = await server.NewOrgAsync();
        var client = server.NewClient();
        var response = await client.LoginAsync(org.Email, Server.Password);
        var cookie = response.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.Equal(HttpStatusCode.Forbidden, await client.StatusAsync("POST", "/api/plans", new { name = "x" }));
    }

    [Fact]
    public async Task Five_failures_lock_the_account()
    {
        var org = await server.NewOrgAsync();
        var client = server.NewClient();
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync(org.Email, "wrong")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Locked, (await client.LoginAsync(org.Email, Server.Password)).StatusCode);
        var actions = Actions(await org.Admin.GetAsync("/api/audit"));
        Assert.Contains("auth.locked", actions);
        Assert.Contains("auth.failed", actions);
    }

    [Fact]
    public async Task Mfa_is_enforced_after_enrolment()
    {
        var org = await server.NewOrgAsync();
        var secret = await EnrolAsync(org.Admin);
        var client = server.NewClient();
        var login = await client.LoginAsync(org.Email, Server.Password);
        Assert.Contains("\"mfa_required\":true", await login.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, await client.StatusAsync("GET", "/api/systems"));
        var wrong = Code(secret) == "000000" ? "111111" : "000000";
        Assert.Equal(HttpStatusCode.Unauthorized,
            await client.StatusAsync("POST", "/api/auth/mfa/verify", new { code = wrong }));
        Assert.Equal(HttpStatusCode.OK,
            await client.StatusAsync("POST", "/api/auth/mfa/verify", new { code = Code(secret) }));
        Assert.Equal(HttpStatusCode.OK, await client.StatusAsync("GET", "/api/systems"));
    }

    [Fact]
    public async Task Wrong_mfa_codes_lock_the_account()
    {
        var org = await server.NewOrgAsync();
        var secret = await EnrolAsync(org.Admin);
        var client = server.NewClient();
        await client.LoginAsync(org.Email, Server.Password);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                await client.StatusAsync("POST", "/api/auth/mfa/verify", new { code = "not-a-code" }));
        }
        Assert.Equal(HttpStatusCode.Unauthorized,
            await client.StatusAsync("POST", "/api/auth/mfa/verify", new { code = Code(secret) }));
        Assert.Equal(HttpStatusCode.Locked, (await client.LoginAsync(org.Email, Server.Password)).StatusCode);
    }

    [Fact]
    public async Task A_role_that_requires_mfa_blocks_until_enrolled()
    {
        var org = await server.NewOrgAsync();
        var auditor = await org.UserAsync("Auditor");
        await org.Admin.OkAsync("PUT", $"/api/roles/{org.Roles["Auditor"]}",
            new { name = "Auditor", permissions = new Dictionary<string, string[]>(), requires_mfa = true });
        Assert.Equal(HttpStatusCode.Forbidden, await auditor.StatusAsync("GET", "/api/systems"));
        Assert.True((bool)(await auditor.GetAsync("/api/me"))["mfa_setup_required"]!);
    }

    [Fact]
    public async Task Auditors_are_read_only_and_denials_are_audited()
    {
        var org = await server.NewOrgAsync();
        var system = await org.SystemAsync();
        var auditor = await org.UserAsync("Auditor");
        Assert.Equal(HttpStatusCode.OK, await auditor.StatusAsync("GET", $"/api/systems/{system}"));
        Assert.Equal(HttpStatusCode.Forbidden, await auditor.StatusAsync("DELETE", $"/api/systems/{system}"));
        Assert.Equal(HttpStatusCode.Forbidden, await auditor.StatusAsync("POST", "/api/risks",
            new { title = "x", likelihood = 1, impact = 1, residual_likelihood = 1, residual_impact = 1 }));
        Assert.Contains("access.denied", Actions(await org.Admin.GetAsync("/api/audit")));
    }

    [Fact]
    public async Task Attributes_limit_which_systems_a_user_sees()
    {
        var org = await server.NewOrgAsync();
        var secret = await org.SystemAsync("Classified", attributes: ["secret"]);
        await org.SystemAsync("Open");
        var outsider = await org.UserAsync("Auditor");
        var insider = await org.UserAsync("Auditor", "secret");
        Assert.Equal(["Open"], (await outsider.GetAsync("/api/systems")).AsArray().Select(s => (string)s!["name"]!));
        Assert.Equal(2, (await insider.GetAsync("/api/systems")).AsArray().Count);
        Assert.Equal(HttpStatusCode.NotFound, await outsider.StatusAsync("GET", $"/api/systems/{secret}"));
        foreach (var path in new[] { "/api/export/assessments.csv", "/api/search?q=Classified", "/api/dashboard" })
        {
            Assert.DoesNotContain("Classified", await outsider.TextAsync(path));
        }
    }

    [Fact]
    public async Task Uploads_are_validated()
    {
        var org = await server.NewOrgAsync();
        var url = $"/api/assessments/{await org.FirstAssessmentAsync(await org.SystemAsync())}/evidence";
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            await org.Admin.StatusAsync("POST", url, Api.Form("run.exe", "MZ....")));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            await org.Admin.StatusAsync("POST", url, Api.Form("fake.pdf", "<html>")));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge,
            await org.Admin.StatusAsync("POST", url, Api.Form("big.txt", new string('a', 11 * 1024 * 1024))));
        var saved = await org.Admin.OkAsync("POST", url, Api.Form("../../etc/passwd.txt", "hello"));
        Assert.DoesNotContain("/", (string)saved["filename"]!);
        var download = await org.Admin.SendAsync("GET", $"/api/evidence/{saved["id"]}/download");
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("hello", await download.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Csv_exports_neutralize_formulas()
    {
        var org = await server.NewOrgAsync();
        await org.SystemAsync("=HYPERLINK(1)");
        Assert.Contains("'=HYPERLINK(1)", await org.Admin.TextAsync("/api/export/systems.csv"));
    }

    [Fact]
    public async Task An_unknown_email_is_rejected()
    {
        var response = await server.NewClient().LoginAsync("nobody@example.com", "x");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Nobody_can_grant_more_than_they_hold()
    {
        var org = await server.NewOrgAsync();
        var role = await org.Admin.OkAsync("POST", "/api/roles", new
        {
            name = "User desk",
            permissions = new Dictionary<string, string[]> { ["users"] = ["read", "create", "edit"] },
        });
        org.Roles["User desk"] = (int)role["id"]!;
        var desk = await org.UserAsync("User desk");
        Assert.Equal(HttpStatusCode.Forbidden, await desk.StatusAsync("POST", "/api/users", new
        {
            name = "x", email = "sneaky@example.com", role_id = org.Roles["Org Admin"], password = Server.Password,
        }));
        Assert.Equal(HttpStatusCode.Forbidden,
            await desk.StatusAsync("PATCH", $"/api/users/{org.AdminId}", new { active = false }));
        Assert.Equal(HttpStatusCode.Forbidden, await desk.StatusAsync("POST", "/api/roles", new
        {
            name = "y", permissions = new Dictionary<string, string[]> { ["systems"] = ["delete"] },
        }));
    }

    [Fact]
    public async Task A_required_password_reset_blocks_work()
    {
        var org = await server.NewOrgAsync();
        var user = await org.UserAsync("Auditor");
        await org.Admin.OkAsync("PATCH", $"/api/users/{user.UserId}", new { must_reset = true });
        Assert.Equal(HttpStatusCode.Forbidden, await user.StatusAsync("GET", "/api/systems"));
        await user.OkAsync("PATCH", "/api/me",
            new { current_password = Server.Password, new_password = Server.Password + "-new" });
        Assert.Equal(HttpStatusCode.OK, await user.StatusAsync("GET", "/api/systems"));
    }

    [Fact]
    public async Task Invalid_input_is_reported_field_by_field()
    {
        var response = await server.NewClient().SendAsync("POST", "/api/auth/signup",
            new { organization = "x", name = "", email = "nope", password = "short" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        foreach (var field in new[] { "organization", "name", "email", "password" })
        {
            Assert.Contains($"[\"body\",\"{field}\"]", text);
        }
    }

    [Fact]
    public void Passwords_are_argon2id_and_totp_matches_the_rfc()
    {
        var hash = Security.HashPassword("correct horse battery staple");
        Assert.StartsWith("$argon2id$v=19$m=65536,t=3,p=4$", hash);
        Assert.True(Security.VerifyPassword(hash, "correct horse battery staple"));
        Assert.False(Security.VerifyPassword(hash, "correct horse battery stapler"));
        Assert.False(Security.VerifyPassword("garbage", "x"));
        // RFC 6238 appendix B: secret "12345678901234567890", time 59, last six digits of 94287082.
        Assert.Equal("287082", Security.TotpCode("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ",
            DateTimeOffset.FromUnixTimeSeconds(59)));
    }

    [Fact]
    public void The_rate_limiter_stops_repeated_attempts()
    {
        var limiter = new RateLimiter(limit: 3, seconds: 60);
        Assert.All(Enumerable.Range(0, 3), _ => Assert.True(limiter.Allow("a")));
        Assert.False(limiter.Allow("a"));
        Assert.True(limiter.Allow("b"));
    }

    [Fact]
    public async Task Only_the_public_endpoints_answer_without_signing_in()
    {
        string[] open =
        [
            "GET /api/health", "GET /api/config", "GET /api/openapi.json", "POST /api/auth/signup",
            "POST /api/auth/login", "POST /api/billing/webhook",
        ];
        var answered = new List<string>();
        var client = server.NewClient();
        foreach (var endpoint in server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var path = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
            {
                if (open.Contains($"{method} {path}")) continue;
                var status = await client.StatusAsync(method, Regex.Replace(path, @"\{[^}]*\}", "1"),
                    method is "GET" or "DELETE" ? null : new { });
                if (status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
                {
                    answered.Add($"{method} {path} -> {(int)status}");
                }
            }
        }
        Assert.True(answered.Count == 0, string.Join(", ", answered));
    }

    /// <summary>The contract is shared with the Python backend: every one of its operations must exist here.</summary>
    [Fact]
    public void Every_operation_in_the_contract_is_mapped()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root.FullName, "contracts"))) root = root.Parent!;
        static string Shape(string method, string path) =>
            $"{method.ToUpperInvariant()} {Regex.Replace("/" + path.Trim('/'), @"\{[^}]*\}", "{}")}";

        var wanted = new List<string>();
        var current = "";
        foreach (var line in File.ReadLines(Path.Combine(root.FullName, "contracts", "openapi.yaml")))
        {
            if (Regex.Match(line, @"^  (/\S*):\s*$") is { Success: true } path)
            {
                current = path.Groups[1].Value;
            }
            else if (current.Length > 0 && Regex.Match(line, @"^    (get|post|put|patch|delete):\s*$") is
                         { Success: true } method)
            {
                wanted.Add(Shape(method.Groups[1].Value, current));
            }
            else if (line.Length > 0 && !line.StartsWith(' '))
            {
                current = "";
            }
        }
        var mapped = server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
                .Select(m => Shape(m, e.RoutePattern.RawText!)) ?? [])
            .ToHashSet();

        Assert.True(wanted.Count > 80, $"only read {wanted.Count} operations from the contract");
        Assert.Equal("", string.Join(", ", wanted.Where(w => !mapped.Contains(w))));
    }
}
