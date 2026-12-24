using System.Text.Json.Nodes;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

public sealed record RiskInput(string Title, string Description, int? SystemId, int Likelihood, int Impact,
    int ResidualLikelihood, int ResidualImpact, string Status, int? OwnerId, string Treatment, int? AssessmentId)
{
    public static RiskInput Read(Body body)
    {
        var input = new RiskInput(
            body.Str("title", min: 1, max: 200), body.Str("description", ""), body.IntOpt("system_id"),
            body.Int("likelihood", 1, 5), body.Int("impact", 1, 5),
            body.Int("residual_likelihood", 1, 5), body.Int("residual_impact", 1, 5),
            body.Str("status", "unaddressed", pattern: "^(unaddressed|accepted|avoided|mitigated)$"),
            body.IntOpt("owner_id"), body.Str("treatment", ""), body.IntOpt("assessment_id"));
        body.Check();
        return input;
    }

    public Risk ApplyTo(Risk risk)
    {
        (risk.Title, risk.Description, risk.SystemId) = (Title, Description, SystemId);
        (risk.Likelihood, risk.Impact) = (Likelihood, Impact);
        (risk.ResidualLikelihood, risk.ResidualImpact) = (ResidualLikelihood, ResidualImpact);
        (risk.Status, risk.OwnerId, risk.Treatment, risk.AssessmentId) = (Status, OwnerId, Treatment, AssessmentId);
        return risk;
    }
}

public sealed record TaskInput(string Title, int? ParentId, int? DependsOn, int? AssigneeId, DateOnly StartDate,
    DateOnly DueDate, string Status, bool IsMilestone, string Resources, int? AssessmentId, int? RiskId)
{
    public static TaskInput Read(Body body)
    {
        var input = new TaskInput(
            body.Str("title", min: 1, max: 200), body.IntOpt("parent_id"), body.IntOpt("depends_on"),
            body.IntOpt("assignee_id"), body.Date("start_date"), body.Date("due_date"),
            body.Str("status", "todo", pattern: "^(todo|doing|done)$"), body.Bool("is_milestone"),
            body.Str("resources", ""), body.IntOpt("assessment_id"), body.IntOpt("risk_id"));
        body.Check();
        return input;
    }

    public PlanTask ApplyTo(PlanTask task)
    {
        (task.Title, task.ParentId, task.DependsOn, task.AssigneeId) = (Title, ParentId, DependsOn, AssigneeId);
        (task.StartDate, task.DueDate, task.Status, task.IsMilestone) = (StartDate, DueDate, Status, IsMilestone);
        (task.Resources, task.AssessmentId, task.RiskId) = (Resources, AssessmentId, RiskId);
        return task;
    }
}

/// <summary>Risk register, action plans and policies.</summary>
public static class Work
{
    public static async Task CheckLinksAsync(Ctx ctx, int? systemId = null, int? ownerId = null, int? assessmentId = null)
    {
        if (systemId is { } system and not 0)
        {
            await ctx.SystemAsync(system);
        }
        if (ownerId is { } owner and not 0)
        {
            await ctx.RowAsync<User>(owner, "User");
        }
        if (assessmentId is { } assessment and not 0)
        {
            var a = await ctx.RowAsync<Assessment>(assessment, "Assessment");
            await ctx.SystemAsync(a.SystemId);
        }
    }

    public static async Task SaveRiskAsync(Ctx ctx, Risk risk)
    {
        await ctx.Db.SaveChangesAsync();
        await Search.IndexAsync(ctx.Db, ctx.OrgId, "risk", risk.Id, risk.Title,
            $"{risk.Title}. {risk.Description} Treatment: {risk.Treatment}. Status {risk.Status}.", risk.SystemId);
        await ctx.Compliance.TakeSnapshotAsync(ctx.OrgId);
    }

    public static void MapWork(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api").WithTags("work");
        MapRisks(api);
        MapPlans(api);
        MapTasks(api);
        MapPolicies(api);
    }

    // ---------- risks ----------

    public static async Task<JsonObject> RiskDashboardAsync(Ctx ctx)
    {
        var found = await Views.RisksAsync(ctx);
        var risks = found.Select(f => f.Risk).ToList();
        var since = Compliance.Today.AddDays(-30);
        // Snapshots are organization-wide, so attribute-limited users get no trend.
        var trend = new JsonArray();
        if (ctx.IsOrgAdmin || (ctx.User.Attributes.Length == 0 && !await Views.RestrictedAsync(ctx)))
        {
            var snapshots = await ctx.Db.Snapshots.AsNoTracking().Where(s => s.Day >= since).OrderBy(s => s.Day)
                .ToListAsync();
            foreach (var snapshot in snapshots)
            {
                var point = new JsonObject
                {
                    ["day"] = snapshot.Day.ToString("yyyy-MM-dd"),
                    ["score"] = snapshot.Data["risk"]!["score"]!.DeepClone(),
                };
                foreach (var (level, count) in snapshot.Data["risk"]!["by_level"]!.AsObject())
                {
                    point[level] = count!.DeepClone();
                }
                trend.Add(point);
            }
        }
        var weak = new List<(int Deficient, JsonObject Row)>();
        foreach (var system in await ctx.VisibleSystems().OrderBy(s => s.Id).ToListAsync())
        {
            var counts = await Compliance.CountsAsync(ctx.Db.Assessments.Where(a => a.SystemId == system.Id));
            if (counts["deficient"] > 0 || counts["incomplete"] > 0)
            {
                weak.Add((counts["deficient"],
                    new JsonObject { ["id"] = system.Id, ["name"] = system.Name }.Merge(counts)));
            }
        }
        return RiskScoring.Summary(risks)
            .With("matrix", RiskScoring.Matrix(risks))
            .With("likelihood", RiskScoring.Likelihood)
            .With("impact", RiskScoring.Impact)
            .With("top", new JsonArray(found.Where(f => f.Risk.Status != "avoided").Take(5)
                .Select(f => f.Json.DeepClone()).ToArray()))
            .With("trend", trend)
            .With("weak_systems", new JsonArray(weak.OrderByDescending(w => w.Deficient)
                .Select(w => (JsonNode)w.Row).ToArray()));
    }

    private static void MapRisks(IEndpointRouteBuilder api)
    {
        api.MapGet("/risks", async (Ctx ctx) => Results.Ok((await Views.RisksAsync(ctx)).Select(r => r.Json)))
            .Require("risks");

        api.MapPost("/risks", async (HttpContext http, Ctx ctx) =>
        {
            var input = RiskInput.Read(await Body.ReadAsync(http.Request));
            await CheckLinksAsync(ctx, input.SystemId, input.OwnerId, input.AssessmentId);
            var risk = input.ApplyTo(new Risk { OrgId = ctx.OrgId });
            ctx.Db.Risks.Add(risk);
            await SaveRiskAsync(ctx, risk);
            await ctx.AuditAsync("risk.create", "risk", risk.Id, after: risk);
            return Results.Json(RiskScoring.Decorate(risk), statusCode: 201);
        }).Require("risks", "create");

        api.MapPut("/risks/{risk_id:int}", async (int risk_id, HttpContext http, Ctx ctx) =>
        {
            var input = RiskInput.Read(await Body.ReadAsync(http.Request));
            var risk = await ctx.RowAsync<Risk>(risk_id, "Risk");
            var before = Json.Row(risk);
            await CheckLinksAsync(ctx, input.SystemId, input.OwnerId, input.AssessmentId);
            input.ApplyTo(risk);
            await SaveRiskAsync(ctx, risk);
            await ctx.AuditAsync("risk.edit", "risk", risk_id, before, risk);
            return Results.Ok(RiskScoring.Decorate(risk));
        }).Require("risks", "edit");

        api.MapDelete("/risks/{risk_id:int}", async (int risk_id, Ctx ctx) =>
        {
            var risk = await ctx.RowAsync<Risk>(risk_id, "Risk");
            var before = Json.Row(risk);
            await ctx.Db.Tasks.Where(t => t.RiskId == risk_id)
                .ExecuteUpdateAsync(set => set.SetProperty(t => t.RiskId, (int?)null));
            ctx.Db.Risks.Remove(risk);
            await ctx.Db.SaveChangesAsync();
            await Search.DropAsync(ctx.Db, "risk", risk_id);
            await ctx.Compliance.TakeSnapshotAsync(ctx.OrgId);
            await ctx.AuditAsync("risk.delete", "risk", risk_id, before);
            return Results.NoContent();
        }).Require("risks", "delete");

        api.MapGet("/risk-dashboard", async (Ctx ctx) => Results.Ok(await RiskDashboardAsync(ctx))).Require("risks");
    }

    // ---------- action plans ----------

    private static void MapPlans(IEndpointRouteBuilder api)
    {
        api.MapGet("/plans", async (Ctx ctx) =>
        {
            var views = new List<JsonObject>();
            foreach (var plan in await Views.PlansAsync(ctx))
            {
                views.Add((await Views.PlanAsync(ctx, plan)).Json);
            }
            return Results.Ok(views);
        }).Require("plans");

        api.MapGet("/plans/{plan_id:int}", async (int plan_id, Ctx ctx) =>
            Results.Ok((await Views.PlanAsync(ctx, await ctx.RowAsync<Plan>(plan_id, "Plan"))).Json)).Require("plans");

        api.MapPost("/plans", async (HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var plan = new Plan
            {
                Name = body.Str("name", min: 1, max: 150),
                Description = body.Str("description", ""),
                SystemId = body.IntOpt("system_id"),
                OwnerId = body.IntOpt("owner_id"),
            };
            body.Check();
            await CheckLinksAsync(ctx, plan.SystemId, plan.OwnerId);
            plan.OrgId = ctx.OrgId;
            ctx.Db.Plans.Add(plan);
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync("plan.create", "plan", plan.Id, after: plan);
            return Results.Json((await Views.PlanAsync(ctx, plan)).Json, statusCode: 201);
        }).Require("plans", "create");

        api.MapDelete("/plans/{plan_id:int}", async (int plan_id, Ctx ctx) =>
        {
            var plan = await ctx.RowAsync<Plan>(plan_id, "Plan");
            var before = Json.Row(plan);
            ctx.Db.Plans.Remove(plan);
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync("plan.delete", "plan", plan_id, before);
            return Results.NoContent();
        }).Require("plans", "delete");
    }

    private static async Task CheckTaskAsync(Ctx ctx, int planId, TaskInput input, int? taskId = null)
    {
        await CheckLinksAsync(ctx, ownerId: input.AssigneeId, assessmentId: input.AssessmentId);
        if (input.RiskId is { } risk and not 0)
        {
            await ctx.RowAsync<Risk>(risk, "Risk");
        }
        if (input.DueDate < input.StartDate)
        {
            throw new ApiException(422, "The due date is before the start date");
        }
        // Walk each chain to reject cycles and cross-plan links.
        foreach (var (field, start, next) in new (string, int?, Func<PlanTask, int?>)[]
                 {
                     ("parent_id", input.ParentId, t => t.ParentId),
                     ("depends_on", input.DependsOn, t => t.DependsOn),
                 })
        {
            var seen = new HashSet<int?> { taskId };
            var reference = start;
            while (reference is { } id and not 0)
            {
                if (!seen.Add(id))
                {
                    throw new ApiException(422, $"{field} would create a loop");
                }
                var other = await ctx.RowAsync<PlanTask>(id, "Task");
                if (other.PlanId != planId)
                {
                    throw new ApiException(422, "Linked tasks must be in the same plan");
                }
                reference = next(other);
            }
        }
    }

    private static async Task TaskSavedAsync(Ctx ctx, PlanTask task, int? previousAssignee = null)
    {
        if (task.AssigneeId is { } assignee && assignee != previousAssignee && assignee != ctx.User.Id)
        {
            await ctx.Compliance.NotifyAsync(ctx.OrgId, assignee, $"Task assigned to you: {task.Title}",
                $"/app/plans/{task.PlanId}");
        }
        // A finished treatment does not close a risk by itself; tell its owner to re-rate it.
        if (task.Status == "done" && task.RiskId is { } riskId)
        {
            var risk = await ctx.Db.Risks.FirstOrDefaultAsync(r => r.Id == riskId);
            if (risk is { Status: "unaddressed" })
            {
                await ctx.Compliance.NotifyAsync(ctx.OrgId, risk.OwnerId,
                    $"Review the risk '{risk.Title}': a treatment task is done", "/app/risks");
            }
        }
        await ctx.Compliance.TakeSnapshotAsync(ctx.OrgId);
    }

    private static async Task<PlanTask> FindTaskAsync(Ctx ctx, int taskId)
    {
        var task = await ctx.RowAsync<PlanTask>(taskId, "Task");
        await ctx.RowAsync<Plan>(task.PlanId, "Task");
        return task;
    }

    private static void MapTasks(IEndpointRouteBuilder api)
    {
        api.MapPost("/plans/{plan_id:int}/tasks", async (int plan_id, HttpContext http, Ctx ctx) =>
        {
            var input = TaskInput.Read(await Body.ReadAsync(http.Request));
            await ctx.RowAsync<Plan>(plan_id, "Plan");
            await CheckTaskAsync(ctx, plan_id, input);
            var task = input.ApplyTo(new PlanTask { OrgId = ctx.OrgId, PlanId = plan_id });
            ctx.Db.Tasks.Add(task);
            await ctx.Db.SaveChangesAsync();
            await TaskSavedAsync(ctx, task);
            await ctx.AuditAsync("task.create", "task", task.Id, after: task);
            return Results.Json(task, Json.Options, statusCode: 201);
        }).Require("plans", "edit");

        api.MapPut("/tasks/{task_id:int}", async (int task_id, HttpContext http, Ctx ctx) =>
        {
            var input = TaskInput.Read(await Body.ReadAsync(http.Request));
            var task = await FindTaskAsync(ctx, task_id);
            var before = Json.Row(task);
            var previousAssignee = task.AssigneeId;
            await CheckTaskAsync(ctx, task.PlanId, input, task_id);
            input.ApplyTo(task);
            await ctx.Db.SaveChangesAsync();
            await TaskSavedAsync(ctx, task, previousAssignee);
            await ctx.AuditAsync("task.edit", "task", task_id, before, task);
            return Results.Ok(task);
        }).Require("plans", "edit");

        api.MapDelete("/tasks/{task_id:int}", async (int task_id, Ctx ctx) =>
        {
            var task = await FindTaskAsync(ctx, task_id);
            var before = Json.Row(task);
            await ctx.Db.Tasks.Where(t => t.DependsOn == task_id)
                .ExecuteUpdateAsync(set => set.SetProperty(t => t.DependsOn, (int?)null));
            ctx.Db.Tasks.Remove(task);
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync("task.delete", "task", task_id, before);
            return Results.NoContent();
        }).Require("plans", "delete");
    }

    // ---------- policies ----------

    public static async Task SetControlsAsync(Ctx ctx, int policyId, IEnumerable<int> pks)
    {
        await ctx.Db.PolicyControls.Where(p => p.PolicyId == policyId).ExecuteDeleteAsync();
        foreach (var pk in pks.Distinct())
        {
            await ctx.RowAsync<Control>(pk, "Control");
            ctx.Db.PolicyControls.Add(new PolicyControl { OrgId = ctx.OrgId, PolicyId = policyId, ControlPk = pk });
        }
        await ctx.Db.SaveChangesAsync();
    }

    public static async Task AddVersionAsync(Ctx ctx, Policy policy, string body, bool aiGenerated)
    {
        ctx.Db.PolicyVersions.Add(new PolicyVersion
        {
            OrgId = ctx.OrgId, PolicyId = policy.Id, Version = policy.CurrentVersion, Body = body,
            AiGenerated = aiGenerated, CreatedBy = ctx.User.Id,
        });
        await ctx.Db.SaveChangesAsync();
        await Search.IndexAsync(ctx.Db, ctx.OrgId, "policy", policy.Id, policy.Name, $"{policy.Name}. {body}");
    }

    private static async Task<JsonObject> PolicyViewAsync(Ctx ctx, Policy policy)
    {
        var used = await ctx.Db.Assessments.Where(a => a.PolicyId == policy.Id).Select(a => a.SystemId).Distinct()
            .CountAsync();
        var controls = await (from link in ctx.Db.PolicyControls
                              join c in ctx.Db.Controls on link.ControlPk equals c.Id
                              where link.PolicyId == policy.Id
                              orderby c.Sort
                              select new { id = c.Id, control_id = c.ControlId, title = c.Title }).ToListAsync();
        var versions = await ctx.Db.PolicyVersions.AsNoTracking().Where(v => v.PolicyId == policy.Id)
            .OrderByDescending(v => v.Version).ToListAsync();
        var names = await ctx.NamesAsync();
        return Json.Row(policy)
            .With("owner", policy.OwnerId is { } owner ? names.GetValueOrDefault(owner, "") : "")
            .With("systems_using", used)
            .With("review_overdue", policy.ReviewDue < Compliance.Today)
            .With("controls", controls)
            .With("versions", versions);
    }

    private static void MapPolicies(IEndpointRouteBuilder api)
    {
        api.MapGet("/policies", async (Ctx ctx) =>
        {
            var views = new List<JsonObject>();
            foreach (var policy in await ctx.Db.Policies.OrderBy(p => p.Name).ToListAsync())
            {
                views.Add(await PolicyViewAsync(ctx, policy));
            }
            return Results.Ok(views);
        }).Require("policies");

        api.MapGet("/policies/{policy_id:int}", async (int policy_id, Ctx ctx) =>
            Results.Ok(await PolicyViewAsync(ctx, await ctx.RowAsync<Policy>(policy_id, "Policy"))))
            .Require("policies");

        api.MapPost("/policies", async (HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var policy = new Policy
            {
                Name = body.Str("name", min: 1, max: 150),
                OwnerId = body.IntOpt("owner_id"),
                ReviewDue = body.DateOpt("review_due"),
            };
            var text = body.Str("body", "");
            var pks = body.IntListOpt("control_pks") ?? [];
            var ai = body.Bool("ai_generated");
            body.Check();
            await CheckLinksAsync(ctx, ownerId: policy.OwnerId);
            policy.OrgId = ctx.OrgId;
            ctx.Db.Policies.Add(policy);
            await ctx.Db.SaveChangesAsync();
            await AddVersionAsync(ctx, policy, text, ai);
            await SetControlsAsync(ctx, policy.Id, pks);
            await ctx.AuditAsync("policy.create", "policy", policy.Id, after: policy);
            return Results.Json(await PolicyViewAsync(ctx, policy), statusCode: 201);
        }).Require("policies", "create");

        api.MapPatch("/policies/{policy_id:int}", async (int policy_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var name = body.StrOpt("name", max: 150);
            var status = body.StrOpt("status", pattern: "^(draft|published|retired)$");
            var ownerId = body.IntOpt("owner_id");
            var reviewDue = body.DateOpt("review_due");
            var assessment = body.StrOpt("assessment_status", pattern: "^(incomplete|compliant|deficient)$");
            var maturity = body.IntOpt("maturity", 0, 5);
            var pks = body.IntListOpt("control_pks");
            var text = body.StrOpt("body"); // a new body creates a new version
            var ai = body.Bool("ai_generated");
            body.Check();
            var policy = await ctx.RowAsync<Policy>(policy_id, "Policy");
            var before = Json.Row(policy);
            await CheckLinksAsync(ctx, ownerId: ownerId);
            policy.Name = name ?? policy.Name;
            policy.Status = status ?? policy.Status;
            policy.AssessmentStatus = assessment ?? policy.AssessmentStatus;
            // Sending null clears these three.
            policy.OwnerId = body.Has("owner_id") ? ownerId : policy.OwnerId;
            policy.ReviewDue = body.Has("review_due") ? reviewDue : policy.ReviewDue;
            policy.Maturity = body.Has("maturity") ? maturity : policy.Maturity;
            if (text is not null)
            {
                policy.CurrentVersion++;
            }
            await ctx.Db.SaveChangesAsync();
            if (text is not null)
            {
                await AddVersionAsync(ctx, policy, text, ai);
            }
            if (pks is not null)
            {
                await SetControlsAsync(ctx, policy_id, pks);
            }
            await ctx.AuditAsync("policy.edit", "policy", policy_id, before, policy);
            return Results.Ok(await PolicyViewAsync(ctx, policy));
        }).Require("policies", "edit");

        // Apply the policy's assessment to every system that uses one of its controls.
        api.MapPost("/policies/{policy_id:int}/apply", async (int policy_id, Ctx ctx) =>
        {
            var policy = await ctx.RowAsync<Policy>(policy_id, "Policy");
            if (policy.Status != "published")
            {
                throw new ApiException(409, "Publish the policy before applying it");
            }
            var covered = ctx.Db.PolicyControls.Where(p => p.PolicyId == policy_id).Select(p => p.ControlPk);
            var visible = ctx.VisibleSystems().Select(s => s.Id);
            var targets = await ctx.Db.Assessments
                .Where(a => covered.Contains(a.ControlPk) && a.InheritedFrom == null && visible.Contains(a.SystemId))
                .ToListAsync();
            foreach (var a in targets)
            {
                var previous = a.Status;
                (a.PolicyId, a.Status, a.Maturity) = (policy_id, policy.AssessmentStatus, policy.Maturity);
                (a.ReviewState, a.ApprovedBy, a.ApprovedAt) = ("draft", null, null);
                if (a.Statement.Length == 0)
                {
                    a.Statement = $"Addressed by the policy '{policy.Name}' (version {policy.CurrentVersion}).";
                }
                a.UpdatedAt = DateTimeOffset.UtcNow;
                await ctx.Db.SaveChangesAsync();
                await ctx.Compliance.AssessmentChangedAsync(previous, a, ctx.User.Id);
            }
            await ctx.AuditAsync("policy.apply", "policy", policy_id, after: new { assessments = targets.Count });
            return Results.Ok(new { updated = targets.Count, systems = targets.Select(t => t.SystemId).Distinct().Count() });
        }).Require("assessments", "create");
    }
}
