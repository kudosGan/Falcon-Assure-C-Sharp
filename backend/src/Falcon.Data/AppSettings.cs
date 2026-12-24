namespace Falcon.Data;

/// <summary>
/// All settings come from the environment, falling back to the .env file at the repository root.
/// The names match the Python backend so one .env layout serves both.
/// </summary>
public sealed class AppSettings
{
    private readonly Func<string, string?> _read;

    public AppSettings(Func<string, string?> read) => _read = read;

    public static AppSettings Load() => Load(Directory.GetCurrentDirectory());

    public static AppSettings Load(string startDirectory)
    {
        var file = FindEnvFile(startDirectory) is { } path
            ? ParseEnv(File.ReadAllLines(path))
            : new Dictionary<string, string>();
        return new AppSettings(name =>
            Environment.GetEnvironmentVariable(name) ?? file.GetValueOrDefault(name));
    }

    public string ProductName => Get("PRODUCT_NAME", "Falcon Assure");
    public string AcademyUrl => Get("ACADEMY_URL", "http://localhost:4421");
    public string DeploymentMode => Get("DEPLOYMENT_MODE", "multi");
    public bool DemoMode => Get("DEMO_MODE", "false").Equals("true", StringComparison.OrdinalIgnoreCase);
    public string AppOrigin => Get("APP_ORIGIN", "http://localhost:5273");

    public string DbHost => Get("DB_HOST", "127.0.0.1");
    public int DbPort => int.Parse(Get("DB_PORT", "5433"));
    public string DbName => Get("DB_NAME", "falcon");
    public string OwnerDbPassword => Get("OWNER_DB_PASSWORD", "");
    public string AppDbPassword => Get("APP_DB_PASSWORD", "");

    public string RedisUrl => Get("REDIS_URL", "");

    // The role names are fixed by the contract's schema.sql, which grants to falcon_app.
    public const string OwnerRole = "falcon_owner";
    public const string AppRole = "falcon_app";

    /// <summary>Used only by migrations.</summary>
    public string OwnerConnectionString => Connection(OwnerRole, OwnerDbPassword);

    /// <summary>Used by the API and worker, so row-level security applies.</summary>
    public string AppConnectionString => Connection(AppRole, AppDbPassword);

    private string Connection(string user, string password) =>
        new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = DbHost, Port = DbPort, Database = DbName,
            Username = user, Password = password, Timeout = 5,
        }.ConnectionString;

    private string Get(string name, string fallback) =>
        _read(name) is { Length: > 0 } value ? value : fallback;

    private static string? FindEnvFile(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public static Dictionary<string, string> ParseEnv(IEnumerable<string> lines)
    {
        var values = new Dictionary<string, string>();
        foreach (var line in lines)
        {
            var text = line.Trim();
            var equals = text.IndexOf('=');
            if (text.StartsWith('#') || equals < 1) continue;

            var value = text[(equals + 1)..];
            // A comment starts at a "#" that follows white space, so "#" can appear in a password.
            for (var i = 1; i < value.Length; i++)
            {
                if (value[i] == '#' && char.IsWhiteSpace(value[i - 1]))
                {
                    value = value[..i];
                    break;
                }
            }
            values[text[..equals].Trim()] = value.Trim();
        }
        return values;
    }
}
