using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Data;

/// <summary>
/// Retrieval over an organization's own text, stored in pgvector.
///
/// Embeddings are a local word-hashing vector: no text leaves the machine and no model is
/// needed, but it matches shared words rather than meaning. Replace Embed() to upgrade.
/// Row-level security and the explicit organization filter both apply before anything reaches a model.
/// </summary>
public static partial class Search
{
    private const int Dimensions = 256;

    private static readonly HashSet<string> Stopwords =
        [.. "the a an and or of to in is are was were be for on with that this it as by at from our we what which how do does".Split(' ')];

    [GeneratedRegex(@"[a-z0-9\-()]{2,}")]
    private static partial Regex Words();

    public static string Embed(string content)
    {
        var vector = new double[Dimensions];
        foreach (Match match in Words().Matches(content.ToLowerInvariant()))
        {
            var word = match.Value.Trim('-', '(', ')');
            if (word.Length == 0 || Stopwords.Contains(word))
            {
                continue;
            }
            if (word.Length > 4 && word.EndsWith('s'))
            {
                word = word[..^1];
            }
            var slot = BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(word)));
            vector[slot % Dimensions]++;
        }
        var norm = Math.Sqrt(vector.Sum(v => v * v));
        norm = norm == 0 ? 1 : norm;
        return "[" + string.Join(",", vector.Select(v => (v / norm).ToString("F5", CultureInfo.InvariantCulture))) + "]";
    }

    public static Task DropAsync(FalconDbContext db, string sourceType, int sourceId) =>
        db.Database.ExecuteSqlAsync($"DELETE FROM chunks WHERE source_type = {sourceType} AND source_id = {sourceId}");

    public static async Task IndexAsync(FalconDbContext db, int orgId, string sourceType, int sourceId,
        string label, string content, int? systemId = null)
    {
        await DropAsync(db, sourceType, sourceId);
        for (var start = 0; start < Math.Min(content.Length, 40_000); start += 900)
        {
            var piece = content.Substring(start, Math.Min(1000, content.Length - start));
            var embedding = Embed($"{label} {piece}");
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO chunks (org_id, system_id, source_type, source_id, label, content, embedding)
                VALUES ({orgId}, {systemId}::int, {sourceType}, {sourceId}, {label}, {piece}, {embedding}::vector)
                """);
        }
    }

    public static async Task IndexAssessmentAsync(FalconDbContext db, Assessment a)
    {
        var control = await db.Controls.FirstAsync(c => c.Id == a.ControlPk);
        var system = await db.Systems.FirstAsync(s => s.Id == a.SystemId);
        var label = $"{control.ControlId} on {system.Name}";
        await IndexAsync(db, a.OrgId, "assessment", a.Id, label,
            $"{label}: {control.Title}. Status {a.Status}. {a.Statement}", a.SystemId);
    }

    public sealed record Hit(string SourceType, int SourceId, string Label, string Content, double Distance);

    /// <param name="types">Source types the user may read.</param>
    /// <param name="systems">Systems the user may see; chunks tied to other systems are left out.</param>
    public static async Task<List<Hit>> FindAsync(FalconDbContext db, int orgId, string query, string[] types,
        int[] systems, int limit = 8)
    {
        var embedding = Embed(query);
        var found = await db.Database.SqlQuery<Hit>(
            $"""
            SELECT source_type AS "SourceType", source_id AS "SourceId", label AS "Label", content AS "Content",
                   embedding <=> {embedding}::vector AS "Distance"
            FROM chunks WHERE org_id = {orgId} AND source_type = ANY({types})
              AND (system_id IS NULL OR system_id = ANY({systems}))
            ORDER BY "Distance" LIMIT {limit}
            """).ToListAsync();
        return found.Where(h => h.Distance < 0.97).ToList();
    }
}
