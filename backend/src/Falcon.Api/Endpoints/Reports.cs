using System.Text.Json.Nodes;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

/// <summary>Dashboard, search, table and dashboard exports, saved report templates, CPCSC readiness.</summary>
public static class Reports
{
    private static readonly Dictionary<string, (string Feature, string[] Fields)> Datasets = new()
    {
        ["systems"] = ("systems",
            ["name", "framework", "profile", "owner", "stage", "compliant", "deficient", "incomplete"]),
        ["assessments"] = ("assessments",
        [
            "system", "control_id", "title", "status", "maturity", "target_maturity", "priority", "owner",
            "review_state", "evidence_count",
        ]),
        ["risks"] = ("risks",
        [
            "title", "system", "likelihood", "impact", "inherent_score", "residual_score", "level", "status",
            "owner", "treatment",
        ]),
        ["tasks"] = ("plans",
            ["plan", "title", "assignee", "start_date", "due_date", "status", "is_milestone", "resources"]),
    };

    private sealed record Dashboard(Dictionary<string, int> Totals, int Posture, JsonArray Trend,
        List<Views.SystemView> Systems);

    private static async Task<Dashboard> DashboardAsync(Ctx ctx)
    {
        var systems = await Views.SystemsAsync(ctx);
        var visible = ctx.VisibleSystems().Select(s => s.Id);
        var totals = await Compliance.CountsAsync(ctx.Db.Assessments.Where(a => visible.Contains(a.SystemId)));
        var scope = totals.Values.Sum() - totals["not_applicable"];
        var trend = new JsonArray();
        if (ctx.IsOrgAdmin || !await Views.RestrictedAsync(ctx))
        {
            var since = Compliance.Today.AddDays(-90);
            foreach (var snapshot in await ctx.Db.Snapshots.AsNoTracking().Where(s => s.Day >= since)
                         .OrderBy(s => s.Day).ToListAsync())
            {
                var point = new JsonObject { ["day"] = snapshot.Day.ToString("yyyy-MM-dd") };
                foreach (var (name, count) in snapshot.Data["compliance"]!.AsObject())
                {
                    point[name] = count!.DeepClone();
                }
                trend.Add(point);
            }
        }
        var posture = scope > 0 ? (int)Math.Round(100.0 * totals["compliant"] / scope) : 0;
        return new Dashboard(totals, posture, trend, systems);
    }

    private static async Task<(string[] Fields, List<JsonObject> Records)> DatasetAsync(Ctx ctx, string name)
    {
        if (!Datasets.TryGetValue(name, out var dataset))
        {
            throw new ApiException(404, "Unknown dataset");
        }
        ctx.Need(dataset.Feature, "read");
        var records = new List<JsonObject>();
        switch (name)
        {
            case "systems":
                records.AddRange((await Views.SystemsAsync(ctx)).Select(v => v.ToJson().Merge(v.Counts)));
                break;
            case "assessments":
                foreach (var system in await ctx.VisibleSystems().OrderBy(s => s.Name).ToListAsync())
                {
                    records.AddRange((await Views.AssessmentsAsync(ctx, system.Id))
                        .Select(r => r.Json.With("system", system.Name)));
                }
                break;
            case "risks":
                records.AddRange((await Views.RisksAsync(ctx)).Select(r => r.Json));
                break;
            default:
                foreach (var plan in await Views.PlansAsync(ctx))
                {
                    records.AddRange((await Views.PlanAsync(ctx, plan)).Tasks.Select(t => t.With("plan", plan.Name)));
                }
                break;
        }
        return (dataset.Fields, records);
    }

    private static string TitleCase(string text) => string.Join(' ', text.Split(' ')
        .Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));

    private static async Task<IResult> RenderAsync(Ctx ctx, string title, string[] fields, List<JsonObject> records,
        string format)
    {
        await ctx.AuditAsync("export.table", "report", title, after: new { format, rows = records.Count });
        if (format == "csv")
        {
            return Http.Csv(fields, records, $"{title}.csv");
        }
        if (format != "pdf")
        {
            throw new ApiException(422, "Format must be csv or pdf");
        }
        var table = new PdfTable([.. fields.Select(f => TitleCase(f.Replace('_', ' ')))],
            [.. records.Select(r => fields.Select(f => (object?)r[f]).ToArray())]);
        return Http.Pdf(Documents.Pdf(TitleCase(title.Replace('-', ' ')), [table], wide: true), $"{title}.pdf");
    }

    public static void MapReports(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api").WithTags("reports");

        api.MapGet("/dashboard", async (Ctx ctx) =>
        {
            var data = await DashboardAsync(ctx);
            return Results.Ok(new
            {
                totals = data.Totals, posture = data.Posture, trend = data.Trend,
                systems = data.Systems.Select(s => s.ToJson()),
            });
        }).Require("systems");

        api.MapGet("/search", async (Ctx ctx, string? q) =>
        {
            var hits = await Assistant.FindAsync(ctx, q ?? throw new ApiException(422, "q is required"), 20);
            return Results.Ok(hits.Select(h => new
            {
                source_type = h.SourceType, source_id = h.SourceId, label = h.Label,
                snippet = h.Content.Length > 240 ? h.Content[..240] : h.Content,
            }));
        }).Require("systems");

        api.MapGet("/export/{name}.{format}", async (string name, string format, Ctx ctx) =>
        {
            var (fields, records) = await DatasetAsync(ctx, name);
            return await RenderAsync(ctx, name, fields, records, format);
        }).Require("reports");

        api.MapGet("/dashboard.pdf", async (Ctx ctx) =>
        {
            var data = await DashboardAsync(ctx);
            var blocks = new List<object>
            {
                $"Overall posture: {data.Posture}% of applicable controls compliant.",
                "# Systems",
                new PdfTable(["System", "Stage", "Compliant", "Deficient", "Incomplete"],
                [
                    .. data.Systems.Select(s => new object?[]
                    {
                        s.System.Name, s.System.Stage, s.Counts["compliant"], s.Counts["deficient"],
                        s.Counts["incomplete"],
                    }),
                ]),
            };
            if (ctx.Can("risks", "read"))
            {
                var risk = await Work.RiskDashboardAsync(ctx);
                blocks.Add("# Risk");
                blocks.Add($"Cumulative residual score {risk["score"]} of a possible {risk["max_score"]}.");
                blocks.Add(new PdfTable(["Top risk", "Level", "Score", "Status"],
                [
                    .. risk["top"]!.AsArray().Select(r => new object?[]
                    {
                        r!["title"], r["level"], r["residual_score"], r["status"],
                    }),
                ]));
            }
            await ctx.AuditAsync("export.dashboard", "report", "dashboard");
            return Http.Pdf(Documents.Pdf($"{ctx.Org!.Name} - Compliance posture", blocks), "dashboard.pdf");
        }).Require("reports");

        api.MapGet("/report-datasets", (Ctx ctx) => Results.Ok(Datasets
            .Where(d => ctx.Can(d.Value.Feature, "read")).ToDictionary(d => d.Key, d => d.Value.Fields)))
            .Require("reports");

        api.MapGet("/report-templates", async (Ctx ctx) =>
            Results.Ok(await ctx.Db.ReportTemplates.OrderBy(t => t.Name).ToListAsync())).Require("reports");

        api.MapPost("/report-templates", async (HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var template = new ReportTemplate
            {
                Name = body.Str("name", min: 1, max: 100),
                Dataset = body.Str("dataset"),
                Fields = body.StrList("fields", minItems: 1, required: true),
                Filters = body.MapOpt<string>("filters") ?? [],
            };
            body.Check();
            string[] allowed = Datasets.TryGetValue(template.Dataset, out var dataset) ? dataset.Fields : [];
            if (template.Fields.Except(allowed).Any() || template.Filters.Keys.Except(allowed).Any())
            {
                throw new ApiException(422, "Unknown dataset or field");
            }
            template.OrgId = ctx.OrgId;
            ctx.Db.ReportTemplates.Add(template);
            await ctx.Db.SaveChangesAsync();
            return Results.Json(template, Json.Options, statusCode: 201);
        }).Require("reports", "create");

        api.MapDelete("/report-templates/{template_id:int}", async (int template_id, Ctx ctx) =>
        {
            ctx.Db.ReportTemplates.Remove(await ctx.RowAsync<ReportTemplate>(template_id, "Template"));
            await ctx.Db.SaveChangesAsync();
            return Results.NoContent();
        }).Require("reports", "delete");

        api.MapGet("/report-templates/{template_id:int}/run.{format}", async (int template_id, string format, Ctx ctx) =>
        {
            var template = await ctx.RowAsync<ReportTemplate>(template_id, "Template");
            var (_, records) = await DatasetAsync(ctx, template.Dataset);
            foreach (var (field, wanted) in template.Filters)
            {
                records = records.Where(r => Documents.Text(r[field])
                    .Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            return await RenderAsync(ctx, $"report-{template_id}", template.Fields, records, format);
        }).Require("reports");

        MapReadiness(api);
    }

    // ---------- CPCSC readiness: official level facts and a guided checklist per system ----------

    private static void MapReadiness(IEndpointRouteBuilder api)
    {
        api.MapGet("/readiness", async (Ctx ctx) =>
        {
            var framework = await Catalog.SharedAsync(ctx.Db, Catalog.CpcscKey);
            var baseline = framework is null
                ? null
                : await ctx.Db.Baselines.FirstOrDefaultAsync(b => b.FrameworkId == framework.Id);
            var systems = new List<object>();
            if (framework is not null)
            {
                foreach (var system in await ctx.VisibleSystems().Where(s => s.FrameworkId == framework.Id)
                             .OrderBy(s => s.Name).ToListAsync())
                {
                    systems.Add(await StepsAsync(ctx, system));
                }
            }
            var facts = new JsonObject();
            foreach (var key in new[] { "levels", "overview_url", "level1_url", "retrieved_on" })
            {
                facts[key] = Catalog.Cpcsc[key]!.DeepClone();
            }
            return Results.Ok(facts
                .With("framework_id", framework?.Id)
                .With("baseline_id", baseline?.Id)
                .With("systems", systems));
        }).Require("assessments");
    }

    private static async Task<object> StepsAsync(Ctx ctx, SystemRecord system)
    {
        var records = await Views.AssessmentsAsync(ctx, system.Id);
        var planned = (await ctx.Db.Tasks.Where(t => t.AssessmentId != null).Select(t => t.AssessmentId!.Value)
            .ToListAsync()).ToHashSet();
        var any = records.Count > 0;
        var assessed = records.All(r => r.Assessment.Status != "incomplete");
        bool Met(AssessmentRow r) => r.Assessment.Status is "compliant" or "not_applicable";
        return new
        {
            id = system.Id,
            name = system.Name,
            total = records.Count,
            met = records.Count(Met),
            steps = new
            {
                scope = system.Scope.Trim().Length > 0 && system.OwnerId is not null,
                assess = any && assessed,
                evidence = any && records.Where(r => r.Assessment.Status == "compliant").All(r =>
                               r.Evidence > 0 || r.Assessment.InheritedFrom is not null || r.Assessment.PolicyId is not null)
                           && records.Any(r => r.Assessment.Status == "compliant"),
                plan = any && assessed && records.Where(r => r.Assessment.Status == "deficient")
                    .All(r => planned.Contains(r.Assessment.Id)),
                met = any && records.All(Met),
            },
        };
    }
}
