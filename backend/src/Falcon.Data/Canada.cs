using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ExcelDataReader;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Data;

/// <summary>
/// Canadian catalogues, downloaded from the Canadian Centre for Cyber Security at install time.
///
/// The text is not part of this repository. The terms (https://www.canada.ca/en/transparency/terms.html)
/// allow non-commercial reproduction with attribution; commercial redistribution needs prior written
/// permission. That is why importing is a separate command and never runs by itself.
///
/// Text is copied from the publications, never written or generated here. Downloads are cached in
/// .devdata/canada; delete that folder to fetch them again.
/// </summary>
public sealed partial class Canada(AppSettings settings)
{
    private const string Site = "https://cyber.gc.ca";
    private const string Guidance = Site + "/en/guidance";
    private const string Itsg33Url = Site + "/sites/default/files/cyber/publications/itsg33-ann4a-eng.xls";
    private const string P033Url = Guidance + "/cyber-security-privacy-risk-management/itsp10033";
    private const string P171Url = Guidance +
        "/protecting-specified-information-non-government-canada-systems-and-organizations-itsp10171";
    private const string MediumUrl = Guidance +
        "/cyber-security-privacy-risk-management/suggested-organizational-security-privacy-" +
        "control-activity-profile-medium-impact-itsp10033-01";
    private const string Medium = "Medium impact (ITSP.10.033-01)";

    private static readonly string[] P033Families =
        ("access-control awareness-training audit-accountability assessment-authorization-monitoring " +
         "configuration-management contingency-planning identification-authentication incident-response " +
         "maintenance media-protection physical-environmental-protection planning program-management " +
         "personnel-security personal-information-handling-transparency risk-assessment " +
         "system-services-acquisition system-communications-protection system-information-integrity " +
         "supply-chain-risk-management").Split(' ');

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(120),
        DefaultRequestHeaders = { { "User-Agent", "catalog-importer" } },
    };

    private async Task<byte[]> DownloadAsync(string url, string name)
    {
        var path = Path.Combine(settings.DataDir, "canada", name);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, await Http.GetByteArrayAsync(url));
        }
        return await File.ReadAllBytesAsync(path);
    }

    private async Task<string> PageAsync(string url, string name) =>
        Encoding.UTF8.GetString(await DownloadAsync(url, name));

    // ---------- reading HTML ----------

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    private static string Clean(string text) => Spaces().Replace(text, " ").Trim();

    private static IElement Fragment(string html) =>
        new HtmlParser().ParseDocument("<!DOCTYPE html><html><body>" + html).Body!;

    private static string Text(INode node) => Clean(node.TextContent);

    private static IEnumerable<IElement> Children(IElement node, string tag) =>
        node.Children.Where(c => c.LocalName == tag);

    private static string Marker(string style, int index) =>
        style.Contains("upr-alph") || style.Contains("upper-alpha") ? $"{(char)('A' + index % 26)}."
        : style.Contains("lwr-alph") || style.Contains("lower-alpha") ? $"{(char)('a' + index % 26)}."
        : $"{index + 1}.";

    /// <summary>The text of a fragment, one line per paragraph or list item, list markers kept.</summary>
    private static List<string> Lines(IEnumerable<INode> nodes, int depth = 0)
    {
        var output = new List<string>();
        var buffer = new StringBuilder();
        var indent = new string(' ', 2 * depth);

        void Flush()
        {
            var text = Clean(buffer.ToString());
            buffer.Clear();
            if (text.Length > 0)
            {
                output.Add(indent + text);
            }
        }

        void Visit(INode node)
        {
            if (node is IText leaf)
            {
                buffer.Append(leaf.Data);
                return;
            }
            if (node is not IElement element)
            {
                return;
            }
            if (element.LocalName is "ol" or "ul")
            {
                Flush();
                var style = $"{element.GetAttribute("class")} {element.GetAttribute("style")}";
                var index = int.TryParse(element.GetAttribute("start"), out var start) ? start - 1 : 0;
                foreach (var item in Children(element, "li"))
                {
                    var inner = Lines(item.ChildNodes, depth + 1);
                    var at = index++;
                    if (inner.Count == 0)
                    {
                        continue;
                    }
                    var marker = element.LocalName == "ol" ? Marker(style, at) : "-";
                    if (style.Contains("list-unstyled") || style.Contains("lst-none"))
                    {
                        marker = "";
                    }
                    output.Add(indent + $"{marker} {inner[0].Trim()}".Trim());
                    output.AddRange(inner.Skip(1));
                }
                return;
            }
            var block = element.LocalName is "p" or "div" or "br" or "h5" or "h6" or "tr";
            if (block)
            {
                Flush();
            }
            foreach (var child in element.ChildNodes)
            {
                Visit(child);
            }
            if (block)
            {
                Flush();
            }
        }

        foreach (var node in nodes)
        {
            Visit(node);
        }
        Flush();
        return output;
    }

    private static string Joined(string html) => string.Join("\n", Lines(Fragment(html).ChildNodes));

    /// <summary>Each heading match, with the HTML up to the next heading that ends the section.</summary>
    private static IEnumerable<(Match Heading, string Body)> Segments(string html, string heading, string stop)
    {
        var end = new Regex(stop, RegexOptions.Singleline);
        foreach (Match match in Regex.Matches(html, heading, RegexOptions.Singleline))
        {
            var from = match.Index + match.Length;
            var next = end.Match(html, from);
            yield return (match, html[from..(next.Success ? next.Index : html.Length)]);
        }
    }

    // ---------- ITSG-33 (spreadsheet of Annex 4A profiles, with the Annex 3A definitions) ----------

    public static (List<SourceControl> Controls, Dictionary<string, List<string>> Profiles) ParseItsg33(byte[] data)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var rows = new List<string[]>();
        using (var reader = ExcelReaderFactory.CreateBinaryReader(new MemoryStream(data)))
        {
            while (reader.Read())
            {
                rows.Add([.. Enumerable.Range(0, Math.Max(reader.FieldCount, 20)).Select(i =>
                    i < reader.FieldCount
                        ? (Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture) ?? "").Trim()
                        : "")]);
            }
        }

        var profiles = new (string Name, int Column)[] { ("Profile 1 (PBMM)", 16), ("Profile 3 (Secret MM)", 19) };
        var found = new List<SourceControl>();
        var chosen = profiles.ToDictionary(p => p.Name, _ => new List<string>());
        var familyNames = new Dictionary<string, string>();
        static int Number(string text) => (int)double.Parse(text, CultureInfo.InvariantCulture);

        foreach (var row in rows.Skip(4))
        {
            var (family, number, name, definition, guidance) = (row[0], row[1], row[3], row[5], row[6]);
            var enhancement = row[2].Trim('(', ')', ' ', '\t');
            if (family.Length == 0 || number.Length == 0)
            {
                continue;
            }
            var baseId = $"{family}-{Number(number)}";
            var controlId = enhancement.Length > 0 ? $"{baseId}({Number(enhancement)})" : baseId;
            var newline = definition.IndexOf('\n');
            var (first, rest) = newline < 0 ? (definition, "") : (definition[..newline], definition[(newline + 1)..]);
            var title = name;
            if (enhancement.Length > 0 && first.Contains('|')) // "PARENT | ENHANCEMENT TITLE" heads the definition
            {
                (title, definition) = (Clean(first), rest);
            }
            var withdrawn = new[] { guidance, row[14], definition }.Any(v => v.StartsWith("Withdrawn"));
            if (!familyNames.TryGetValue(family, out var familyName))
            {
                familyNames[family] = familyName = family;
            }
            found.Add(new SourceControl(controlId, familyName, Clean(title), definition.Trim(), guidance,
                enhancement.Length > 0 ? baseId : null, withdrawn));
            foreach (var (profile, column) in profiles)
            {
                if (row[column] == "X")
                {
                    chosen[profile].Add(controlId);
                }
            }
        }
        return (found, chosen);
    }

    // ---------- ITSP.10.033 (one web page per family) ----------

    [GeneratedRegex(@"<h3[^>]*>(.*?)</h3>", RegexOptions.Singleline)]
    private static partial Regex H3();

    [GeneratedRegex(@"<h5[^>]*>(.*?)</h5>", RegexOptions.Singleline)]
    private static partial Regex H5();

    [GeneratedRegex(@"^(Activity/Control|Control|Activity):\s*")]
    private static partial Regex StatementPrefix();

    [GeneratedRegex(@"^\((\d+)\)\s*(.*)")]
    private static partial Regex EnhancementNumber();

    public static List<SourceControl> ParseP033(string html, string family)
    {
        var found = new List<SourceControl>();
        const string heading = @"<h2[^>]*>\s*([A-Z]{2}-\d{2,3})\s+(.*?)</h2>";
        foreach (var (match, section) in Segments(html, heading, @"<h2|</main>"))
        {
            var controlId = match.Groups[1].Value;
            var title = Text(Fragment(match.Groups[2].Value));
            var body = section.Split("<div class=\"pull-right")[0]; // the "Top of page" link
            var parts = H3().Split(body);
            var sections = new Dictionary<string, IElement>();
            for (var i = 1; i + 1 < parts.Length; i += 2)
            {
                sections[Text(Fragment(parts[i]))] = Fragment(parts[i + 1]);
            }
            string Get(string key) =>
                sections.TryGetValue(key, out var node) ? string.Join("\n", Lines(node.ChildNodes)) : "";

            var statement = Get("Control");
            if (statement.Length == 0)
            {
                statement = Get("Activity");
            }
            if (statement.Length == 0) // some controls have "Activity/Control:" in a paragraph, not under a heading
            {
                statement = StatementPrefix().Replace(Joined(parts[0]), "");
            }
            var related = Get("Related controls and activities");
            var guidance = string.Join("\n",
                new[] { Get("Discussion"), related.Length > 0 ? $"Related: {related}" : "" }.Where(x => x.Length > 0));
            var familyName = $"{controlId[..2]} - {family}";
            found.Add(new SourceControl(controlId, familyName, title, statement, guidance, null,
                statement.StartsWith("Withdrawn")));

            if (!sections.TryGetValue("Enhancements", out var enhancements))
            {
                continue;
            }
            foreach (var item in Children(enhancements, "ul").SelectMany(block => Children(block, "li")))
            {
                var strong = item.QuerySelector("strong");
                var number = strong is null ? Match.Empty : EnhancementNumber().Match(Text(strong));
                if (!number.Success)
                {
                    continue;
                }
                List<string> statementLines = [], notes = [];
                var discussing = false;
                foreach (var entry in Children(item, "ul").SelectMany(inner => Children(inner, "li")))
                {
                    var chunk = Lines(entry.ChildNodes);
                    if (chunk.Count > 0 &&
                        (chunk[0].StartsWith("Discussion:") || chunk[0].StartsWith("Related controls")))
                    {
                        discussing = true;
                    }
                    (discussing ? notes : statementLines).AddRange(chunk);
                }
                var text = string.Join("\n", statementLines);
                found.Add(new SourceControl($"{controlId}({number.Groups[1].Value})", familyName,
                    number.Groups[2].Value, text, string.Join("\n", notes), controlId, text.StartsWith("Withdrawn")));
            }
        }
        return found;
    }

    // ---------- ITSP.10.171 (one web page) ----------

    [GeneratedRegex(@"<h3[^>]*>\s*3\.(\d+)\s+(.*?)</h3>", RegexOptions.Singleline)]
    private static partial Regex P171Families();

    [GeneratedRegex(@"^\s*</summary>")]
    private static partial Regex LeadingSummary();

    public static List<SourceControl> ParseP171(string html)
    {
        var families = new Dictionary<int, string>();
        foreach (Match m in P171Families().Matches(html))
        {
            families[int.Parse(m.Groups[1].Value)] = Text(Fragment(m.Groups[2].Value));
        }
        var found = new List<SourceControl>();
        const string heading = @"<h4[^>]*>\s*(03\.\d\d\.\d\d)\s+(.*?)</h4>";
        foreach (var (match, section) in Segments(html, heading, @"<h[234]|</main>"))
        {
            var controlId = match.Groups[1].Value;
            var title = Text(Fragment(match.Groups[2].Value));
            if (title.StartsWith("Not allocated"))
            {
                continue;
            }
            var body = LeadingSummary().Replace(section, "").Split("</details>")[0];
            var parts = H5().Split(body);
            var sections = new Dictionary<string, string>();
            for (var i = 1; i + 1 < parts.Length; i += 2)
            {
                sections[Text(Fragment(parts[i]))] = Joined(parts[i + 1]);
            }
            var number = int.Parse(controlId.Split('.')[1]);
            found.Add(new SourceControl(controlId, $"3.{number} {families.GetValueOrDefault(number, "")}".Trim(),
                title, Joined(parts[0]),
                string.Join("\n", new[] { sections.GetValueOrDefault("Discussion"),
                    sections.GetValueOrDefault("References") }.Where(x => !string.IsNullOrEmpty(x))),
                null, false));
        }
        return found;
    }

    /// <summary>IDs marked "Selected" in the profile tables (Table 4.1 to 4.20).</summary>
    public static List<string> ParseMediumProfile(string html)
    {
        var selected = new List<string>();
        var document = new HtmlParser().ParseDocument(html);
        foreach (var table in document.QuerySelectorAll("table"))
        {
            if (!table.QuerySelectorAll("caption").Any(c => Text(c).StartsWith("Table 4.")))
            {
                continue;
            }
            foreach (var row in table.QuerySelectorAll("tr"))
            {
                var cells = Children(row, "td").Select(Text).ToList();
                if (cells.Count >= 6 && cells[5].Equals("selected", StringComparison.OrdinalIgnoreCase))
                {
                    selected.Add($"{cells[0]}-{cells[1].Replace(" ", "")}");
                }
            }
        }
        return selected;
    }

    // ---------- import ----------

    /// <summary>Returns the number of controls imported, or 0 when it was already there.</summary>
    private static async Task<int> ImportAsync(FalconDbContext db, string key, string name, string version,
        string title, string url, List<SourceControl> controls, Dictionary<string, List<string>>? baselines = null)
    {
        if (await db.Frameworks.AnyAsync(f => f.Key == key && f.Version == version && f.OrgId == null))
        {
            return 0;
        }
        // The attribution the terms ask for: full title, author, and where the original is.
        var framework = new Framework
        {
            Key = key, Name = name, Version = version, SourceUrl = url, RetrievedOn = Compliance.Today,
            Source = $"{title}. Canadian Centre for Cyber Security. Copy of the version available at {url}",
        };
        var pks = await Catalog.InsertFrameworkAsync(db, framework, controls);
        foreach (var (baseline, ids) in baselines ?? [])
        {
            await Catalog.AddBaselineAsync(db, framework.Id, baseline, ids.Select(i => pks[i]));
        }
        return controls.Count;
    }

    private static async Task<int> AddMediumProfileAsync(FalconDbContext db, List<string> selected)
    {
        var framework = (await Catalog.SharedAsync(db, "itsp-10-033"))!;
        if (await db.Baselines.AnyAsync(b => b.FrameworkId == framework.Id && b.Name == Medium))
        {
            return 0;
        }
        var pks = await db.Controls.Where(c => c.FrameworkId == framework.Id)
            .ToDictionaryAsync(c => c.ControlId, c => c.Id);
        var missing = selected.Where(i => !pks.ContainsKey(i)).ToList();
        if (selected.Count == 0 || missing.Count > 0)
        {
            throw new InvalidDataException(
                $"Medium profile: {selected.Count} selected, not in the catalogue: {string.Join(", ", missing.Take(10))}");
        }
        await Catalog.AddBaselineAsync(db, framework.Id, Medium, selected.Select(i => pks[i]));
        return selected.Count;
    }

    /// <summary>The Level 1 checklist ships with titles only; add the ITSP.10.171 text for those IDs.</summary>
    private static async Task FillCpcscLevel1Async(FalconDbContext db, List<SourceControl> requirements)
    {
        var frameworkId = await Catalog.ImportCpcscAsync(db);
        var url = Catalog.Cpcsc["level1_url"]!.GetValue<string>();
        foreach (var controlId in Level1Ids())
        {
            var requirement = requirements.First(r => r.ControlId == controlId);
            var control = await db.Controls.FirstAsync(c => c.FrameworkId == frameworkId && c.ControlId == controlId);
            control.Statement = requirement.Statement;
            control.Guidance = $"{requirement.Guidance}\nText from ITSP.10.171. Assessment criteria: {url}";
        }
        await db.SaveChangesAsync();
    }

    private static List<string> Level1Ids() =>
        [.. Catalog.Cpcsc["level1_controls"]!.AsArray().Select(x => x![0]!.GetValue<string>())];

    /// <summary>Parses everything first, so a changed page fails before anything is written.</summary>
    public async Task<List<(string Name, int Count)>> ImportAllAsync(FalconDbContext db)
    {
        var (itsg33, profiles) = ParseItsg33(await DownloadAsync(Itsg33Url, "itsg33-ann4a-eng.xls"));
        var p033 = new List<SourceControl>();
        foreach (var slug in P033Families)
        {
            var html = await PageAsync($"{P033Url}/{slug}", $"itsp10033-{slug}.html");
            var words = slug.Replace('-', ' ');
            var parsed = ParseP033(html, char.ToUpperInvariant(words[0]) + words[1..]);
            if (parsed.Count == 0)
            {
                throw new InvalidDataException(
                    $"No controls found on the ITSP.10.033 page {slug}; its layout may have changed");
            }
            p033.AddRange(parsed);
        }
        var p171 = ParseP171(await PageAsync(P171Url, "itsp10171.html"));
        if (p171.Count != 98 || itsg33.Count < 800)
        {
            throw new InvalidDataException(
                $"Unexpected counts (ITSP.10.171: {p171.Count}, ITSG-33: {itsg33.Count}); check the sources");
        }

        var done = new List<(string, int)>
        {
            ("ITSG-33", await ImportAsync(db, "itsg-33", "ITSG-33", "Annex 3A (2015 profiles)",
                "IT security risk management: A lifecycle approach (ITSG-33), Annexes 3A and 4A", Itsg33Url,
                itsg33, profiles)),
            ("ITSP.10.033", await ImportAsync(db, "itsp-10-033", "ITSP.10.033", "March 2026",
                "Security and privacy controls and assurance activities catalogue (ITSP.10.033)", P033Url, p033)),
            // Level 2 is published as "98 controls"; this standard has exactly 98.
            ("ITSP.10.171", await ImportAsync(db, "itsp-10-171", "ITSP.10.171", "October 2025",
                "Protecting specified information in non-Government of Canada systems and organizations (ITSP.10.171)",
                P171Url, p171, new()
                {
                    ["CPCSC Level 1"] = Level1Ids(),
                    ["CPCSC Level 2"] = [.. p171.Select(r => r.ControlId)],
                })),
        };
        var medium = ParseMediumProfile(await PageAsync(MediumUrl, "itsp10033-01.html"));
        done.Add((Medium, await AddMediumProfileAsync(db, medium)));
        await FillCpcscLevel1Async(db, p171);
        return done;
    }
}
