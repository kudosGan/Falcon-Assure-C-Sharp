using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Falcon.Api;

/// <summary>One entry of a 422 answer. The front end shows "last loc part: msg".</summary>
public sealed record FieldError(string[] Loc, string Msg);

public sealed class ValidationException(IReadOnlyList<FieldError> errors) : Exception("Validation failed")
{
    public IReadOnlyList<FieldError> Errors { get; } = errors;
}

/// <summary>
/// A JSON request body read field by field. It remembers which keys were sent (a PATCH changes
/// only those), ignores unknown ones, and collects every problem before answering 422.
/// </summary>
public sealed class Body(JsonObject json)
{
    private readonly List<FieldError> _errors = [];

    public static async Task<Body> ReadAsync(HttpRequest request)
    {
        try
        {
            var node = await JsonNode.ParseAsync(request.Body);
            return node is JsonObject body
                ? new Body(body)
                : throw new ValidationException([new(["body"], "Expected a JSON object")]);
        }
        catch (JsonException)
        {
            throw new ValidationException([new(["body"], "The request body is not valid JSON")]);
        }
    }

    /// <summary>True when the key was sent, even as null.</summary>
    public bool Has(string name) => json.ContainsKey(name);

    public void Check()
    {
        if (_errors.Count > 0)
        {
            throw new ValidationException(_errors);
        }
    }

    private void Fail(string name, string message) => _errors.Add(new(["body", name], message));

    private JsonNode? Node(string name) => json.TryGetPropertyValue(name, out var node) ? node : null;

    // ---------- text ----------

    public string? StrOpt(string name, int min = 0, int max = int.MaxValue, string? pattern = null)
    {
        var node = Node(name);
        if (node is null)
        {
            return null;
        }
        if (node is not JsonValue value || !value.TryGetValue(out string? text))
        {
            Fail(name, "Input should be a valid string");
            return null;
        }
        if (text.Length < min)
        {
            Fail(name, $"String should have at least {min} characters");
        }
        else if (text.Length > max)
        {
            Fail(name, $"String should have at most {max} characters");
        }
        else if (pattern is not null && !Regex.IsMatch(text, pattern))
        {
            Fail(name, $"String should match pattern '{pattern}'");
        }
        return text;
    }

    /// <summary>Required unless a fallback is given.</summary>
    public string Str(string name, string? fallback = null, int min = 0, int max = int.MaxValue, string? pattern = null)
    {
        if (Node(name) is null)
        {
            if (fallback is null)
            {
                Fail(name, "Field required");
            }
            return fallback ?? "";
        }
        return StrOpt(name, min, max, pattern) ?? "";
    }

    public string Email(string name)
    {
        var email = Str(name, max: 254);
        if (email.Length > 0 && !Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
        {
            Fail(name, "value is not a valid email address");
        }
        return email;
    }

    // ---------- numbers and flags ----------

    public int? IntOpt(string name, int min = int.MinValue, int max = int.MaxValue)
    {
        var node = Node(name);
        if (node is null)
        {
            return null;
        }
        if (!TryInt(node, out var number))
        {
            Fail(name, "Input should be a valid integer");
            return null;
        }
        if (number < min)
        {
            Fail(name, $"Input should be greater than or equal to {min}");
        }
        else if (number > max)
        {
            Fail(name, $"Input should be less than or equal to {max}");
        }
        return number;
    }

    public int Int(string name, int min = int.MinValue, int max = int.MaxValue, int? fallback = null)
    {
        if (Node(name) is null)
        {
            if (fallback is null)
            {
                Fail(name, "Field required");
            }
            return fallback ?? 0;
        }
        return IntOpt(name, min, max) ?? 0;
    }

    private static bool TryInt(JsonNode node, out int number)
    {
        number = 0;
        return node.GetValueKind() switch
        {
            JsonValueKind.Number => int.TryParse(node.ToJsonString(), NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out number),
            JsonValueKind.String => int.TryParse(node.GetValue<string>(), NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out number),
            _ => false,
        };
    }

    public bool? BoolOpt(string name)
    {
        var node = Node(name);
        switch (node?.GetValueKind())
        {
            case null:
                return null;
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                Fail(name, "Input should be a valid boolean");
                return null;
        }
    }

    public bool Bool(string name, bool fallback = false) => BoolOpt(name) ?? fallback;

    // ---------- dates ----------

    public DateOnly? DateOpt(string name)
    {
        var text = StrOpt(name);
        if (text is null)
        {
            return null;
        }
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return day;
        }
        Fail(name, "Input should be a valid date (YYYY-MM-DD)");
        return null;
    }

    public DateOnly Date(string name)
    {
        if (Node(name) is null)
        {
            Fail(name, "Field required");
            return default;
        }
        return DateOpt(name) ?? default;
    }

    // ---------- lists and objects ----------

    public string[]? StrListOpt(string name)
    {
        var node = Node(name);
        if (node is null)
        {
            return null;
        }
        if (node is JsonArray items && items.All(i => i?.GetValueKind() == JsonValueKind.String))
        {
            return [.. items.Select(i => i!.GetValue<string>())];
        }
        Fail(name, "Input should be a list of strings");
        return null;
    }

    public string[] StrList(string name, int minItems = 0, bool required = false)
    {
        if (required && Node(name) is null)
        {
            Fail(name, "Field required");
            return [];
        }
        var list = StrListOpt(name) ?? [];
        if (list.Length < minItems)
        {
            Fail(name, $"List should have at least {minItems} item");
        }
        return list;
    }

    public int[]? IntListOpt(string name)
    {
        var node = Node(name);
        if (node is null)
        {
            return null;
        }
        var numbers = new List<int>();
        if (node is JsonArray items)
        {
            foreach (var item in items)
            {
                if (item is not null && TryInt(item, out var number))
                {
                    numbers.Add(number);
                    continue;
                }
                Fail(name, "Input should be a list of integers");
                return null;
            }
            return [.. numbers];
        }
        Fail(name, "Input should be a list of integers");
        return null;
    }

    public JsonObject? ObjectOpt(string name)
    {
        var node = Node(name);
        if (node is null or JsonObject)
        {
            return (JsonObject?)node;
        }
        Fail(name, "Input should be an object");
        return null;
    }

    public Dictionary<string, TValue>? MapOpt<TValue>(string name)
    {
        var node = ObjectOpt(name);
        if (node is null)
        {
            return null;
        }
        try
        {
            var map = node.Deserialize<Dictionary<string, TValue>>()!;
            if (map.Values.All(v => v is not null))
            {
                return map;
            }
        }
        catch (JsonException)
        {
            // reported below
        }
        Fail(name, "Input has values of the wrong type");
        return null;
    }
}
