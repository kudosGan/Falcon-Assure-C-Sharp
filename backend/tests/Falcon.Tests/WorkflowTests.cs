using System.Net;
using System.Text;
using Falcon.Data;
using Microsoft.Extensions.Logging.Abstractions;

namespace Falcon.Tests;

/// <summary>The main use cases, end to end through the API.</summary>
[Collection("api")]
public sealed class WorkflowTests(Server server)
{
    private static Task EvidenceAsync(Org org, int assessment) => org.Admin.OkAsync("POST",
        $"/api/assessments/{assessment}/evidence", Api.Form("e.txt", "record"));

    private static Task AssessAsync(Org org, int assessment, string status = "compliant", int maturity = 3) =>
        org.Admin.OkAsync("PATCH", $"/api/assessments/{assessment}",
            new { status, maturity, statement = "We do this." });

    private static bool IsPdf(byte[] data) => Encoding.ASCII.GetString(data, 0, 4) == "%PDF";

    [Fact]
    public async Task Authorize_a_new_system()
    {
        var org = await server.NewOrgAsync();
        var system = await org.SystemAsync("New app");
        var url = $"/api/systems/{system}";
        var approver = await org.UserAsync("Compliance Manager");
        await org.Admin.OkAsync("POST", $"{url}/advance"); // scope -> assess
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await org.Admin.StatusAsync("POST", $"{url}/advance"));
        var records = (await org.AssessmentsAsync(system)).Select(r => (int)r["id"]!).ToList();
        foreach (var record in records)
        {
            await AssessAsync(org, record);
            await EvidenceAsync(org, record);
            await org.Admin.OkAsync("POST", $"/api/assessments/{record}/submit");
        }
        await org.Admin.OkAsync("POST", $"{url}/advance"); // assess -> review
        // Separation of duties: the owner cannot approve their own control.
        Assert.Equal(HttpStatusCode.Forbidden,
            await org.Admin.StatusAsync("POST", $"/api/assessments/{records[0]}/approve"));
        foreach (var record in records)
        {
            await approver.OkAsync("POST", $"/api/assessments/{record}/approve");
        }
        await org.Admin.OkAsync("POST", $"{url}/advance");
        var done = await org.Admin.OkAsync("POST", $"{url}/advance");
        Assert.Equal("authorized", (string)done["stage"]!);
        Assert.NotNull(done["authorized_at"]);
        Assert.True(IsPdf(await org.Admin.BytesAsync($"{url}/report.pdf")));
        Assert.True(IsPdf(await org.Admin.BytesAsync("/api/dashboard.pdf")));
        Assert.True(IsPdf(await org.Admin.BytesAsync("/api/export/assessments.pdf")));
    }

    [Fact]
    public async Task Gap_analysis_becomes_a_plan_and_a_security_plan()
    {
        var org = await server.NewOrgAsync();
        var system = await org.SystemAsync("Supplier");
        await AssessAsync(org, await org.FirstAssessmentAsync(system), "deficient", 1);
        var draft = await org.Admin.OkAsync("POST", "/api/ai/gap-analysis", new { system_id = system });
        Assert.Equal("mock", (string)draft["provider"]!);
        Assert.Equal("draft", (string)draft["outcome"]!);
        Assert.Empty((await org.Admin.GetAsync("/api/plans")).AsArray()); // a draft changes nothing
        var applied = await org.Admin.OkAsync("POST", $"/api/ai/drafts/{draft["id"]}/accept", new { });
        Assert.Equal("accepted", (string)applied["outcome"]!);
        var plan = await org.Admin.GetAsync($"/api/plans/{applied["plan_id"]}");
        Assert.NotNull(plan["tasks"]![0]!["assessment_id"]);
        Assert.Contains("TC-1", await org.Admin.TextAsync($"/api/systems/{system}/poam.csv"));
        Assert.True(IsPdf(await org.Admin.BytesAsync($"/api/systems/{system}/ssp.pdf")));
    }

    [Fact]
    public async Task Move_a_system_to_another_framework()
    {
        var org = await server.NewOrgAsync();
        var system = await org.SystemAsync("Old");
        var records = await org.AssessmentsAsync(system);
        await AssessAsync(org, (int)records[0]["id"]!);
        await EvidenceAsync(org, (int)records[0]["id"]!);
        await AssessAsync(org, (int)records[1]["id"]!);
        const string csv = "control_id,title,statement\nNEW-1,One,First\nNEW-2,Two,Second\nNEW-3,Three,Third\n";
        var imported = await org.Admin.OkAsync("POST", "/api/frameworks/import",
            Api.Form("f.csv", csv, ("key", "new"), ("name", "New"), ("version", "1"), ("source", "test")));
        const string mapping = "source_id,target_id,relation\nTC-1,NEW-1,equivalent\nTC-2,NEW-2,related\n";
        var result = await org.Admin.OkAsync("POST", "/api/mappings/import", Api.Form("m.csv", mapping,
            ("source_framework", org.FrameworkId), ("target_framework", (int)imported["id"]!)));
        Assert.Equal(2, (int)result["added"]!);
        var moved = await org.Admin.OkAsync("POST", $"/api/systems/{system}/migrate",
            new { framework_id = (int)imported["id"]!, name = "Moved" });
        Assert.Equal(2, (int)moved["mapped"]!);
        Assert.Equal(1, (int)moved["evidence_carried"]!);
        Assert.Equal(["NEW-3"], moved["gaps"]!.AsArray().Select(g => (string)g!["control_id"]!));
        var status = (await org.AssessmentsAsync((int)moved["system_id"]!))
            .ToDictionary(r => (string)r["control_id"]!, r => (string)r["status"]!);
        Assert.Equal("compliant", status["NEW-1"]);
        Assert.Equal("incomplete", status["NEW-2"]);
        Assert.Equal("incomplete", status["NEW-3"]);
    }

    [Fact]
    public async Task A_risk_is_flagged_treated_and_trended()
    {
        var org = await server.NewOrgAsync();
        var system = await org.SystemAsync();
        var assessment = await org.FirstAssessmentAsync(system);
        await AssessAsync(org, assessment, "deficient", 1);
        var risk = (await org.Admin.GetAsync("/api/risks"))[0]!;
        Assert.Equal(assessment, (int)risk["assessment_id"]!);
        Assert.Equal(9, (int)risk["residual_score"]!);
        Assert.Equal("Medium", (string)risk["level"]!);
        var plan = await org.Admin.OkAsync("POST", "/api/plans", new { name = "Treat", system_id = system });
        var first = await org.Admin.OkAsync("POST", $"/api/plans/{plan["id"]}/tasks",
            new { title = "Fix", risk_id = (int)risk["id"]!, start_date = "2026-01-01", due_date = "2026-01-05" });
        var second = await org.Admin.OkAsync("POST", $"/api/plans/{plan["id"]}/tasks",
            new { title = "Verify", depends_on = (int)first["id"]!, start_date = "2026-01-06", due_date = "2026-01-07" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await org.Admin.StatusAsync("PUT", $"/api/tasks/{first["id"]}",
            new { title = "Fix", depends_on = (int)second["id"]!, start_date = "2026-01-01", due_date = "2026-01-05" }));
        await org.Admin.OkAsync("PUT", $"/api/risks/{risk["id"]}", new
        {
            title = (string)risk["title"]!, system_id = system, likelihood = (int)risk["likelihood"]!,
            impact = (int)risk["impact"]!, assessment_id = assessment, residual_likelihood = 1, residual_impact = 2,
            status = "mitigated",
        });
        var board = await org.Admin.GetAsync("/api/risk-dashboard");
        Assert.Equal(2, (int)board["score"]!);
        Assert.Equal(25, (int)board["max_score"]!);
        Assert.Equal(1, (int)board["matrix"]![0]![1]!);
        Assert.Equal(2, (int)board["trend"]!.AsArray()[^1]!["score"]!);
    }

    [Fact]
    public async Task Shared_services_and_policies_reach_every_system()
    {
        var org = await server.NewOrgAsync();
        var service = await org.SystemAsync("Identity", isCommonService: true);
        var children = new[] { await org.SystemAsync("One"), await org.SystemAsync("Two") };
        var source = await org.FirstAssessmentAsync(service);
        await AssessAsync(org, source);
        foreach (var child in children)
        {
            var result = await org.Admin.OkAsync("POST", $"/api/systems/{child}/inherit", new { service_id = service });
            Assert.Equal(4, (int)result["inherited"]!);
        }
        await AssessAsync(org, source, "deficient", 1); // a change on the service reaches the children
        foreach (var child in children)
        {
            var row = (await org.AssessmentsAsync(child))[0];
            Assert.Equal("deficient", (string)row["status"]!);
            Assert.Equal("Identity", (string)row["inherited_from_name"]!);
            Assert.Equal(HttpStatusCode.Conflict,
                await org.Admin.StatusAsync("PATCH", $"/api/assessments/{row["id"]}", new { priority = true }));
        }

        var control = (int)(await org.AssessmentsAsync(service))[1]["control_pk"]!;
        var policy = await org.Admin.OkAsync("POST", "/api/policies",
            new { name = "P", body = "Rules", control_pks = new[] { control } });
        var apply = $"/api/policies/{policy["id"]}/apply";
        Assert.Equal(HttpStatusCode.Conflict, await org.Admin.StatusAsync("POST", apply)); // still a draft
        await org.Admin.OkAsync("PATCH", $"/api/policies/{policy["id"]}",
            new { status = "published", assessment_status = "compliant", maturity = 3 });
        var applied = await org.Admin.OkAsync("POST", apply);
        Assert.Equal(1, (int)applied["systems"]!); // only the service is changed directly...
        Assert.Equal("compliant", (string)(await org.AssessmentsAsync(children[0]))[1]["status"]!); // ...children follow
    }

    [Fact]
    public async Task Ai_never_sets_compliance_and_can_be_turned_off()
    {
        var org = await server.NewOrgAsync();
        var assessment = await org.FirstAssessmentAsync(await org.SystemAsync());
        var draft = await org.Admin.OkAsync("POST", "/api/ai/draft-statement", new { assessment_id = assessment });
        await org.Admin.OkAsync("POST", $"/api/ai/drafts/{draft["id"]}/accept",
            new { output = new { statement = "Edited by a person", status = "compliant" } });
        var after = await org.Admin.GetAsync($"/api/assessments/{assessment}");
        Assert.Equal("incomplete", (string)after["status"]!);
        Assert.True((bool)after["ai_generated"]!);
        Assert.Equal("Edited by a person", (string)after["statement"]!);
        Assert.Equal("edited", (string)(await org.Admin.GetAsync("/api/ai/drafts"))[0]!["outcome"]!);
        await org.Admin.OkAsync("PATCH", "/api/organization", new { ai_enabled = false });
        Assert.Equal(HttpStatusCode.Forbidden,
            await org.Admin.StatusAsync("POST", "/api/ai/draft-statement", new { assessment_id = assessment }));
    }

    [Fact]
    public async Task Every_ai_feature_produces_a_draft_that_can_be_applied()
    {
        var org = await server.NewOrgAsync();
        var system = await org.SystemAsync();
        var assessment = await org.FirstAssessmentAsync(system);
        await AssessAsync(org, assessment, "deficient", 1);
        await EvidenceAsync(org, assessment);
        var evidence = (await org.Admin.GetAsync($"/api/assessments/{assessment}"))["evidence"]![0]!["id"]!;
        var control = (int)(await org.AssessmentsAsync(system))[0]["control_pk"]!;

        async Task<System.Text.Json.Nodes.JsonNode> Run(string feature, object body)
        {
            var draft = await org.Admin.OkAsync("POST", $"/api/ai/{feature}", body);
            return await org.Admin.OkAsync("POST", $"/api/ai/drafts/{draft["id"]}/accept", new { });
        }

        await Run("review-evidence", new { evidence_id = (int)evidence });
        Assert.NotEmpty((await Run("suggest-risks", new { system_id = system }))["risk_ids"]!.AsArray());
        Assert.NotNull((await Run("draft-policy", new { control_pks = new[] { control } }))["policy_id"]);
        await Run("chat", new { question = "What about TC-1?" });
        await Run("suggest-mappings", new { source_framework = org.FrameworkId, target_framework = org.FrameworkId });
    }

    [Fact]
    public async Task Removing_the_last_evidence_reopens_the_control()
    {
        var org = await server.NewOrgAsync();
        var assessment = await org.FirstAssessmentAsync(await org.SystemAsync());
        await AssessAsync(org, assessment);
        var saved = await org.Admin.OkAsync("POST", $"/api/assessments/{assessment}/evidence",
            Api.Form("e.txt", "record"));
        await org.Admin.OkAsync("DELETE", $"/api/evidence/{saved["id"]}");
        Assert.Equal("incomplete", (string)(await org.Admin.GetAsync($"/api/assessments/{assessment}"))["status"]!);
    }

    [Fact]
    public async Task The_workflow_endpoint_lists_stages_and_blockers()
    {
        var org = await server.NewOrgAsync();
        var system = await org.SystemAsync("Flow", scope: "");
        var flow = await org.Admin.GetAsync($"/api/systems/{system}/workflow");
        Assert.Equal("scope", (string)flow["stage"]!);
        Assert.Equal("authorized", (string)flow["stages"]!.AsArray()[^1]!);
        Assert.Contains("Describe the scope", flow["blockers"]!.AsArray().Select(b => (string)b!));
    }

    [Fact]
    public async Task The_worker_sends_review_reminders_once_due()
    {
        var org = await server.NewOrgAsync();
        await org.Admin.OkAsync("POST", "/api/policies", new
        {
            name = "Backup", owner_id = org.AdminId,
            review_due = Compliance.Today.AddDays(14).ToString("yyyy-MM-dd"),
        });
        var jobs = new DailyJobs(server.Settings, new Mail(server.Settings, NullLogger<Mail>.Instance));
        Assert.True(await jobs.RunAsync() >= 1);
        Assert.Contains("Backup", await org.Admin.TextAsync("/api/notifications"));
    }

    [Fact]
    public async Task Report_templates_save_a_filtered_export()
    {
        var org = await server.NewOrgAsync();
        await org.SystemAsync("Alpha");
        await org.SystemAsync("Beta");
        var template = await org.Admin.OkAsync("POST", "/api/report-templates", new
        {
            name = "Alphas", dataset = "systems", fields = new[] { "name", "compliant" },
            filters = new Dictionary<string, string> { ["name"] = "alp" },
        });
        var csv = await org.Admin.TextAsync($"/api/report-templates/{template["id"]}/run.csv");
        Assert.Equal("name,compliant\r\nAlpha,0\r\n", csv.TrimStart('\ufeff'));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await org.Admin.StatusAsync("POST", "/api/report-templates",
            new { name = "x", dataset = "systems", fields = new[] { "password_hash" } }));
        await org.Admin.OkAsync("DELETE", $"/api/report-templates/{template["id"]}");
    }
}
