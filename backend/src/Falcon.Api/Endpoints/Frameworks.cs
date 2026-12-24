using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

/// <summary>Framework catalog, custom frameworks and cross-framework mappings.</summary>
public static class Frameworks
{
    private const int MaxImportBytes = 5_000_000;

    private static readonly string[] CsvFields =
    [
        "control_id", "title", "family", "statement", "guidance", "parent_control_id", "withdrawn",
        "baselines", "framework", "version", "source",
    ];

    // ---------- reading an import file ----------

    private static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"')
                {
                    cell.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && cell.Length == 0)
            {
                quoted = true;
            }
            else if (c == ',')
            {
                EndCell();
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
                EndRow();
            }
            else
            {
                cell.Append(c);
            }
        }
        if (cell.Length > 0 || row.Count > 0)
        {
            EndRow();
        }
        return rows;

        void EndCell()
        {
            row.Add(cell.ToString());
            cell.Clear();
        }

        void EndRow()
        {
            EndCell();
            if (row.Count > 1 || row[0].Length > 0) // a blank line is not a record
            {
                rows.Add(row);
            }
            row = [];
        }
    }

    private static List<Dictionary<string, string>> ReadRecords(string filename, byte[] data)
    {
        if (data.Length > MaxImportBytes)
        {
            throw new ApiException(413, "Import files are limited to 5 MB");
        }
        var invalid = new ApiException(422, "The file is not valid UTF-8 CSV or JSON");
        try
        {
            var text = new UTF8Encoding(false, true).GetString(data).TrimStart('\ufeff');
            if (filename.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var node = JsonNode.Parse(text);
                var records = node is JsonObject wrapper ? wrapper["controls"] as JsonArray ?? [] : node as JsonArray;
                return records is null
                    ? throw invalid
                    : [.. records.Select(r => r!.AsObject().ToDictionary(
                        p => p.Key.Trim(), p => (p.Value?.ToString() ?? "").Trim()))];
            }
            var rows = ParseCsv(text);
            if (rows.Count == 0)
            {
                return [];
            }
            var header = rows[0].Select(h => h.Trim()).ToList();
            return [.. rows.Skip(1).Select(row => header.Select((name, i) => (name, Value: i < row.Count ? row[i].Trim() : ""))
                .GroupBy(x => x.name).ToDictionary(g => g.Key, g => g.Last().Value))];
        }
        catch (Exception e) when (e is DecoderFallbackException or JsonException or InvalidOperationException)
        {
            throw invalid;
        }
    }

    private static async Task<Dictionary<string, int>> ControlIdsAsync(Ctx ctx, int frameworkId) =>
        await ctx.Db.Controls.Where(c => c.FrameworkId == frameworkId).ToDictionaryAsync(c => c.ControlId, c => c.Id);

    public static void MapFrameworks(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api").WithTags("frameworks");

        api.MapGet("/frameworks", async (Ctx ctx) =>
        {
            var controls = await ctx.Db.Controls.GroupBy(c => c.FrameworkId)
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
            var sizes = await ctx.Db.BaselineControls.GroupBy(c => c.BaselineId)
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
            var baselines = await ctx.Db.Baselines.OrderBy(b => b.Id).ToListAsync();
            // CPCSC Level 1 is a short checklist: it must not be the default catalog in pickers.
            var found = await ctx.Db.Frameworks.OrderBy(f => f.Key == Catalog.CpcscKey).ThenBy(f => f.Id).ToListAsync();
            return Results.Ok(found.Select(f => Json.Row(f)
                .With("control_count", controls.GetValueOrDefault(f.Id))
                .With("custom", f.OrgId is not null)
                .With("baselines", new JsonArray(baselines.Where(b => b.FrameworkId == f.Id)
                    .Select(b => (JsonNode)Json.Row(b).With("size", sizes.GetValueOrDefault(b.Id))).ToArray()))));
        }).Require("frameworks");

        api.MapGet("/frameworks/{framework_id:int}/controls",
            async (int framework_id, Ctx ctx, string q = "", string family = "", int offset = 0, int limit = 50) =>
            {
                var query = ctx.Db.Controls.Where(c => c.FrameworkId == framework_id);
                if (q.Length > 0)
                {
                    var pattern = "%" + q.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
                    query = query.Where(c => EF.Functions.ILike(c.ControlId, pattern, @"\") ||
                                             EF.Functions.ILike(c.Title, pattern, @"\") ||
                                             EF.Functions.ILike(c.Statement, pattern, @"\"));
                }
                if (family.Length > 0)
                {
                    query = query.Where(c => c.Family == family);
                }
                var total = await query.CountAsync();
                var items = await query.OrderBy(c => c.Sort).Skip(Math.Max(offset, 0))
                    .Take(Math.Clamp(limit, 0, 500)).ToListAsync();
                var families = await ctx.Db.Controls.Where(c => c.FrameworkId == framework_id)
                    .GroupBy(c => c.Family).OrderBy(g => g.Min(c => c.Sort)).Select(g => g.Key).ToListAsync();
                return Results.Ok(new { total, items, families });
            }).Require("frameworks");

        // Every control with all its information. The first columns match the import format.
        api.MapGet("/frameworks/{framework_id:int}/controls.csv", async (int framework_id, Ctx ctx) =>
        {
            var framework = await ctx.RowAsync<Framework>(framework_id, "Framework");
            var membership = await (from member in ctx.Db.BaselineControls
                                    join baseline in ctx.Db.Baselines on member.BaselineId equals baseline.Id
                                    where baseline.FrameworkId == framework_id
                                    orderby baseline.Id
                                    select new { member.ControlPk, baseline.Name }).ToListAsync();
            var names = membership.ToLookup(x => x.ControlPk, x => x.Name);
            var controls = await ctx.Db.Controls.AsNoTracking().Where(c => c.FrameworkId == framework_id)
                .OrderBy(c => c.Sort).ToListAsync();
            var records = controls.Select(c => Json.Row(c)
                .With("framework", framework.Name)
                .With("version", framework.Version)
                .With("source", framework.Source)
                .With("baselines", string.Join(";", names[c.Id]))
                .With("withdrawn", c.Withdrawn ? "yes" : "")).ToList();
            await ctx.AuditAsync("framework.export", "framework", framework_id, after: new { controls = records.Count });
            var filename = Regex.Replace($"{framework.Name}-{framework.Version}", "[^A-Za-z0-9.-]+", "-").Trim('-');
            return Http.Csv(CsvFields, records, $"{filename}.csv");
        }).Require("frameworks");

        // Columns: control_id, title, statement, family, guidance, parent_control_id, baselines (a;b).
        api.MapPost("/frameworks/import", async (HttpContext http, Ctx ctx) =>
        {
            var form = await Http.ReadFormAsync(http.Request);
            var missing = new[] { "key", "name", "version", "source" }.Where(f => string.IsNullOrEmpty(form[f]))
                .Select(f => new FieldError(["body", f], "Field required")).ToList();
            var maturity = 3;
            if (!string.IsNullOrEmpty(form["target_maturity"]) &&
                (!int.TryParse(form["target_maturity"], out maturity) || maturity is < 0 or > 5))
            {
                missing.Add(new(["body", "target_maturity"], "Input should be a whole number from 0 to 5"));
            }
            if (missing.Count > 0)
            {
                throw new ValidationException(missing);
            }
            var (filename, data) = await Http.ReadFileAsync(form, "file", MaxImportBytes + 1);
            var records = ReadRecords(filename, data);
            if (records.Count == 0 || records.Any(r => r.GetValueOrDefault("control_id", "").Length == 0 ||
                                                       r.GetValueOrDefault("title", "").Length == 0))
            {
                throw new ApiException(422, "Every row needs a control_id and a title");
            }
            var controls = records.Select(r => new SourceControl(
                r["control_id"], r.GetValueOrDefault("family", ""), r["title"], r.GetValueOrDefault("statement", ""),
                r.GetValueOrDefault("guidance", ""), r.GetValueOrDefault("parent_control_id"),
                r.GetValueOrDefault("withdrawn", "").ToLowerInvariant() is not ("" or "false" or "no" or "0"))).ToList();
            var framework = new Framework
            {
                OrgId = ctx.OrgId, Key = form["key"].ToString(), Name = form["name"].ToString(),
                Version = form["version"].ToString(), Source = form["source"].ToString(),
                SourceUrl = form["source_url"].ToString(), RetrievedOn = Compliance.Today, TargetMaturity = maturity,
            };
            var levels = new Dictionary<string, List<int>>();
            try
            {
                var pks = await Catalog.InsertFrameworkAsync(ctx.Db, framework, controls);
                foreach (var record in records)
                {
                    foreach (var level in record.GetValueOrDefault("baselines", "")
                                 .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (!levels.TryGetValue(level, out var members))
                        {
                            levels[level] = members = [];
                        }
                        members.Add(pks[record["control_id"]]);
                    }
                }
            }
            catch (Exception e) when (Lookups.IsConflict(e) || e is ArgumentException)
            {
                throw new ApiException(409, "That framework version exists, or the file repeats a control_id");
            }
            foreach (var (level, members) in levels)
            {
                await Catalog.AddBaselineAsync(ctx.Db, framework.Id, level, members, ctx.OrgId);
            }
            await ctx.AuditAsync("framework.import", "framework", framework.Id,
                after: new { name = framework.Name, controls = records.Count });
            return Results.Json(new { id = framework.Id, controls = records.Count, baselines = levels.Keys },
                statusCode: 201);
        }).Require("frameworks", "create");

        api.MapPost("/frameworks", async (HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var framework = new Framework
            {
                Key = body.Str("key", min: 1, max: 60),
                Name = body.Str("name", min: 1, max: 150),
                Version = body.Str("version", min: 1, max: 40),
                Source = body.Str("source", ""),
                TargetMaturity = body.Int("target_maturity", 0, 5, 3),
            };
            body.Check();
            framework.OrgId = ctx.OrgId;
            ctx.Db.Frameworks.Add(framework);
            try
            {
                await ctx.Db.SaveChangesAsync();
            }
            catch (DbUpdateException e) when (Lookups.IsConflict(e))
            {
                throw new ApiException(409, "That framework version exists");
            }
            await ctx.AuditAsync("framework.create", "framework", framework.Id, after: framework);
            return Results.Json(framework, Json.Options, statusCode: 201);
        }).Require("frameworks", "create");

        api.MapPost("/frameworks/{framework_id:int}/controls", async (int framework_id, HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var control = new Control
            {
                ControlId = body.Str("control_id", min: 1, max: 60),
                Title = body.Str("title", min: 1, max: 300),
                Family = body.Str("family", ""),
                Statement = body.Str("statement", ""),
            };
            body.Check();
            if ((await ctx.RowAsync<Framework>(framework_id, "Framework")).OrgId is null)
            {
                throw new ApiException(403, "Shared frameworks cannot be changed");
            }
            var last = await ctx.Db.Controls.Where(c => c.FrameworkId == framework_id).MaxAsync(c => (int?)c.Sort) ?? -1;
            (control.OrgId, control.FrameworkId, control.Sort) = (ctx.OrgId, framework_id, last + 1);
            ctx.Db.Controls.Add(control);
            try
            {
                await ctx.Db.SaveChangesAsync();
            }
            catch (DbUpdateException e) when (Lookups.IsConflict(e))
            {
                throw new ApiException(409, "That control ID exists in this framework");
            }
            await ctx.AuditAsync("control.create", "control", control.Id, after: control);
            return Results.Json(control, Json.Options, statusCode: 201);
        }).Require("frameworks", "create");

        api.MapDelete("/frameworks/{framework_id:int}", async (int framework_id, Ctx ctx) =>
        {
            var framework = await ctx.RowAsync<Framework>(framework_id, "Framework");
            if (framework.OrgId is null)
            {
                throw new ApiException(403, "Shared frameworks cannot be deleted");
            }
            var before = Json.Row(framework);
            try
            {
                await ctx.Db.Frameworks.Where(f => f.Id == framework_id).ExecuteDeleteAsync();
            }
            catch (Exception e) when (Lookups.IsConflict(e))
            {
                throw new ApiException(409, "A system or policy still uses this framework");
            }
            await ctx.AuditAsync("framework.delete", "framework", framework_id, before);
            return Results.NoContent();
        }).Require("frameworks", "delete");

        MapMappings(api);
    }

    // ---------- mappings ----------

    private static void MapMappings(IEndpointRouteBuilder api)
    {
        api.MapGet("/mappings", async (Ctx ctx, int? control_pk) =>
        {
            var query = from m in ctx.Db.Mappings
                        join s in ctx.Db.Controls on m.SourceControl equals s.Id
                        join t in ctx.Db.Controls on m.TargetControl equals t.Id
                        select new { m, s, t };
            if (control_pk is { } pk and > 0)
            {
                query = query.Where(x => x.m.SourceControl == pk || x.m.TargetControl == pk);
            }
            var found = await query.OrderBy(x => x.m.Id).Take(2000).ToListAsync();
            return Results.Ok(found.Select(x => Json.Row(x.m)
                .With("source_id", x.s.ControlId).With("target_id", x.t.ControlId)
                .With("source_title", x.s.Title).With("target_title", x.t.Title)));
        }).Require("frameworks");

        api.MapPost("/mappings", async (HttpContext http, Ctx ctx) =>
        {
            var body = await Body.ReadAsync(http.Request);
            var mapping = new Mapping
            {
                SourceControl = body.Int("source_control"),
                TargetControl = body.Int("target_control"),
                Relation = body.Str("relation", "related"),
                SourceNote = body.Str("source_note", ""),
            };
            body.Check();
            await ctx.RowAsync<Control>(mapping.SourceControl, "Control");
            await ctx.RowAsync<Control>(mapping.TargetControl, "Control");
            mapping.OrgId = ctx.OrgId;
            ctx.Db.Mappings.Add(mapping);
            try
            {
                await ctx.Db.SaveChangesAsync();
            }
            catch (DbUpdateException e) when (Lookups.IsConflict(e))
            {
                throw new ApiException(409, "That mapping exists");
            }
            await ctx.AuditAsync("mapping.create", "mapping", mapping.Id, after: mapping);
            return Results.Json(mapping, Json.Options, statusCode: 201);
        }).Require("frameworks", "create");

        // Columns: source_id, target_id, relation (equivalent/related), source_note.
        api.MapPost("/mappings/import", async (HttpContext http, Ctx ctx) =>
        {
            var form = await Http.ReadFormAsync(http.Request);
            if (!int.TryParse(form["source_framework"], out var sourceFramework))
            {
                throw new ValidationException([new(["body", "source_framework"], "Field required")]);
            }
            if (!int.TryParse(form["target_framework"], out var targetFramework))
            {
                throw new ValidationException([new(["body", "target_framework"], "Field required")]);
            }
            var (filename, data) = await Http.ReadFileAsync(form, "file", MaxImportBytes + 1);
            var source = await ControlIdsAsync(ctx, sourceFramework);
            var target = await ControlIdsAsync(ctx, targetFramework);
            var have = (await ctx.Db.Mappings.Select(m => new { m.SourceControl, m.TargetControl }).ToListAsync())
                .Select(m => (m.SourceControl, m.TargetControl)).ToHashSet();
            var added = 0;
            var unknown = new List<string>();
            foreach (var record in ReadRecords(filename, data))
            {
                var from = record.GetValueOrDefault("source_id", "");
                var to = record.GetValueOrDefault("target_id", "");
                if (!source.TryGetValue(from, out var sourcePk) || !target.TryGetValue(to, out var targetPk))
                {
                    unknown.Add($"{from} -> {to}");
                }
                else if (have.Add((sourcePk, targetPk)))
                {
                    var relation = record.GetValueOrDefault("relation", "");
                    ctx.Db.Mappings.Add(new Mapping
                    {
                        OrgId = ctx.OrgId, SourceControl = sourcePk, TargetControl = targetPk,
                        Relation = relation.Length > 0 ? relation : "related",
                        SourceNote = record.GetValueOrDefault("source_note", ""),
                    });
                    added++;
                }
            }
            await ctx.Db.SaveChangesAsync();
            await ctx.AuditAsync("mapping.import", "mapping", after: new { added, unknown = unknown.Count });
            return Results.Json(new { added, unknown = unknown.Take(100) }, statusCode: 201);
        }).Require("frameworks", "create");
    }
}
