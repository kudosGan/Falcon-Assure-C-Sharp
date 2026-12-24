using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Data;

/// <summary>The contract's JSON is snake_case. Rows go out as objects that endpoints add fields to.</summary>
public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = null,
    };

    public static JsonNode? Node(object? value) =>
        value as JsonNode ?? (value is null ? null : JsonSerializer.SerializeToNode(value, value.GetType(), Options));

    public static JsonObject Row(object value) => (JsonObject)JsonSerializer.SerializeToNode(value, value.GetType(), Options)!;

    public static JsonObject With(this JsonObject row, string name, object? value)
    {
        row[name] = Node(value)?.DeepClone();
        return row;
    }

    public static JsonObject Merge(this JsonObject row, object more)
    {
        foreach (var (name, value) in Row(more))
        {
            row[name] = value?.DeepClone();
        }
        return row;
    }
}

public static class Audit
{
    private static readonly string[] Hidden = ["password_hash", "mfa_secret", "text_content", "embedding"];

    /// <summary>
    /// Appends one entry. Plain SQL without RETURNING: reading back a row that has no organization
    /// would need rights the application does not have.
    /// </summary>
    public static Task WriteAsync(FalconDbContext db, int? orgId, int? userId, string? actor, string action,
        string? entityType = null, object? entityId = null, object? before = null, object? after = null, string ip = "")
    {
        var old = Clean(before);
        var now = Clean(after);
        var id = entityId?.ToString();
        return db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO audit_log (org_id, user_id, actor, action, entity_type, entity_id, before, after, ip)
            VALUES ({orgId}::int, {userId}::int, {actor}::text, {action}, {entityType}::text, {id}::text,
                    {old}::jsonb, {now}::jsonb, {ip})
            """);
    }

    private static string? Clean(object? value)
    {
        var node = Json.Node(value)?.DeepClone();
        if (node is JsonObject row)
        {
            foreach (var key in Hidden)
            {
                row.Remove(key);
            }
        }
        return node?.ToJsonString();
    }
}
