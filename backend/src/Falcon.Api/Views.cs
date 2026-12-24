using System.Text.Json.Nodes;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

/// <summary>An assessment joined with its control, as lists and documents show it.</summary>
public sealed record AssessmentRow(Assessment Assessment, Control Control, JsonObject Json, int Evidence, string Owner,
    string? InheritedFrom);

/// <summary>Read models shared by several groups of endpoints. All respect what the user may see.</summary>
public static class Views
{
    public static async Task<List<AssessmentRow>> AssessmentsAsync(Ctx ctx, int systemId)
    {
        var found = await (from a in ctx.Db.Assessments
                           join c in ctx.Db.Controls on a.ControlPk equals c.Id
                           where a.SystemId == systemId
                           orderby c.Sort
                           select new
                           {
                               a,
                               c,
                               Source = ctx.Db.Systems.Where(s => s.Id == a.InheritedFrom).Select(s => s.Name)
                                   .FirstOrDefault(),
                               Evidence = ctx.Db.Evidence.Count(e => e.AssessmentId == a.Id),
                           }).ToListAsync();
        var names = await ctx.NamesAsync();
        return found.Select(x =>
        {
            var owner = x.a.OwnerId is { } id ? names.GetValueOrDefault(id, "") : "";
            var json = Falcon.Data.Json.Row(x.a)
                .With("control_id", x.c.ControlId)
                .With("title", x.c.Title)
                .With("family", x.c.Family)
                .With("inherited_from_name", x.Source)
                .With("evidence_count", x.Evidence)
                .With("owner", owner);
            return new AssessmentRow(x.a, x.c, json, x.Evidence, owner, x.Source);
        }).ToList();
    }

    public sealed record SystemView(SystemRecord System, string Framework, string Profile, string Owner,
        Dictionary<string, int> Counts)
    {
        public JsonObject ToJson() => Falcon.Data.Json.Row(System)
            .With("framework", Framework)
            .With("profile", Profile)
            .With("owner", Owner)
            .With("counts", Counts);
    }

    public static async Task<SystemView> SystemAsync(Ctx ctx, SystemRecord system)
    {
        var framework = await ctx.Db.Frameworks.FirstAsync(f => f.Id == system.FrameworkId);
        var baseline = system.BaselineId is null
            ? null
            : await ctx.Db.Baselines.FirstOrDefaultAsync(b => b.Id == system.BaselineId);
        var owner = system.OwnerId is null
            ? ""
            : await ctx.Db.Users.Where(u => u.Id == system.OwnerId).Select(u => u.Name).FirstOrDefaultAsync() ?? "";
        var counts = await Compliance.CountsAsync(ctx.Db.Assessments.Where(a => a.SystemId == system.Id));
        return new SystemView(system, $"{framework.Name} {framework.Version}", baseline?.Name ?? "Custom selection",
            owner, counts);
    }

    public static async Task<List<SystemView>> SystemsAsync(Ctx ctx)
    {
        var found = new List<SystemView>();
        foreach (var system in await ctx.VisibleSystems().OrderBy(s => s.Name).ToListAsync())
        {
            found.Add(await SystemAsync(ctx, system));
        }
        return found;
    }

    /// <summary>Risks with no system, or a system this user may see; worst first.</summary>
    public static async Task<List<(Risk Risk, JsonObject Json)>> RisksAsync(Ctx ctx)
    {
        var visible = ctx.VisibleSystems().Select(s => (int?)s.Id);
        var risks = await ctx.Db.Risks.Where(r => r.SystemId == null || visible.Contains(r.SystemId)).ToListAsync();
        var names = await ctx.NamesAsync();
        var systems = await ctx.Db.Systems.ToDictionaryAsync(s => s.Id, s => s.Name);
        return risks
            .OrderByDescending(RiskScoring.Residual).ThenBy(r => r.Id)
            .Select(r => (r, RiskScoring.Decorate(r)
                .With("owner", r.OwnerId is { } owner ? names.GetValueOrDefault(owner, "") : "")
                .With("system", r.SystemId is { } system
                    ? systems.GetValueOrDefault(system, "Organization-wide")
                    : "Organization-wide")))
            .ToList();
    }

    public static async Task<List<Plan>> PlansAsync(Ctx ctx)
    {
        var visible = ctx.VisibleSystems().Select(s => (int?)s.Id);
        return await ctx.Db.Plans.Where(p => p.SystemId == null || visible.Contains(p.SystemId))
            .OrderBy(p => p.Id).ToListAsync();
    }

    public sealed record PlanView(JsonObject Json, List<JsonObject> Tasks);

    public static async Task<PlanView> PlanAsync(Ctx ctx, Plan plan)
    {
        var names = await ctx.NamesAsync();
        var tasks = await ctx.Db.Tasks.Where(t => t.PlanId == plan.Id)
            .OrderBy(t => t.StartDate).ThenBy(t => t.Id).ToListAsync();
        var done = tasks.Count(t => t.Status == "done");
        var overdue = tasks.Count(t => t.Status != "done" && t.DueDate < Compliance.Today);
        var rows = tasks.Select(t => Falcon.Data.Json.Row(t)
            .With("assignee", t.AssigneeId is { } id ? names.GetValueOrDefault(id, "") : "")).ToList();
        var json = Falcon.Data.Json.Row(plan)
            .With("owner", plan.OwnerId is { } owner ? names.GetValueOrDefault(owner, "") : "")
            .With("tasks", new JsonArray(rows.Select(r => r.DeepClone()).ToArray()))
            .With("progress", tasks.Count > 0 ? (int)Math.Round(100.0 * done / tasks.Count) : 0)
            .With("overdue", overdue);
        return new PlanView(json, rows);
    }

    /// <summary>True when some system is hidden from this user by attributes.</summary>
    public static async Task<bool> RestrictedAsync(Ctx ctx) =>
        await ctx.VisibleSystems().CountAsync() < await ctx.Db.Systems.CountAsync();
}
