using System.Text.Json.Nodes;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

/// <summary>Systems, control selection, assessments, evidence, inheritance and authorization.</summary>
public static class Systems
{
    private static readonly string[] Stages = ["scope", "assess", "review", "authorize", "authorized"];

    private static readonly string[] PoamFields =
    [
        "control_id", "title", "status", "weakness", "action", "responsible", "due_date", "progress", "resources",
    ];

    private static async Task<IResult> SystemResult(Ctx ctx, SystemRecord system, int status = 200) =>
        Results.Json((await Views.SystemAsync(ctx, system)).ToJson(), statusCode: status);

    private static async Task CheckRefsAsync(Ctx ctx, int? ownerId = null, int? frameworkId = null, int? baselineId = null)
    {
        if (ownerId is { } owner and not 0)
        {
            await ctx.RowAsync<User>(owner, "Owner");
        }
        if (frameworkId is { } framework and not 0)
        {
            await ctx.RowAsync<Framework>(framework, "Framework");
        }
        if (baselineId is { } baseline and not 0 &&
            (await ctx.RowAsync<Baseline>(baseline, "Baseline")).FrameworkId != frameworkId)
        {
            throw new ApiException(422, "That baseline belongs to another framework");
        }
    }

    private static Task<List<int>> BaselineMembersAsync(Ctx ctx, int baselineId) =>
        ctx.Db.BaselineControls.Where(b => b.BaselineId == baselineId).Select(b => b.ControlPk).ToListAsync();

    private static Task IndexSystemAsync(Ctx ctx, SystemRecord s) =>
        Search.IndexAsync(ctx.Db, ctx.OrgId, "system", s.Id, s.Name, $"{s.Name}. {s.Description} {s.Scope}", s.Id);

    public static void MapSystems(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api").WithTags("systems");
        MapRecords(api);
        MapAssessments(api);
        MapEvidence(api);
        MapLifecycle(api);
        MapDocuments(api);
    }

    private static void MapRecords(IEndpointRouteBuilder api)
    {
        api.MapGet("/systems", async (Ctx ctx) =>
            Results.Ok((await Views.SystemsAsync(ctx)).Select(v => v.ToJson()))).Require("systems");

        api.MapPost("/systems", async (HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var system = new SystemRecord
            {
                Name = body.Str("name", min: 1, max: 150),
                Description = body.Str("description", ""),
                Scope = body.Str("scope", ""),
                OwnerId = body.IntOpt("owner_id"),
                FrameworkId = body.Int("framework_id"),
                BaselineId = body.IntOpt("baseline_id"),
                Attributes = body.StrList("attributes"),
                IsCommonService = body.Bool("is_common_service"),
            };
            body.Check();
            await CheckRefsAsync(ctx, system.OwnerId, system.FrameworkId, system.BaselineId);
            system.OrgId = ctx.OrgId;
            ctx.Db.Systems.Add(system);
            await ctx.Db.SaveChangesAsync();
            if (system.BaselineId is { } baseline)
            {
                await ctx.Compliance.CreateAssessmentsAsync(system, await BaselineMembersAsync(ctx, baseline));
            }
            await IndexSystemAsync(ctx, system);
            await ctx.AuditAsync("system.create", "system", system.Id, after: system);
            return await SystemResult(ctx, system, 201);
        }).Require("systems", "create");

        api.MapGet("/systems/{system_id:int}", async (int system_id, Ctx ctx) =>
            await SystemResult(ctx, await ctx.SystemAsync(system_id))).Require("systems");

        api.MapPatch("/systems/{system_id:int}", async (int system_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var name = body.StrOpt("name", min: 1, max: 150);
            var description = body.StrOpt("description");
            var scope = body.StrOpt("scope");
            var ownerId = body.IntOpt("owner_id");
            var attributes = body.StrListOpt("attributes");
            var common = body.BoolOpt("is_common_service");
            body.Check();
            var system = await ctx.SystemAsync(system_id);
            var before = Json.Row(system);
            await CheckRefsAsync(ctx, ownerId);
            system.Name = name ?? system.Name;
            system.Description = description ?? system.Description;
            system.Scope = scope ?? system.Scope;
            system.OwnerId = ownerId ?? system.OwnerId;
            system.Attributes = attributes ?? system.Attributes;
            system.IsCommonService = common ?? system.IsCommonService;
            await ctx.Db.SaveChangesAsync();
            await IndexSystemAsync(ctx, system);
            await ctx.AuditAsync("system.edit", "system", system_id, before, system);
            return await SystemResult(ctx, system);
        }).Require("systems", "edit");

        api.MapDelete("/systems/{system_id:int}", async (int system_id, Ctx ctx) =>
        {
            var system = await ctx.SystemAsync(system_id);
            var before = Json.Row(system);
            try
            {
                await ctx.Db.Systems.Where(s => s.Id == system_id).ExecuteDeleteAsync();
            }
            catch (Exception e) when (Lookups.IsConflict(e))
            {
                throw new ApiException(409, "Other systems inherit from this service, or tasks still link to it");
            }
            ctx.Db.Entry(system).State = EntityState.Detached;
            await Search.DropAsync(ctx.Db, "system", system_id);
            await ctx.Compliance.TakeSnapshotAsync(ctx.OrgId);
            await ctx.AuditAsync("system.delete", "system", system_id, before);
            return Results.NoContent();
        }).Require("systems", "delete");

        api.MapPost("/systems/{system_id:int}/controls", async (int system_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var baselineId = body.IntOpt("baseline_id");
            var controlIds = body.StrList("control_ids");
            body.Check();
            var system = await ctx.SystemAsync(system_id);
            var pks = new List<int>();
            if (baselineId is { } baseline and not 0)
            {
                await CheckRefsAsync(ctx, frameworkId: system.FrameworkId, baselineId: baseline);
                pks = await BaselineMembersAsync(ctx, baseline);
            }
            if (controlIds.Length > 0)
            {
                var found = await ctx.Db.Controls
                    .Where(c => c.FrameworkId == system.FrameworkId && controlIds.Contains(c.ControlId))
                    .ToDictionaryAsync(c => c.ControlId, c => c.Id);
                var unknown = controlIds.Except(found.Keys).Order(StringComparer.Ordinal).ToList();
                if (unknown.Count > 0)
                {
                    throw new ApiException(422, $"Unknown control IDs: {string.Join(", ", unknown)}");
                }
                pks.AddRange(found.Values);
            }
            var added = await ctx.Compliance.CreateAssessmentsAsync(system, pks);
            await ctx.AuditAsync("system.select_controls", "system", system_id, after: new { added });
            return Results.Ok(new { added });
        }).Require("systems", "edit");

        api.MapGet("/systems/{system_id:int}/assessments", async (int system_id, Ctx ctx) =>
        {
            await ctx.SystemAsync(system_id);
            return Results.Ok((await Views.AssessmentsAsync(ctx, system_id)).Select(r => r.Json));
        }).Require("assessments");
    }

    // ---------- assessments ----------

    public static async Task<Assessment> EditableAsync(Ctx ctx, int assessmentId)
    {
        var assessment = await ctx.RowAsync<Assessment>(assessmentId, "Assessment");
        return assessment.InheritedFrom is null
            ? assessment
            : throw new ApiException(409, "This control is inherited. Change it on the shared service.");
    }

    private static async Task<IResult> ReviewStepAsync(Ctx ctx, Assessment assessment, string expected,
        Action<Assessment> change, string action)
    {
        if (assessment.ReviewState != expected)
        {
            throw new ApiException(409, $"The assessment must be in state '{expected}'");
        }
        var before = Json.Row(assessment);
        var status = assessment.Status;
        change(assessment);
        assessment.UpdatedAt = DateTimeOffset.UtcNow;
        await ctx.Db.SaveChangesAsync();
        await ctx.Compliance.AssessmentChangedAsync(status, assessment, ctx.User.Id);
        await ctx.AuditAsync(action, "assessment", assessment.Id, before, assessment);
        return Results.Ok(assessment);
    }

    private static void MapAssessments(IEndpointRouteBuilder api)
    {
        api.MapGet("/assessments/{assessment_id:int}", async (int assessment_id, Ctx ctx) =>
        {
            var a = await ctx.RowAsync<Assessment>(assessment_id, "Assessment");
            var system = await ctx.SystemAsync(a.SystemId);
            var siblings = await Views.AssessmentsAsync(ctx, system.Id);
            var at = siblings.FindIndex(r => r.Assessment.Id == assessment_id);
            var names = await ctx.NamesAsync();
            string Name(int? id) => id is { } user ? names.GetValueOrDefault(user, "") : "";

            var evidence = await ctx.Db.Evidence.Where(e => e.AssessmentId == assessment_id).OrderBy(e => e.Id)
                .ToListAsync();
            var comments = await ctx.Db.Comments.Where(c => c.AssessmentId == assessment_id).OrderBy(c => c.Id)
                .ToListAsync();
            var history = await ctx.Db.AssessmentHistory.Where(h => h.AssessmentId == assessment_id)
                .OrderByDescending(h => h.Id).ToListAsync();
            var profile = (await Views.SystemAsync(ctx, system)).Profile;

            static JsonArray List(IEnumerable<JsonObject> rows) => new(rows.Cast<JsonNode>().ToArray());

            return Results.Ok(siblings[at].Json
                .With("system", new { id = system.Id, name = system.Name, profile })
                .With("control", siblings[at].Control)
                .With("previous_id", at > 0 ? siblings[at - 1].Assessment.Id : null)
                .With("next_id", at + 1 < siblings.Count ? siblings[at + 1].Assessment.Id : null)
                .With("gap", a.Maturity is { } maturity ? a.TargetMaturity - maturity : null)
                .With("evidence", List(evidence.Select(e => Json.Row(e).With("uploaded_by_name", Name(e.UploadedBy)))))
                .With("comments", List(comments.Select(c => Json.Row(c).With("user", Name(c.UserId)))))
                .With("history", List(history.Select(h => Json.Row(h).With("user", Name(h.UserId))))));
        }).Require("assessments");

        api.MapPatch("/assessments/{assessment_id:int}", async (int assessment_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var status = body.StrOpt("status", pattern: "^(incomplete|compliant|deficient|not_applicable)$");
            var maturity = body.IntOpt("maturity", 0, 5);
            var target = body.IntOpt("target_maturity", 0, 5);
            var priority = body.BoolOpt("priority");
            var ownerId = body.IntOpt("owner_id");
            var statement = body.StrOpt("statement", max: 20000);
            body.Check();
            var a = await EditableAsync(ctx, assessment_id);
            await CheckRefsAsync(ctx, ownerId);
            var before = Json.Row(a);
            var (previousStatus, previousMaturity, previousStatement) = (a.Status, a.Maturity, a.Statement);

            a.Status = status ?? a.Status;
            // Sending null clears a maturity or an owner; for the other fields it changes nothing.
            a.Maturity = body.Has("maturity") ? maturity : a.Maturity;
            a.TargetMaturity = target ?? a.TargetMaturity;
            a.Priority = priority ?? a.Priority;
            a.OwnerId = body.Has("owner_id") ? ownerId : a.OwnerId;
            a.Statement = statement ?? a.Statement;
            if (a.Status is "compliant" or "not_applicable" && a.Statement.Trim().Length == 0)
            {
                throw new ApiException(422, "Write an implementation statement (or justification) first");
            }
            // Any real change to an approved or submitted assessment needs a new review.
            if (a.Status != previousStatus || a.Maturity != previousMaturity || a.Statement != previousStatement)
            {
                (a.ReviewState, a.ApprovedBy, a.ApprovedAt) = ("draft", null, null);
            }
            a.UpdatedAt = DateTimeOffset.UtcNow;
            await ctx.Db.SaveChangesAsync();
            await ctx.Compliance.AssessmentChangedAsync(previousStatus, a, ctx.User.Id);
            await Search.IndexAssessmentAsync(ctx.Db, a);
            await ctx.AuditAsync("assessment.edit", "assessment", assessment_id, before, a);
            return Results.Ok(a);
        }).Require("assessments", "edit");

        api.MapPost("/assessments/{assessment_id:int}/submit", async (int assessment_id, Ctx ctx) =>
        {
            var a = await EditableAsync(ctx, assessment_id);
            if (a.Status == "incomplete")
            {
                throw new ApiException(422, "Assess the control before submitting it");
            }
            return await ReviewStepAsync(ctx, a, "draft", x => x.ReviewState = "in_review", "assessment.submit");
        }).Require("assessments", "edit");

        // Approving needs assessments:create, which Control Owners do not have.
        api.MapPost("/assessments/{assessment_id:int}/approve", async (int assessment_id, Ctx ctx) =>
        {
            var a = await EditableAsync(ctx, assessment_id);
            if (ctx.Org!.Workflow.GetValueOrDefault("separation_of_duties") && a.OwnerId == ctx.User.Id)
            {
                throw new ApiException(403, "Separation of duties: another person must approve your own control");
            }
            return await ReviewStepAsync(ctx, a, "in_review", x =>
            {
                (x.ReviewState, x.ApprovedBy, x.ApprovedAt) = ("approved", ctx.User.Id, DateTimeOffset.UtcNow);
            }, "assessment.approve");
        }).Require("assessments", "create");

        api.MapPost("/assessments/{assessment_id:int}/reject", async (int assessment_id, Ctx ctx) =>
        {
            var a = await EditableAsync(ctx, assessment_id);
            var result = await ReviewStepAsync(ctx, a, "in_review", x => x.ReviewState = "draft", "assessment.reject");
            await ctx.Compliance.NotifyAsync(ctx.OrgId, a.OwnerId, "An assessment was returned to you",
                $"/app/assessments/{assessment_id}");
            return result;
        }).Require("assessments", "create");

        api.MapPost("/assessments/{assessment_id:int}/comments", async (int assessment_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var text = body.Str("body", min: 1, max: 5000);
            body.Check();
            await ctx.RowAsync<Assessment>(assessment_id, "Assessment");
            var comment = new Comment
            {
                OrgId = ctx.OrgId, AssessmentId = assessment_id, UserId = ctx.User.Id, Body = text,
            };
            ctx.Db.Comments.Add(comment);
            await ctx.Db.SaveChangesAsync();
            return Results.Json(comment, Json.Options, statusCode: 201);
        }).Require("assessments", "edit");
    }

    // ---------- evidence ----------

    private static async Task<(Evidence Evidence, Assessment Assessment)> FindEvidenceAsync(Ctx ctx, int evidenceId)
    {
        var evidence = await ctx.RowAsync<Evidence>(evidenceId, "Evidence");
        return (evidence, await ctx.RowAsync<Assessment>(evidence.AssessmentId, "Evidence"));
    }

    private static void MapEvidence(IEndpointRouteBuilder api)
    {
        api.MapPost("/assessments/{assessment_id:int}/evidence",
            async (int assessment_id, HttpContext http, Ctx ctx, EvidenceFiles files, AppSettings settings) =>
            {
                var a = await EditableAsync(ctx, assessment_id);
                var form = await Http.ReadFormAsync(http.Request);
                var (name, data) = await Http.ReadFileAsync(form, "file", (settings.MaxUploadMb + 1) * 1024 * 1024);
                var row = await files.StoreAsync(ctx.Db, ctx.OrgId, a, name.Length > 0 ? name : "file", data,
                    ctx.User.Id);
                await ctx.AuditAsync("evidence.upload", "evidence", row.Id,
                    after: new { filename = row.Filename, sha256 = row.Sha256, assessment_id });
                return Results.Json(new { id = row.Id, filename = row.Filename, size = row.Size, sha256 = row.Sha256 },
                    statusCode: 201);
            }).Require("evidence", "create");

        api.MapGet("/evidence/{evidence_id:int}/download", async (int evidence_id, Ctx ctx, Storage storage) =>
        {
            var (evidence, _) = await FindEvidenceAsync(ctx, evidence_id);
            await ctx.AuditAsync("evidence.download", "evidence", evidence_id);
            return Results.File(await storage.LoadAsync(evidence.StorageKey), evidence.ContentType, evidence.Filename);
        }).Require("evidence");

        api.MapDelete("/evidence/{evidence_id:int}", async (int evidence_id, Ctx ctx, Storage storage) =>
        {
            var (evidence, a) = await FindEvidenceAsync(ctx, evidence_id);
            ctx.Db.Evidence.Remove(evidence);
            await ctx.Db.SaveChangesAsync();
            await Search.DropAsync(ctx.Db, "evidence", evidence_id);
            if (!await ctx.Db.Evidence.AnyAsync(e => e.StorageKey == evidence.StorageKey))
            {
                storage.Delete(evidence.StorageKey); // a migrated system may share the same file
            }
            var remaining = await ctx.Db.Evidence.AnyAsync(e => e.AssessmentId == a.Id);
            // Continuous status: compliance that rested on removed evidence is no longer proven.
            if (!remaining && a.Status == "compliant")
            {
                (a.Status, a.ReviewState, a.ApprovedBy, a.ApprovedAt) = ("incomplete", "draft", null, null);
                a.UpdatedAt = DateTimeOffset.UtcNow;
                await ctx.Db.SaveChangesAsync();
                await ctx.Compliance.AssessmentChangedAsync("compliant", a, ctx.User.Id);
                await ctx.Compliance.NotifyAsync(ctx.OrgId, a.OwnerId, "A control lost its last evidence",
                    $"/app/assessments/{a.Id}");
            }
            await ctx.AuditAsync("evidence.delete", "evidence", evidence_id, new { filename = evidence.Filename });
            return Results.NoContent();
        }).Require("evidence", "delete");
    }

    // ---------- common services, authorization lifecycle, moving to another framework ----------

    /// <summary>Why the system cannot move to its next stage (gates follow the organization's workflow).</summary>
    private static async Task<List<string>> BlockersAsync(Ctx ctx, SystemRecord system)
    {
        var found = new List<string>();
        var flow = ctx.Org!.Workflow;
        var records = await Views.AssessmentsAsync(ctx, system.Id);
        if (system.Stage == "scope")
        {
            if (system.Scope.Trim().Length == 0)
            {
                found.Add("Describe the scope");
            }
            if (system.OwnerId is null)
            {
                found.Add("Assign an owner");
            }
            if (records.Count == 0)
            {
                found.Add("Select controls");
            }
        }
        else if (system.Stage == "assess" && flow.GetValueOrDefault("require_all_assessed"))
        {
            var open = records.Count(r => r.Assessment.Status == "incomplete");
            if (open > 0)
            {
                found.Add($"{open} controls are still incomplete");
            }
        }
        else if (system.Stage is "review" or "authorize" && flow.GetValueOrDefault("require_all_approved"))
        {
            var open = records.Count(r => r.Assessment.ReviewState != "approved");
            if (open > 0)
            {
                found.Add($"{open} controls are not approved");
            }
        }
        return found;
    }

    private static void MapLifecycle(IEndpointRouteBuilder api)
    {
        api.MapPost("/systems/{system_id:int}/inherit", async (int system_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var serviceId = body.Int("service_id");
            body.Check();
            var system = await ctx.SystemAsync(system_id);
            var service = await ctx.SystemAsync(serviceId);
            if (!service.IsCommonService || service.Id == system_id || system.IsCommonService)
            {
                throw new ApiException(422, "Inherit from a shared service into an ordinary system");
            }
            var done = await ctx.Compliance.InheritAsync(system, service, ctx.User.Id);
            await ctx.AuditAsync("system.inherit", "system", system_id,
                after: new { service_id = serviceId, controls = done });
            return Results.Ok(new { inherited = done });
        }).Require("systems", "edit");

        api.MapGet("/systems/{system_id:int}/workflow", async (int system_id, Ctx ctx) =>
        {
            var system = await ctx.SystemAsync(system_id);
            var blockers = system.Stage == "authorized" ? [] : await BlockersAsync(ctx, system);
            return Results.Ok(new { stages = Stages, stage = system.Stage, blockers });
        }).Require("systems");

        api.MapPost("/systems/{system_id:int}/advance", async (int system_id, Ctx ctx) =>
        {
            var system = await ctx.SystemAsync(system_id);
            if (system.Stage == "authorized")
            {
                throw new ApiException(409, "Already authorized");
            }
            var problems = await BlockersAsync(ctx, system);
            if (problems.Count > 0)
            {
                throw new ApiException(422, string.Join("; ", problems));
            }
            var previous = system.Stage;
            system.Stage = Stages[Array.IndexOf(Stages, previous) + 1];
            if (system.Stage == "authorized")
            {
                (system.AuthorizedBy, system.AuthorizedAt) = (ctx.User.Id, DateTimeOffset.UtcNow);
            }
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync(system.Stage == "authorized" ? "system.authorize" : "system.advance", "system",
                system_id, new { stage = previous }, new { stage = system.Stage });
            return await SystemResult(ctx, system);
        }).Require("systems", "edit");

        api.MapPost("/systems/{system_id:int}/reopen", async (int system_id, Ctx ctx) =>
        {
            var system = await ctx.SystemAsync(system_id);
            var previous = system.Stage;
            (system.Stage, system.AuthorizedBy, system.AuthorizedAt) = ("assess", null, null);
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync("system.reopen", "system", system_id, new { stage = previous }, new { stage = "assess" });
            return await SystemResult(ctx, system);
        }).Require("systems", "edit");

        // Copy assessments and evidence across mappings into a new system and report the gaps.
        // Only an 'equivalent' mapping carries the status over; anything looser carries the
        // text and evidence but leaves the control incomplete for a person to judge.
        api.MapPost("/systems/{system_id:int}/migrate", async (int system_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var frameworkId = body.Int("framework_id");
            var name = body.Str("name", min: 1, max: 150);
            body.Check();
            var old = await ctx.SystemAsync(system_id);
            await CheckRefsAsync(ctx, frameworkId: frameworkId);
            var targets = await ctx.Db.Controls.Where(c => c.FrameworkId == frameworkId && !c.Withdrawn)
                .OrderBy(c => c.Sort).ToListAsync();
            var ids = targets.Select(t => t.Id).ToHashSet();
            var oldRows = await ctx.Db.Assessments.Where(a => a.SystemId == system_id)
                .ToDictionaryAsync(a => a.ControlPk);
            var links = new Dictionary<int, List<(Assessment Source, string Relation)>>();
            foreach (var mapping in await ctx.Db.Mappings.ToListAsync())
            {
                foreach (var (source, target) in new[]
                         {
                             (mapping.SourceControl, mapping.TargetControl),
                             (mapping.TargetControl, mapping.SourceControl),
                         })
                {
                    if (oldRows.TryGetValue(source, out var assessment) && ids.Contains(target))
                    {
                        if (!links.TryGetValue(target, out var sources))
                        {
                            links[target] = sources = [];
                        }
                        sources.Add((assessment, mapping.Relation));
                    }
                }
            }
            if (links.Count == 0)
            {
                throw new ApiException(422, "No mappings connect this system's controls to that framework. " +
                                            "Import a mapping file first.");
            }
            var created = new SystemRecord
            {
                OrgId = ctx.OrgId, Name = name, Description = old.Description, Scope = old.Scope,
                OwnerId = old.OwnerId, FrameworkId = frameworkId, Attributes = old.Attributes,
            };
            ctx.Db.Systems.Add(created);
            await ctx.Db.SaveChangesAsync();
            await ctx.Compliance.CreateAssessmentsAsync(created, targets.Select(t => t.Id));
            var fresh = await ctx.Db.Assessments.Where(a => a.SystemId == created.Id)
                .ToDictionaryAsync(a => a.ControlPk);
            var carried = 0;
            foreach (var (pk, sources) in links)
            {
                var target = fresh[pk];
                var exact = sources.Where(s => s.Relation == "equivalent").Select(s => s.Source).FirstOrDefault();
                target.Statement = string.Join("\n\n",
                    sources.Select(s => s.Source.Statement).Where(s => s.Length > 0).Distinct());
                target.Status = exact?.Status ?? "incomplete";
                target.Maturity = exact?.Maturity;
                target.UpdatedAt = DateTimeOffset.UtcNow;
                foreach (var (source, _) in sources)
                {
                    foreach (var e in await ctx.Db.Evidence.AsNoTracking().Where(e => e.AssessmentId == source.Id)
                                 .ToListAsync())
                    {
                        e.Id = 0;
                        e.AssessmentId = target.Id;
                        ctx.Db.Evidence.Add(e);
                        carried++;
                    }
                }
            }
            await ctx.Compliance.TakeSnapshotAsync(ctx.OrgId);
            var gaps = targets.Where(t => !links.ContainsKey(t.Id))
                .Select(t => new { control_id = t.ControlId, title = t.Title }).ToList();
            await ctx.AuditAsync("system.migrate", "system", created.Id, new { from = system_id },
                new { mapped = links.Count, gaps = gaps.Count, evidence = carried });
            return Results.Json(new { system_id = created.Id, mapped = links.Count, evidence_carried = carried, gaps },
                statusCode: 201);
        }).Require("systems", "create");
    }

    // ---------- documents ----------

    private static PdfTable HeaderTable(Ctx ctx, Views.SystemView view) => new(["Field", "Value"],
    [
        ["Organization", ctx.Org!.Name], ["System", view.System.Name], ["Description", view.System.Description],
        ["Scope", view.System.Scope], ["Framework", view.Framework], ["Profile", view.Profile],
        ["System owner", view.Owner], ["Stage", view.System.Stage], ["Generated", Compliance.Today],
    ], [120, 350]);

    private static void MapDocuments(IEndpointRouteBuilder api)
    {
        api.MapGet("/systems/{system_id:int}/report.pdf", async (int system_id, Ctx ctx) =>
        {
            var view = await Views.SystemAsync(ctx, await ctx.SystemAsync(system_id));
            var records = await Views.AssessmentsAsync(ctx, system_id);
            var names = await ctx.NamesAsync();
            var blocks = new List<object>
            {
                HeaderTable(ctx, view),
                "# Summary",
                new PdfTable(["Compliant", "Deficient", "Incomplete", "Not applicable"],
                    [[.. Compliance.Statuses.Select(s => (object?)view.Counts[s])]]),
                "# Control results",
                new PdfTable(["Control", "Title", "Status", "Maturity / target", "Review", "Evidence"],
                [
                    .. records.Select(r => new object?[]
                    {
                        r.Control.ControlId, r.Control.Title, r.Assessment.Status,
                        $"{r.Assessment.Maturity?.ToString() ?? "-"} / {r.Assessment.TargetMaturity}",
                        r.Assessment.ReviewState, r.Evidence,
                    }),
                ], [55, 170, 75, 70, 60, 50]),
            };
            if (ctx.Org!.IsDemo)
            {
                blocks.Insert(0, "DEMO DATA - not a real assessment.");
            }
            if (view.System.AuthorizedAt is { } authorized)
            {
                var by = view.System.AuthorizedBy is { } id ? names.GetValueOrDefault(id, "") : "";
                blocks.Add($"Authorization recorded in {ctx.Org.Name} by {by} on {authorized:yyyy-MM-dd}.");
            }
            blocks.Add("# Signatures");
            blocks.Add(new PdfTable(["Role", "Name", "Signature", "Date"],
            [
                ["System owner", view.Owner, "", ""], ["Security assessor", "", "", ""],
                ["Authorizing official", "", "", ""],
            ], [130, 140, 140, 70]));
            await ctx.AuditAsync("export.assessment_report", "system", system_id);
            return Http.Pdf(Documents.Pdf($"Security Assessment Report: {view.System.Name}", blocks),
                $"assessment-report-{system_id}.pdf");
        }).Require("reports");

        api.MapGet("/systems/{system_id:int}/ssp.pdf", async (int system_id, Ctx ctx) =>
        {
            var view = await Views.SystemAsync(ctx, await ctx.SystemAsync(system_id));
            var blocks = new List<object> { HeaderTable(ctx, view), "# Control implementation" };
            foreach (var r in await Views.AssessmentsAsync(ctx, system_id))
            {
                var source = r.Assessment.InheritedFrom is null ? "" : $" (inherited from {r.InheritedFrom})";
                blocks.Add($"# {r.Control.ControlId} {r.Control.Title}");
                blocks.Add(r.Control.Statement);
                blocks.Add($"Status: {r.Assessment.Status}{source}. Responsible: " +
                           $"{(r.Owner.Length > 0 ? r.Owner : "unassigned")}.");
                blocks.Add("Implementation: " +
                           (r.Assessment.Statement.Length > 0 ? r.Assessment.Statement : "Not yet documented."));
            }
            await ctx.AuditAsync("export.ssp", "system", system_id);
            return Http.Pdf(Documents.Pdf($"System Security Plan: {view.System.Name}", blocks), $"ssp-{system_id}.pdf");
        }).Require("reports");

        api.MapGet("/systems/{system_id:int}/poam.csv", async (int system_id, Ctx ctx) =>
        {
            await ctx.SystemAsync(system_id);
            var tasks = (await ctx.Db.Tasks.Where(t => t.AssessmentId != null).ToListAsync())
                .ToLookup(t => t.AssessmentId!.Value);
            var names = await ctx.NamesAsync();
            var records = new List<JsonObject>();
            foreach (var r in await Views.AssessmentsAsync(ctx, system_id))
            {
                if (r.Assessment.Status is "compliant" or "not_applicable")
                {
                    continue;
                }
                var linked = tasks[r.Assessment.Id].Select(t => (PlanTask?)t).DefaultIfEmpty();
                foreach (var t in linked)
                {
                    records.Add(Json.Row(new
                    {
                        ControlId = r.Control.ControlId,
                        r.Control.Title,
                        r.Assessment.Status,
                        Weakness = r.Assessment.Statement,
                        Action = t?.Title ?? "",
                        Responsible = t is null ? r.Owner
                            : t.AssigneeId is { } id ? names.GetValueOrDefault(id, "") : "",
                        DueDate = t?.DueDate.ToString("yyyy-MM-dd") ?? "",
                        Progress = t?.Status ?? "not planned",
                        Resources = t?.Resources ?? "",
                    }));
                }
            }
            await ctx.AuditAsync("export.poam", "system", system_id);
            return Http.Csv(PoamFields, records, $"poam-{system_id}.csv");
        }).Require("reports");
    }
}
