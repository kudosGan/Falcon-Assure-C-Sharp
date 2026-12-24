using System.Text.Json.Nodes;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

/// <summary>AI features. Every answer is stored as a draft; only a person can apply it.</summary>
public static class Assistant
{
    private sealed record Target(int? AssessmentId, int? EvidenceId, int? SystemId, int[] ControlPks,
        int? SourceFramework, int? TargetFramework, string Family)
    {
        public static async Task<Target> ReadAsync(HttpContext http)
        {
            var body = await Body.ReadAsync(http.Request);
            var target = new Target(body.IntOpt("assessment_id"), body.IntOpt("evidence_id"), body.IntOpt("system_id"),
                body.IntListOpt("control_pks") ?? [], body.IntOpt("source_framework"), body.IntOpt("target_framework"),
                body.Str("family", ""));
            body.Check();
            return target;
        }
    }

    /// <summary>Search limited to what this user may read and see.</summary>
    public static async Task<List<Search.Hit>> FindAsync(Ctx ctx, string query, int limit)
    {
        (string Type, string Feature)[] sources =
        [
            ("system", "systems"), ("assessment", "assessments"), ("evidence", "evidence"),
            ("policy", "policies"), ("risk", "risks"),
        ];
        var types = sources.Where(s => ctx.Can(s.Feature, "read")).Select(s => s.Type).ToArray();
        var systems = await ctx.VisibleSystems().Select(s => s.Id).ToArrayAsync();
        return await Search.FindAsync(ctx.Db, ctx.OrgId, query, types, systems, limit);
    }

    private static Task<int> UsedThisMonthAsync(Ctx ctx)
    {
        var now = DateTimeOffset.UtcNow;
        var month = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        return ctx.Db.AiDrafts.Where(d => d.At >= month).SumAsync(d => d.TokensIn + d.TokensOut);
    }

    private static async Task<AiDraft> GenerateAsync(Ctx ctx, AiProviders providers, string feature, string instruction,
        string material, JsonObject target)
    {
        var org = ctx.Org!;
        if (!org.AiEnabled)
        {
            throw new ApiException(403, "AI features are turned off for this organization");
        }
        if (await UsedThisMonthAsync(ctx) >= org.AiTokenLimit)
        {
            throw new ApiException(429, "This month's AI token limit has been reached");
        }
        AiResult result;
        try
        {
            result = await providers.For(org).RunAsync(feature, instruction, material, ctx.User.Language);
        }
        catch (AiException e)
        {
            throw new ApiException(502, e.Message);
        }
        var draft = new AiDraft
        {
            OrgId = ctx.OrgId, UserId = ctx.User.Id, Feature = feature, Provider = result.Provider,
            Model = result.Model, PromptVersion = Prompts.Version, Target = target, Output = result.Output,
            TokensIn = result.TokensIn, TokensOut = result.TokensOut,
        };
        ctx.Db.AiDrafts.Add(draft);
        await ctx.Db.SaveChangesAsync();
        var log = new JsonObject { ["provider"] = result.Provider, ["model"] = result.Model };
        await ctx.AuditAsync($"ai.{feature}", "ai_draft", draft.Id, after: log.Merge(target.DeepClone()));
        return draft;
    }

    private static IResult Draft(AiDraft draft) => Results.Json(draft, Json.Options);

    private static string Cut(string text, int length) => text.Length > length ? text[..length] : text;

    private static async Task<string> ControlBlockAsync(Ctx ctx, int controlPk)
    {
        var c = await ctx.Db.Controls.FirstAsync(x => x.Id == controlPk);
        return $"CONTROL {c.ControlId}: {c.Title}\n{Cut(c.Statement, 3000)}";
    }

    private static async Task<List<AssessmentRow>> OpenControlsAsync(Ctx ctx, int systemId, params string[] statuses) =>
        [.. (await Views.AssessmentsAsync(ctx, systemId)).Where(r => statuses.Contains(r.Assessment.Status))];

    private static string Lines(IEnumerable<AssessmentRow> rows) => string.Join("\n", rows.Select(r =>
        $"CONTROL {r.Control.ControlId}: {r.Control.Title} [{r.Assessment.Status}] {Cut(r.Assessment.Statement, 300)}"));

    private static async Task<(Assessment Assessment, string Material)> AssessmentContextAsync(Ctx ctx, int assessmentId)
    {
        var a = await ctx.RowAsync<Assessment>(assessmentId, "Assessment");
        var system = await ctx.SystemAsync(a.SystemId);
        var statement = a.Statement.Length > 0 ? a.Statement : "(none)";
        return (a, $"{await ControlBlockAsync(ctx, a.ControlPk)}\n\nSYSTEM {system.Name}\n{system.Description}\n" +
                   $"Scope: {system.Scope}\nCurrent statement: {statement}");
    }

    public static void MapAssistant(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api/ai").WithTags("ai");

        api.MapGet("/status", async (Ctx ctx, AiProviders providers) => Results.Ok(providers.Describe(ctx.Org!)
            .With("tokens_used", await UsedThisMonthAsync(ctx))
            .With("token_limit", ctx.Org!.AiTokenLimit))).Require("ai");

        api.MapGet("/drafts", async (Ctx ctx) =>
        {
            var query = ctx.Db.AiDrafts.AsNoTracking();
            // Drafts can quote records, so ordinary users only see their own.
            if (!ctx.IsOrgAdmin)
            {
                query = query.Where(d => d.UserId == ctx.User.Id);
            }
            return Results.Ok(await query.OrderByDescending(d => d.Id).Take(100).ToListAsync());
        }).Require("ai");

        MapGeneration(api);
        MapDecisions(api);
    }

    private static void MapGeneration(IEndpointRouteBuilder api)
    {
        api.MapPost("/draft-statement", async (HttpContext http, Ctx ctx, AiProviders providers) =>
        {
            var target = await Target.ReadAsync(http);
            var (a, material) = await AssessmentContextAsync(ctx, target.AssessmentId ?? 0);
            return Draft(await GenerateAsync(ctx, providers, "draft_statement",
                "Draft a control implementation statement for this system. Mark anything you would need to know " +
                "as [to confirm].", material, new JsonObject { ["assessment_id"] = a.Id }));
        }).Require("ai", "create");

        api.MapPost("/review-evidence", async (HttpContext http, Ctx ctx, AiProviders providers) =>
        {
            var target = await Target.ReadAsync(http);
            var evidence = await ctx.RowAsync<Evidence>(target.EvidenceId ?? 0, "Evidence");
            ctx.Need("evidence", "read");
            var (_, material) = await AssessmentContextAsync(ctx, evidence.AssessmentId);
            var text = evidence.TextContent.Length > 0 ? evidence.TextContent : "(no text could be extracted from this file)";
            return Draft(await GenerateAsync(ctx, providers, "review_evidence",
                "Review the evidence against the control: what it supports, with page or section references, and " +
                "what is missing.", $"{material}\n\nEVIDENCE FILE {evidence.Filename}\n{Cut(text, 40_000)}",
                new JsonObject { ["evidence_id"] = evidence.Id, ["assessment_id"] = evidence.AssessmentId }));
        }).Require("ai", "create");

        api.MapPost("/gap-analysis", async (HttpContext http, Ctx ctx, AiProviders providers) =>
        {
            var target = await Target.ReadAsync(http);
            var system = await ctx.SystemAsync(target.SystemId ?? 0);
            var gaps = (await OpenControlsAsync(ctx, system.Id, "deficient", "incomplete"))
                .OrderBy(r => !r.Assessment.Priority).ThenBy(r => r.Assessment.Status != "deficient").ToList();
            if (gaps.Count == 0)
            {
                throw new ApiException(422, "This system has no deficient or incomplete controls");
            }
            return Draft(await GenerateAsync(ctx, providers, "gap_analysis",
                "Propose prioritized remediation tasks for these gaps.",
                $"SYSTEM {system.Name}: {system.Description}\n{Lines(gaps.Take(60))}",
                new JsonObject { ["system_id"] = system.Id }));
        }).Require("ai", "create");

        api.MapPost("/suggest-risks", async (HttpContext http, Ctx ctx, AiProviders providers) =>
        {
            var target = await Target.ReadAsync(http);
            var system = await ctx.SystemAsync(target.SystemId ?? 0);
            var weak = await OpenControlsAsync(ctx, system.Id, "deficient");
            if (weak.Count == 0)
            {
                weak = await OpenControlsAsync(ctx, system.Id, "incomplete");
            }
            if (weak.Count == 0)
            {
                throw new ApiException(422, "This system has no weak controls");
            }
            return Draft(await GenerateAsync(ctx, providers, "suggest_risks",
                "Suggest risks that follow from these weak controls. Likelihood and impact are 1 to 5.",
                $"SYSTEM {system.Name}: {system.Description}\n{Lines(weak.Take(40))}",
                new JsonObject { ["system_id"] = system.Id }));
        }).Require("ai", "create");

        api.MapPost("/draft-policy", async (HttpContext http, Ctx ctx, AiProviders providers) =>
        {
            var target = await Target.ReadAsync(http);
            if (target.ControlPks.Length == 0)
            {
                throw new ApiException(422, "Select at least one control");
            }
            var blocks = new List<string>();
            foreach (var pk in target.ControlPks.Take(30))
            {
                await ctx.RowAsync<Control>(pk, "Control");
                blocks.Add(await ControlBlockAsync(ctx, pk));
            }
            return Draft(await GenerateAsync(ctx, providers, "draft_policy",
                "Draft an organizational policy that addresses these controls.", string.Join("\n\n", blocks),
                new JsonObject { ["control_pks"] = Json.Node(target.ControlPks) }));
        }).Require("ai", "create");

        api.MapPost("/chat", async (HttpContext http, Ctx ctx, AiProviders providers) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var question = body.Str("question", min: 3, max: 2000);
            body.Check();
            var sources = await FindAsync(ctx, question, 8);
            var words = question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length > 2)
                .Select(w => w.Trim('?', ',', '.').Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_"))
                .ToArray();
            var matches = new List<Control>();
            if (words.Length > 0 && ctx.Can("frameworks", "read"))
            {
                matches = await ctx.Db.Controls.Where(c => words.Any(w => EF.Functions.ILike(c.ControlId, w)))
                    .OrderBy(c => c.Id).Take(5).ToListAsync();
            }
            var material = string.Join("\n",
                sources.Select(s => $"[{s.Label}] {s.Content}").Concat(matches.Select(m =>
                    $"[{m.ControlId} (catalog)] {m.Title}: {Cut(m.Statement, 1500)}")));
            var labels = sources.Select(s => s.Label)
                .Concat(matches.Select(m => $"{m.ControlId} (catalog)")).ToHashSet();
            var draft = await GenerateAsync(ctx, providers, "chat",
                "Answer the question using only the records below, citing their bracketed labels. If they do not " +
                $"answer it, say so.\nQuestion: {question}",
                material.Length > 0 ? material : "(no matching records)", new JsonObject { ["question"] = question });
            // Drop any citation that does not point at something we actually sent.
            var output = draft.Output.DeepClone().AsObject();
            var cited = output["citations"] as JsonArray ?? [];
            output["citations"] = new JsonArray(cited
                .Where(c => c is JsonValue value && value.TryGetValue(out string? label) && labels.Contains(label))
                .Select(c => c!.DeepClone()).ToArray());
            draft.Output = output;
            await ctx.Db.SaveChangesAsync();
            return Draft(draft);
        }).Require("ai", "create");

        api.MapPost("/suggest-mappings", async (HttpContext http, Ctx ctx, AiProviders providers) =>
        {
            var target = await Target.ReadAsync(http);
            var blocks = new List<string>();
            foreach (var (label, id) in new[] { ("SOURCE", target.SourceFramework), ("TARGET", target.TargetFramework) })
            {
                var framework = await ctx.RowAsync<Framework>(id ?? 0, "Framework");
                var query = ctx.Db.Controls.Where(c => c.FrameworkId == framework.Id && !c.Withdrawn);
                if (target.Family.Length > 0)
                {
                    var pattern = $"{target.Family}%";
                    query = query.Where(c => EF.Functions.ILike(c.Family, pattern));
                }
                var found = await query.OrderBy(c => c.Sort).Take(60).ToListAsync();
                blocks.Add($"{label} CONTROLS\n" + string.Join("\n",
                    found.Select(c => $"{c.ControlId}: {c.Title}. {Cut(c.Statement, 300)}")));
            }
            return Draft(await GenerateAsync(ctx, providers, "suggest_mappings",
                "Suggest mappings from source to target controls, using only the IDs listed.",
                string.Join("\n\n", blocks), new JsonObject
                {
                    ["source_framework"] = target.SourceFramework, ["target_framework"] = target.TargetFramework,
                }));
        }).Require("ai", "create");
    }

    // ---------- a person decides ----------

    private static async Task<AiDraft> OpenDraftAsync(Ctx ctx, int draftId)
    {
        var draft = await ctx.RowAsync<AiDraft>(draftId, "Draft");
        if (draft.UserId != ctx.User.Id && !ctx.IsOrgAdmin)
        {
            throw new ApiException(404, "Draft not found");
        }
        return draft.Outcome == "draft" ? draft : throw new ApiException(409, "This draft was already decided");
    }

    private static void MapDecisions(IEndpointRouteBuilder api)
    {
        api.MapPost("/drafts/{draft_id:int}/reject", async (int draft_id, Ctx ctx) =>
        {
            var draft = await OpenDraftAsync(ctx, draft_id);
            await ctx.AuditAsync("ai.rejected", "ai_draft", draft_id);
            draft.Outcome = "rejected";
            await ctx.Db.SaveChangesAsync();
            return Draft(draft);
        }).Require("ai", "create");

        api.MapPost("/drafts/{draft_id:int}/accept", async (int draft_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var edited = body.ObjectOpt("output"); // the person's edited version; omit to accept as drafted
            body.Check();
            var draft = await OpenDraftAsync(ctx, draft_id);
            var output = edited ?? draft.Output.AsObject();
            JsonObject applied;
            try
            {
                applied = await ApplyAsync(ctx, draft.Feature, draft.Target.AsObject(), output);
            }
            catch (Exception e) when (e is FormatException or InvalidOperationException or ValidationException)
            {
                throw new ApiException(422, "The edited draft is not in the expected shape");
            }
            var outcome = JsonNode.DeepEquals(output, draft.Output) ? "accepted" : "edited";
            (draft.Outcome, draft.Output) = (outcome, output.DeepClone());
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync($"ai.{outcome}", "ai_draft", draft_id, after: applied);
            return Results.Ok(new JsonObject { ["outcome"] = outcome }.Merge(applied));
        }).Require("ai", "create");
    }

    private static JsonNode Required(JsonNode? node, string name) =>
        (node as JsonObject)?[name] ?? throw new FormatException($"Missing {name}");

    private static string Text(JsonNode? node, string name) => Required(node, name).ToString();

    private static int Number(JsonNode? node, string name) => Required(node, name).GetValue<int>();

    private static IEnumerable<JsonNode?> List(JsonNode? node, string name) => Required(node, name).AsArray();

    private static string Cap(string text) => Cut(text, 200);

    /// <summary>Writes an accepted draft. Nothing here can change a control's compliance status.</summary>
    private static async Task<JsonObject> ApplyAsync(Ctx ctx, string feature, JsonObject target, JsonObject output)
    {
        switch (feature)
        {
            case "draft_statement":
            {
                ctx.Need("assessments", "edit");
                var a = await Systems.EditableAsync(ctx, Number(target, "assessment_id"));
                await ctx.SystemAsync(a.SystemId);
                (a.Statement, a.AiGenerated) = (Text(output, "statement"), true);
                (a.ReviewState, a.ApprovedBy, a.ApprovedAt) = ("draft", null, null);
                a.UpdatedAt = DateTimeOffset.UtcNow;
                await ctx.Db.SaveChangesAsync();
                await ctx.Compliance.AssessmentChangedAsync(a.Status, a, ctx.User.Id);
                await Search.IndexAssessmentAsync(ctx.Db, a);
                return new JsonObject { ["assessment_id"] = a.Id };
            }
            case "draft_policy":
            {
                ctx.Need("policies", "create");
                var title = Text(output, "title");
                var text = Text(output, "body");
                var pks = List(target, "control_pks").Select(x => x!.GetValue<int>()).ToList();
                var policy = new Policy
                {
                    OrgId = ctx.OrgId, Name = Cut(title, 150), OwnerId = ctx.User.Id,
                    ReviewDue = Compliance.Today.AddDays(365),
                };
                ctx.Db.Policies.Add(policy);
                await ctx.Db.SaveChangesAsync();
                await Work.AddVersionAsync(ctx, policy, text, true);
                await Work.SetControlsAsync(ctx, policy.Id, pks);
                return new JsonObject { ["policy_id"] = policy.Id };
            }
            case "suggest_risks":
            {
                ctx.Need("risks", "create");
                var system = await ctx.SystemAsync(Number(target, "system_id"));
                var ids = new JsonArray();
                foreach (var r in List(output, "risks"))
                {
                    var likelihood = Required(r, "likelihood").DeepClone();
                    var impact = Required(r, "impact").DeepClone();
                    var input = RiskInput.Read(new Body(new JsonObject
                    {
                        ["title"] = Cap(Text(r, "title")),
                        ["description"] = Text(r, "description"),
                        ["system_id"] = system.Id,
                        ["likelihood"] = likelihood,
                        ["impact"] = impact,
                        ["residual_likelihood"] = likelihood.DeepClone(),
                        ["residual_impact"] = impact.DeepClone(),
                        ["owner_id"] = system.OwnerId,
                    }));
                    var risk = input.ApplyTo(new Risk { OrgId = ctx.OrgId });
                    ctx.Db.Risks.Add(risk);
                    await Work.SaveRiskAsync(ctx, risk);
                    ids.Add(risk.Id);
                }
                return new JsonObject { ["risk_ids"] = ids };
            }
            case "gap_analysis":
            {
                ctx.Need("plans", "create");
                var system = await ctx.SystemAsync(Number(target, "system_id"));
                var byControl = (await Views.AssessmentsAsync(ctx, system.Id))
                    .ToDictionary(r => r.Control.ControlId, r => r.Assessment.Id);
                var plan = new Plan
                {
                    OrgId = ctx.OrgId, SystemId = system.Id, OwnerId = ctx.User.Id,
                    Name = $"Remediation plan - {system.Name}", Description = "Created from an AI gap analysis.",
                };
                ctx.Db.Plans.Add(plan);
                await ctx.Db.SaveChangesAsync();
                foreach (var t in List(output, "tasks"))
                {
                    var control = Text(t, "control_id");
                    var days = Text(t, "priority") switch { "high" => 30, "low" => 90, _ => 60 };
                    ctx.Db.Tasks.Add(new PlanTask
                    {
                        OrgId = ctx.OrgId, PlanId = plan.Id, Title = Cap($"{control}: {Text(t, "title")}"),
                        StartDate = Compliance.Today, DueDate = Compliance.Today.AddDays(days),
                        AssigneeId = system.OwnerId,
                        AssessmentId = byControl.TryGetValue(control, out var id) ? id : null,
                    });
                }
                await ctx.Compliance.TakeSnapshotAsync(ctx.OrgId);
                return new JsonObject { ["plan_id"] = plan.Id };
            }
            case "suggest_mappings":
            {
                ctx.Need("frameworks", "create");
                Task<Dictionary<string, int>> Ids(int framework) => ctx.Db.Controls
                    .Where(c => c.FrameworkId == framework).ToDictionaryAsync(c => c.ControlId, c => c.Id);
                var source = await Ids(Number(target, "source_framework"));
                var targets = await Ids(Number(target, "target_framework"));
                var have = (await ctx.Db.Mappings.Select(m => new { m.SourceControl, m.TargetControl }).ToListAsync())
                    .Select(m => (m.SourceControl, m.TargetControl)).ToHashSet();
                var added = 0;
                foreach (var m in List(output, "mappings"))
                {
                    if (source.TryGetValue(Text(m, "source_id"), out var from) &&
                        targets.TryGetValue(Text(m, "target_id"), out var to) && have.Add((from, to)))
                    {
                        ctx.Db.Mappings.Add(new Mapping
                        {
                            OrgId = ctx.OrgId, SourceControl = from, TargetControl = to,
                            Relation = Text(m, "relation") == "equivalent" ? "equivalent" : "related",
                            SourceNote = "AI suggestion accepted by a user",
                        });
                        added++;
                    }
                }
                await ctx.Db.SaveChangesAsync();
                return new JsonObject { ["added"] = added };
            }
            default:
                return []; // evidence reviews and chat answers are only recorded
        }
    }
}
