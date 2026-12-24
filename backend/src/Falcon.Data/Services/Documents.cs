using System.Text;
using System.Text.Json.Nodes;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Falcon.Data;

/// <summary>A table in a PDF. Column widths are in points; without them the page is shared equally.</summary>
public sealed record PdfTable(string[] Header, List<object?[]> Body, double[]? Widths = null);

/// <summary>CSV and PDF output.</summary>
public static class Documents
{
    /// <summary>The text of a value as it appears in an export.</summary>
    public static string Text(object? value) => value switch
    {
        null => "",
        string s => s,
        bool b => b ? "True" : "False",
        JsonArray items => string.Join(", ", items.Select(Text)),
        JsonValue v when v.TryGetValue(out bool b) => b ? "True" : "False",
        JsonNode node => node.ToString(),
        IEnumerable<string> many => string.Join(", ", many),
        DateOnly day => day.ToString("yyyy-MM-dd"),
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>Stops spreadsheet programs from running a cell as a formula.</summary>
    public static string SafeCell(object? value)
    {
        var text = Text(value);
        return text.Length > 0 && "=+-@\t\r".Contains(text[0]) ? "'" + text : text;
    }

    /// <summary>UTF-8 with a byte order mark, so spreadsheet programs read accents correctly.</summary>
    public static byte[] ToCsv(IReadOnlyList<string> fields, IEnumerable<JsonObject> records)
    {
        var csv = new StringBuilder();
        Line(fields);
        foreach (var record in records)
        {
            Line(fields.Select(f => SafeCell(record[f])));
        }
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];

        void Line(IEnumerable<string> cells) => csv.AppendJoin(',', cells.Select(c =>
            c.IndexOfAny([',', '"', '\r', '\n']) < 0 ? c : $"\"{c.Replace("\"", "\"\"")}\"")).Append("\r\n");
    }

    private static readonly Lock FontLock = new();

    /// <param name="blocks">Strings are paragraphs ("# " marks a heading); PdfTable values become tables.</param>
    public static byte[] Pdf(string title, IEnumerable<object> blocks, bool wide = false)
    {
        lock (FontLock)
        {
            GlobalFontSettings.FontResolver ??= new SystemFonts();
        }

        var document = new Document();
        document.Info.Title = title;
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = SystemFonts.Family;
        normal.Font.Size = 9;
        normal.ParagraphFormat.SpaceAfter = 4;

        var section = document.AddSection();
        section.PageSetup = document.DefaultPageSetup.Clone();
        var (longSide, shortSide) = (Unit.FromPoint(792), Unit.FromPoint(612)); // US letter
        section.PageSetup.PageWidth = wide ? longSide : shortSide;
        section.PageSetup.PageHeight = wide ? shortSide : longSide;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = Unit.FromPoint(54);
        section.PageSetup.TopMargin = section.PageSetup.BottomMargin = Unit.FromPoint(54);
        var usable = (wide ? 792 : 612) - 108.0;

        var heading = section.AddParagraph(Clean(title));
        heading.Format.Font.Size = 16;
        heading.Format.Font.Bold = true;
        heading.Format.Alignment = ParagraphAlignment.Center;
        heading.Format.SpaceAfter = 12;

        foreach (var block in blocks)
        {
            if (block is PdfTable table)
            {
                AddTable(section, table, usable);
                section.AddParagraph().Format.SpaceAfter = 6;
                continue;
            }
            var text = (string)block;
            var isHeading = text.StartsWith("# ");
            var paragraph = section.AddParagraph();
            AddLines(paragraph, isHeading ? text[2..] : text);
            if (isHeading)
            {
                paragraph.Format.Font.Size = 12;
                paragraph.Format.Font.Bold = true;
                paragraph.Format.SpaceBefore = 8;
                paragraph.Format.KeepWithNext = true;
            }
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var output = new MemoryStream();
        renderer.PdfDocument.Save(output, false);
        return output.ToArray();
    }

    private static void AddTable(Section section, PdfTable data, double usable)
    {
        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.Borders.Color = new Color(0x9b, 0xb8, 0xb3);
        var widths = data.Widths ?? [.. data.Header.Select(_ => usable / data.Header.Length)];
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromPoint(width));
        }
        var header = table.AddRow();
        header.HeadingFormat = true;
        header.Shading.Color = new Color(0xd7, 0xee, 0xea);
        Fill(header, data.Header);
        foreach (var row in data.Body)
        {
            Fill(table.AddRow(), row);
        }

        static void Fill(Row row, IReadOnlyList<object?> values)
        {
            row.VerticalAlignment = VerticalAlignment.Top;
            for (var i = 0; i < values.Count; i++)
            {
                AddLines(row.Cells[i].AddParagraph(), Text(values[i]));
            }
        }
    }

    private static void AddLines(Paragraph paragraph, string text)
    {
        var lines = Clean(text).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                paragraph.AddLineBreak();
            }
            paragraph.AddText(lines[i]);
        }
    }

    private static string Clean(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "  ");

    /// <summary>Arial where Windows provides it, DejaVu in the Linux containers.</summary>
    private sealed class SystemFonts : IFontResolver
    {
        public const string Family = "Report";

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            new(isBold ? "bold" : "regular", false, isItalic);

        public byte[]? GetFont(string faceName)
        {
            var bold = faceName == "bold";
            string[] candidates =
            [
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), bold ? "arialbd.ttf" : "arial.ttf"),
                $"/usr/share/fonts/truetype/dejavu/DejaVuSans{(bold ? "-Bold" : "")}.ttf",
                $"/System/Library/Fonts/Supplemental/Arial{(bold ? " Bold" : "")}.ttf",
            ];
            var path = candidates.FirstOrDefault(File.Exists)
                ?? throw new InvalidOperationException("No font for PDF export. On Linux install fonts-dejavu-core.");
            return File.ReadAllBytes(path);
        }
    }
}
