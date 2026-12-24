using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Data;

/// <summary>One control as read from a source file, before it has a database id.</summary>
public sealed record SourceControl(string ControlId, string Family, string Title, string Statement,
    string Guidance, string? ParentControlId, bool Withdrawn, string OscalId = "");

/// <summary>
/// Framework import.
///
/// NIST SP 800-53 Rev. 5 comes from the official OSCAL files in usnistgov/oscal-content.
/// Other frameworks come from a CSV or JSON file supplied by the user. No control text,
/// ID or mapping is ever written by hand or generated.
///
/// Run against the owner connection for the shared catalogue.
/// </summary>
public sealed partial class Catalog(AppSettings settings)
{
    private const string OscalRoot = "https://raw.githubusercontent.com/usnistgov/oscal-content/main/nist.gov/";
    private const string Base80053 = OscalRoot + "SP800-53/rev5/json/";
    private const string Catalog80053 = "NIST_SP-800-53_rev5_catalog.json";
    private const string NistSource = "NIST usnistgov/oscal-content";

    public const string CpcscKey = "cpcsc-level-1";

    /// <summary>Official CPCSC level facts, and the Level 1 control IDs and titles.</summary>
    public static readonly JsonObject Cpcsc = LoadCpcsc();

    private static JsonObject LoadCpcsc()
    {
        using var stream = typeof(Catalog).Assembly.GetManifestResourceStream("cpcsc.json")!;
        return (JsonObject)JsonNode.Parse(stream)!;
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    private async Task<JsonNode> FetchAsync(string filename, string baseUrl)
    {
        var path = Path.Combine(settings.DataDir, "oscal", filename);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var data = await Http.GetByteArrayAsync(baseUrl + filename);
            await File.WriteAllBytesAsync(path, data);
        }
        return JsonNode.Parse(await File.ReadAllTextAsync(path))!;
    }

    // ---------- OSCAL ----------

    private static string Str(JsonNode? node) => node?.GetValue<string>() ?? "";

    private static IEnumerable<JsonNode> Items(JsonNode? node, string name) =>
        node?[name] is JsonArray array ? array.Select(x => x!) : [];

    private static string Prop(JsonNode node, string name) =>
        Str(Items(node, "props").FirstOrDefault(p => Str(p["name"]) == name)?["value"]);

    /// <summary>The printed ID such as AC-2(1); falls back to the OSCAL id.</summary>
    private static string Label(JsonNode control) =>
        Items(control, "props")
            .Where(p => Str(p["name"]) == "label" && Str(p["class"]) != "zero-padded")
            .Select(p => Str(p["value"])).FirstOrDefault()
        ?? Str(control["id"]).ToUpperInvariant();

    [GeneratedRegex(@"\{\{\s*insert:\s*param,\s*([\w.\-]+)\s*\}\}")]
    private static partial Regex Placeholder();

    /// <summary>Replace OSCAL parameter placeholders with their NIST labels or choices.</summary>
    private static string Fill(string text, IReadOnlyDictionary<string, JsonNode> parameters) =>
        Placeholder().Replace(text, match =>
        {
            var name = match.Groups[1].Value;
            var parameter = parameters.GetValueOrDefault(name);
            if (parameter?["select"] is { } select)
            {
                var choices = string.Join("; ", Items(select, "choice").Select(c => Fill(Str(c), parameters)));
                return $"[Selection: {choices}]";
            }
            return $"[Assignment: {(parameter?["label"] is { } label ? Str(label) : name)}]";
        });

    private static IEnumerable<string> Prose(JsonNode part, IReadOnlyDictionary<string, JsonNode> parameters,
        int depth = 0)
    {
        var text = Str(part["prose"]);
        if (text.Length > 0)
        {
            yield return new string(' ', 2 * Math.Max(depth - 1, 0)) +
                         $"{Prop(part, "label")} {Fill(text, parameters)}".Trim();
        }
        foreach (var child in Items(part, "parts"))
        {
            foreach (var line in Prose(child, parameters, depth + 1))
            {
                yield return line;
            }
        }
    }

    private static Dictionary<string, JsonNode> WithParams(Dictionary<string, JsonNode> inherited, JsonNode control)
    {
        var all = new Dictionary<string, JsonNode>(inherited);
        foreach (var parameter in Items(control, "params"))
        {
            all[Str(parameter["id"])] = parameter;
        }
        return all;
    }

    public static List<SourceControl> ParseOscal(JsonNode catalog)
    {
        var found = new List<SourceControl>();

        void Walk(JsonNode control, string family, string? parent, Dictionary<string, JsonNode> inherited)
        {
            var parameters = WithParams(inherited, control);
            var parts = Items(control, "parts").ToList();
            string Text(string name) =>
                parts.LastOrDefault(p => Str(p["name"]) == name) is { } part
                    ? string.Join("\n", Prose(part, parameters))
                    : "";
            var label = Label(control);
            found.Add(new SourceControl(label, family, Str(control["title"]), Text("statement"), Text("guidance"),
                parent, Prop(control, "status") == "withdrawn", Str(control["id"])));
            foreach (var child in Items(control, "controls"))
            {
                Walk(child, family, label, parameters);
            }
        }

        foreach (var group in Items(catalog["catalog"], "groups"))
        {
            foreach (var control in Items(group, "controls"))
            {
                Walk(control, $"{Str(group["id"]).ToUpperInvariant()} - {Str(group["title"])}", null, []);
            }
        }
        return found;
    }

    [GeneratedRegex(@"SR-\d\d\.\d\d\.\d\d\.")]
    private static partial Regex RequirementReference();

    private static IEnumerable<string> AllProse(JsonNode part)
    {
        var text = Str(part["prose"]);
        return (text.Length > 0 ? [text] : Array.Empty<string>()).Concat(Items(part, "parts").SelectMany(AllProse));
    }

    private static string Strip(string text, string prefix) =>
        text.StartsWith(prefix, StringComparison.Ordinal) ? text[prefix.Length..] : text;

    /// <summary>OSCAL catalogs whose IDs are the printed IDs (SP 800-171, CSF).</summary>
    public static List<SourceControl> ParseRequirements(JsonNode catalog)
    {
        var found = new List<SourceControl>();

        void Walk(JsonNode control, string family, string? parent, Dictionary<string, JsonNode> inherited)
        {
            var parameters = WithParams(inherited, control);
            var parts = Items(control, "parts").ToList();
            var id = Strip(Str(control["id"]), "SP_800_171_");
            var statement = RequirementReference().Replace(string.Join("\n",
                parts.Where(p => Str(p["name"]) == "statement").SelectMany(p => Prose(p, parameters))), "");
            var guidance = string.Join("\n", parts.Where(p => Str(p["name"]) == "guidance")
                .SelectMany(AllProse).Select(x => Fill(x, parameters)));
            var title = Str(control["title"]);
            if (title == id && parent is not null) // CSF subcategories are untitled: use the category's title
            {
                title = found.First(c => c.ControlId == parent).Title;
            }
            var withdrawn = Items(control, "props")
                .Any(p => Str(p["name"]) == "status" && Str(p["value"]) == "withdrawn");
            found.Add(new SourceControl(id, family, title, statement, guidance, parent, withdrawn));
            foreach (var child in Items(control, "controls"))
            {
                Walk(child, family, id, parameters);
            }
        }

        foreach (var group in Items(catalog["catalog"], "groups"))
        {
            foreach (var control in Items(group, "controls"))
            {
                Walk(control, $"{Strip(Str(group["id"]), "SP_800_171_")} - {Str(group["title"])}", null, []);
            }
        }
        return found;
    }

    // ---------- writing ----------

    /// <summary>Returns the new framework's controls, keyed by control ID.</summary>
    public static async Task<Dictionary<string, int>> InsertFrameworkAsync(FalconDbContext db, Framework framework,
        IReadOnlyList<SourceControl> controls)
    {
        db.Frameworks.Add(framework);
        await db.SaveChangesAsync();
        var rows = controls.Select((c, i) => new Control
        {
            FrameworkId = framework.Id,
            OrgId = framework.OrgId,
            ControlId = c.ControlId,
            Family = c.Family,
            Title = c.Title,
            Statement = c.Statement,
            Guidance = c.Guidance,
            ParentControlId = string.IsNullOrEmpty(c.ParentControlId) ? null : c.ParentControlId,
            Sort = i,
            Withdrawn = c.Withdrawn,
        }).ToList();
        db.Controls.AddRange(rows);
        await db.SaveChangesAsync();
        return rows.ToDictionary(c => c.ControlId, c => c.Id);
    }

    public static async Task AddBaselineAsync(FalconDbContext db, int frameworkId, string name,
        IEnumerable<int> controlPks, int? orgId = null)
    {
        var baseline = new Baseline { FrameworkId = frameworkId, Name = name, OrgId = orgId };
        db.Baselines.Add(baseline);
        await db.SaveChangesAsync();
        db.BaselineControls.AddRange(controlPks.Distinct()
            .Select(pk => new BaselineControl { BaselineId = baseline.Id, ControlPk = pk, OrgId = orgId }));
        await db.SaveChangesAsync();
    }

    public static Task<Framework?> SharedAsync(FalconDbContext db, string key) =>
        db.Frameworks.FirstOrDefaultAsync(f => f.Key == key && f.OrgId == null);

    private static DateOnly Today => Compliance.Today;

    public async Task<int> ImportNistAsync(FalconDbContext db)
    {
        if (await SharedAsync(db, "nist-800-53") is { } existing)
        {
            return existing.Id;
        }
        var catalog = await FetchAsync(Catalog80053, Base80053);
        var controls = ParseOscal(catalog);
        var framework = new Framework
        {
            Key = "nist-800-53", Name = "NIST SP 800-53",
            Version = $"Rev. {Str(catalog["catalog"]!["metadata"]!["version"])}",
            Source = NistSource, SourceUrl = Base80053 + Catalog80053, RetrievedOn = Today,
        };
        var pks = await InsertFrameworkAsync(db, framework, controls);
        var byOscal = controls.ToDictionary(c => c.OscalId, c => pks[c.ControlId]);
        foreach (var name in new[] { "Low", "Moderate", "High", "Privacy" })
        {
            var file = $"NIST_SP-800-53_rev5_{name.ToUpperInvariant()}-baseline_profile.json";
            var profile = (await FetchAsync(file, Base80053))["profile"]!;
            var ids = Items(profile, "imports")
                .SelectMany(i => Items(i, "include-controls"))
                .SelectMany(i => Items(i, "with-ids"))
                .Select(Str);
            await AddBaselineAsync(db, framework.Id, name,
                ids.Where(byOscal.ContainsKey).Select(i => byOscal[i]));
        }
        return framework.Id;
    }

    public async Task<Dictionary<string, int>> ImportMoreNistAsync(FalconDbContext db)
    {
        var done = new Dictionary<string, int>();
        (string Key, string Name, string Version, string Folder, string File)[] more =
        [
            ("nist-800-171", "NIST SP 800-171", "Rev. 3", "SP800-171/rev3/json/", "NIST_SP800-171_rev3_catalog.json"),
            ("nist-csf", "NIST Cybersecurity Framework", "2.0", "CSF/v2.0/json/", "NIST_CSF_v2.0_catalog.json"),
        ];
        foreach (var item in more)
        {
            if (await SharedAsync(db, item.Key) is not null)
            {
                continue;
            }
            var controls = ParseRequirements(await FetchAsync(item.File, OscalRoot + item.Folder));
            await InsertFrameworkAsync(db, new Framework
            {
                Key = item.Key, Name = item.Name, Version = item.Version, Source = NistSource,
                SourceUrl = OscalRoot + item.Folder + item.File, RetrievedOn = Today,
            }, controls);
            done[item.Name] = controls.Count;
        }
        return done;
    }

    /// <summary>
    /// CPCSC Level 1: control IDs and titles only. Canada.ca does not allow commercial
    /// redistribution without written permission, so the official criteria are linked, not copied.
    /// </summary>
    public static async Task<int> ImportCpcscAsync(FalconDbContext db)
    {
        if (await SharedAsync(db, CpcscKey) is { } existing)
        {
            return existing.Id;
        }
        var url = Str(Cpcsc["level1_url"]);
        var note = $"Read the official assessment criteria for this control at {url}";
        var controls = Cpcsc["level1_controls"]!.AsArray()
            .Select(x => new SourceControl(Str(x![0]), "", Str(x[1]), note, "", null, false)).ToList();
        var framework = new Framework
        {
            Key = CpcscKey, Name = "CPCSC Level 1", Version = "ITSP.10.171",
            Source = "Government of Canada, CPCSC Level 1 criteria (IDs and titles)", SourceUrl = url,
            RetrievedOn = DateOnly.Parse(Str(Cpcsc["retrieved_on"]), System.Globalization.CultureInfo.InvariantCulture),
        };
        var pks = await InsertFrameworkAsync(db, framework, controls);
        await AddBaselineAsync(db, framework.Id, "Level 1", controls.Select(c => pks[c.ControlId]));
        return framework.Id;
    }
}
