using System.Net;
using System.Text;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Falcon.Tests;

/// <summary>One organization must never read or change another's records.</summary>
[Collection("api")]
public sealed class IsolationTests(Server server)
{
    private sealed record Victim(Org Org, int System, int Assessment, int Evidence, int Risk, int Plan, int Task,
        int Policy)
    {
        public string Fill(string path) => path
            .Replace("{system}", System.ToString()).Replace("{assessment}", Assessment.ToString())
            .Replace("{evidence}", Evidence.ToString()).Replace("{risk}", Risk.ToString())
            .Replace("{plan}", Plan.ToString()).Replace("{task}", Task.ToString())
            .Replace("{policy}", Policy.ToString()).Replace("{user}", Org.AdminId.ToString());
    }

    private async Task<Victim> VictimAsync()
    {
        var org = await server.NewOrgAsync();
        var system = await org.SystemAsync("Secret reactor controls");
        var assessment = await org.FirstAssessmentAsync(system);
        var evidence = await org.Admin.OkAsync("POST", $"/api/assessments/{assessment}/evidence",
            Api.Form("secret.txt", "reactor passphrase rotation record"));
        var risk = await org.Admin.OkAsync("POST", "/api/risks", new
        {
            title = "Secret reactor risk", system_id = system, likelihood = 3, impact = 3,
            residual_likelihood = 3, residual_impact = 3,
        });
        var plan = await org.Admin.OkAsync("POST", "/api/plans", new { name = "Secret plan", system_id = system });
        var task = await org.Admin.OkAsync("POST", $"/api/plans/{plan["id"]}/tasks",
            new { title = "Secret task", start_date = "2026-01-01", due_date = "2026-02-01" });
        var policy = await org.Admin.OkAsync("POST", "/api/policies",
            new { name = "Secret reactor policy", body = "secret" });
        return new Victim(org, system, assessment, (int)evidence["id"]!, (int)risk["id"]!, (int)plan["id"]!,
            (int)task["id"]!, (int)policy["id"]!);
    }

    [Fact]
    public async Task Another_organization_cannot_read_records_or_files()
    {
        var victim = await VictimAsync();
        var other = await server.NewOrgAsync();
        foreach (var path in new[]
                 {
                     "/api/systems/{system}", "/api/systems/{system}/assessments", "/api/assessments/{assessment}",
                     "/api/evidence/{evidence}/download", "/api/plans/{plan}", "/api/policies/{policy}",
                     "/api/users/{user}", "/api/systems/{system}/report.pdf", "/api/systems/{system}/ssp.pdf",
                     "/api/systems/{system}/poam.csv",
                 })
        {
            var status = await other.Admin.StatusAsync("GET", victim.Fill(path));
            Assert.True(status == HttpStatusCode.NotFound, $"{path} returned {status}");
        }
    }

    [Fact]
    public async Task Another_organization_cannot_change_records()
    {
        var victim = await VictimAsync();
        var other = await server.NewOrgAsync();
        var risk = new { title = "x", likelihood = 1, impact = 1, residual_likelihood = 1, residual_impact = 1 };
        var task = new { title = "x", start_date = "2026-01-01", due_date = "2026-01-02" };
        foreach (var (method, path, body) in new (string, string, object?)[]
                 {
                     ("PATCH", "/api/systems/{system}", new { name = "owned" }), ("DELETE", "/api/systems/{system}", null),
                     ("PATCH", "/api/assessments/{assessment}", new { statement = "owned" }),
                     ("POST", "/api/assessments/{assessment}/comments", new { body = "hi" }),
                     ("DELETE", "/api/evidence/{evidence}", null), ("PUT", "/api/risks/{risk}", risk),
                     ("DELETE", "/api/risks/{risk}", null), ("DELETE", "/api/plans/{plan}", null),
                     ("PUT", "/api/tasks/{task}", task), ("PATCH", "/api/policies/{policy}", new { name = "owned" }),
                     ("PATCH", "/api/users/{user}", new { active = false }),
                 })
        {
            var status = await other.Admin.StatusAsync(method, victim.Fill(path), body);
            Assert.True(status == HttpStatusCode.NotFound, $"{method} {path} returned {status}");
        }
        var system = await victim.Org.Admin.GetAsync($"/api/systems/{victim.System}");
        Assert.Equal("Secret reactor controls", (string)system["name"]!);
    }

    [Fact]
    public async Task Foreign_ids_cannot_be_linked_into_your_own_records()
    {
        var victim = await VictimAsync();
        var other = await server.NewOrgAsync();
        var mine = await other.SystemAsync("Mine");
        foreach (var (path, body) in new (string, object)[]
                 {
                     ("/api/risks", new { title = "x", system_id = victim.System, likelihood = 1, impact = 1,
                         residual_likelihood = 1, residual_impact = 1 }),
                     ("/api/plans", new { name = "x", owner_id = victim.Org.AdminId }),
                     ($"/api/systems/{mine}/inherit", new { service_id = victim.System }),
                 })
        {
            Assert.Equal(HttpStatusCode.NotFound, await other.Admin.StatusAsync("POST", path, body));
        }
    }

    [Fact]
    public async Task Lists_exports_search_and_ai_stay_inside_the_organization()
    {
        var victim = await VictimAsync();
        var other = await server.NewOrgAsync();
        await other.SystemAsync("Mine");
        foreach (var path in new[]
                 {
                     "/api/systems", "/api/risks", "/api/plans", "/api/policies", "/api/users", "/api/audit",
                     "/api/dashboard", "/api/risk-dashboard", "/api/export/systems.csv",
                     "/api/export/assessments.csv", "/api/export/risks.csv", "/api/export/tasks.csv",
                     "/api/search?q=secret reactor passphrase", "/api/ai/drafts",
                 })
        {
            var response = await other.Admin.SendAsync("GET", path);
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{path} {text}");
            Assert.DoesNotContain("secret", text, StringComparison.OrdinalIgnoreCase);
        }
        var draft = await other.Admin.OkAsync("POST", "/api/ai/chat",
            new { question = "secret reactor passphrase rotation" });
        var output = draft["output"]!.ToJsonString();
        Assert.DoesNotContain("secret reactor", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passphrase", output);
        // The owner does find it, so the searches above were meaningful.
        Assert.Contains("reactor", await victim.Org.Admin.TextAsync("/api/search?q=secret reactor"),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_database_enforces_isolation_without_the_api()
    {
        var victim = await VictimAsync();
        var other = await server.NewOrgAsync();
        var options = FalconDbContext.Options(server.Settings.AppConnectionString);
        await using (var tenant = await Tenant.OpenAsync(options, other.Id))
        {
            Assert.False(await tenant.Db.Systems.AnyAsync(s => s.Id == victim.System));
            var changed = await tenant.Db.Systems.Where(s => s.Id == victim.System)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.Name, "x"));
            Assert.Equal(0, changed);
        }
        await using (var tenant = await Tenant.OpenAsync(options, null)) // no organization set: nothing is visible
        {
            Assert.False(await tenant.Db.Systems.AnyAsync());
            Assert.False(await tenant.Db.Users.AnyAsync());
            Assert.False(await tenant.Db.Evidence.AnyAsync());
            Assert.False(await tenant.Db.AuditLog.AnyAsync());
        }
        await using (var tenant = await Tenant.OpenAsync(options, other.Id)) // cannot insert into another tenant
        {
            tenant.Db.Systems.Add(new SystemRecord
            {
                OrgId = victim.Org.Id, Name = "x", FrameworkId = other.FrameworkId,
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => tenant.Db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task The_audit_log_is_append_only()
    {
        var org = await server.NewOrgAsync();
        var options = FalconDbContext.Options(server.Settings.AppConnectionString);
        foreach (var statement in new[] { "UPDATE audit_log SET action = 'x'", "DELETE FROM audit_log" })
        {
            await using var tenant = await Tenant.OpenAsync(options, org.Id);
            await Assert.ThrowsAsync<PostgresException>(() => tenant.Db.Database.ExecuteSqlRawAsync(statement));
        }
    }

    [Fact]
    public async Task A_platform_admin_sees_organizations_but_no_compliance_data()
    {
        var victim = await VictimAsync();
        var email = $"platform-{Guid.NewGuid():N}@example.com";
        await using (var owner = new FalconDbContext(FalconDbContext.Options(server.Settings.OwnerConnectionString)))
        {
            owner.Users.Add(new User
            {
                Email = email, Name = "P", IsPlatformAdmin = true,
                PasswordHash = Security.HashPassword(Server.Password),
            });
            await owner.SaveChangesAsync();
        }
        var client = server.NewClient();
        await client.AuthorizeAsync(await client.LoginAsync(email, Server.Password));
        var organizations = (await client.GetAsync("/api/platform/organizations")).AsArray();
        Assert.Equal(["created_at", "id", "name", "plan", "slug", "status", "users"],
            organizations[0]!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal));
        foreach (var path in new[] { "/api/systems", "/api/risks", $"/api/assessments/{victim.Assessment}", "/api/audit" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await client.StatusAsync("GET", path));
        }
        Assert.Equal(HttpStatusCode.Forbidden,
            await victim.Org.Admin.StatusAsync("GET", "/api/platform/organizations"));
    }

    [Fact]
    public async Task A_suspended_organization_is_locked_out()
    {
        var org = await server.NewOrgAsync();
        await using (var owner = new FalconDbContext(FalconDbContext.Options(server.Settings.OwnerConnectionString)))
        {
            await owner.Organizations.Where(o => o.Id == org.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(o => o.Status, "suspended"));
        }
        Assert.Equal(HttpStatusCode.Forbidden, await org.Admin.StatusAsync("GET", "/api/systems"));
    }
}
