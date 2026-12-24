using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql;

namespace Falcon.Data;

/// <summary>
/// Maps the entities onto the contract's schema (the schema itself comes from the SQL migration).
/// Table and column names are the snake_case form of the C# names.
/// </summary>
public sealed class FalconDbContext(DbContextOptions<FalconDbContext> options) : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<Framework> Frameworks => Set<Framework>();
    public DbSet<Control> Controls => Set<Control>();
    public DbSet<Baseline> Baselines => Set<Baseline>();
    public DbSet<BaselineControl> BaselineControls => Set<BaselineControl>();
    public DbSet<Mapping> Mappings => Set<Mapping>();
    public DbSet<SystemRecord> Systems => Set<SystemRecord>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<PolicyVersion> PolicyVersions => Set<PolicyVersion>();
    public DbSet<PolicyControl> PolicyControls => Set<PolicyControl>();
    public DbSet<Assessment> Assessments => Set<Assessment>();
    public DbSet<AssessmentHistory> AssessmentHistory => Set<AssessmentHistory>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Evidence> Evidence => Set<Evidence>();
    public DbSet<Risk> Risks => Set<Risk>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<PlanTask> Tasks => Set<PlanTask>();
    public DbSet<Snapshot> Snapshots => Set<Snapshot>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ReportTemplate> ReportTemplates => Set<ReportTemplate>();
    public DbSet<AiDraft> AiDrafts => Set<AiDraft>();

    public static DbContextOptions<FalconDbContext> Options(string connectionString) =>
        new DbContextOptionsBuilder<FalconDbContext>()
            // Outside "public", so the app role gets no rights on the migration history.
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("migrations_history", "ef"))
            .Options;

    public static DbContextOptions<FalconDbContext> Options(NpgsqlDataSource source) =>
        new DbContextOptionsBuilder<FalconDbContext>().UseNpgsql(source).Options;

    protected override void OnModelCreating(ModelBuilder model)
    {
        Table<Organization>(model, "organizations");
        Table<Role>(model, "roles");
        Table<User>(model, "users");
        Table<Session>(model, "sessions").HasKey(x => x.TokenHash);
        Table<AuditEntry>(model, "audit_log");
        Table<Framework>(model, "frameworks");
        Table<Control>(model, "controls");
        Table<Baseline>(model, "baselines");
        Table<BaselineControl>(model, "baseline_controls").HasKey(x => new { x.BaselineId, x.ControlPk });
        Table<Mapping>(model, "mappings");
        Table<SystemRecord>(model, "systems");
        Table<Policy>(model, "policies");
        Table<PolicyVersion>(model, "policy_versions");
        Table<PolicyControl>(model, "policy_controls").HasKey(x => new { x.PolicyId, x.ControlPk });
        Table<Assessment>(model, "assessments");
        Table<AssessmentHistory>(model, "assessment_history");
        Table<Comment>(model, "comments");
        Table<Evidence>(model, "evidence");
        Table<Risk>(model, "risks");
        Table<Plan>(model, "plans");
        Table<PlanTask>(model, "tasks");
        Table<Snapshot>(model, "snapshots").HasKey(x => new { x.OrgId, x.Day });
        Table<Notification>(model, "notifications");
        Table<ReportTemplate>(model, "report_templates");
        Table<AiDraft>(model, "ai_drafts");

        Jsonb(model.Entity<Organization>().Property(x => x.Workflow));
        Jsonb(model.Entity<Role>().Property(x => x.Permissions));
        Jsonb(model.Entity<ReportTemplate>().Property(x => x.Filters));
        Jsonb(model.Entity<AuditEntry>().Property(x => x.Before));
        Jsonb(model.Entity<AuditEntry>().Property(x => x.After));
        Jsonb(model.Entity<AssessmentHistory>().Property(x => x.Snapshot));
        Jsonb(model.Entity<Snapshot>().Property(x => x.Data));
        Jsonb(model.Entity<AiDraft>().Property(x => x.Target));
        Jsonb(model.Entity<AiDraft>().Property(x => x.Output));

        foreach (var entity in model.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name));
            }
        }
    }

    private static Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> Table<T>(
        ModelBuilder model, string name) where T : class
    {
        var builder = model.Entity<T>();
        builder.ToTable(name);
        if (typeof(T) == typeof(SystemRecord) || typeof(T) == typeof(Assessment) || typeof(T) == typeof(Risk) ||
            typeof(T) == typeof(Plan))
        {
            builder.Ignore(nameof(ISystemRow.LinkedSystemId));
        }
        return builder;
    }

    private static void Jsonb<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<T> property)
    {
        // Compared by their JSON text, so editing inside a dictionary or JSON object is noticed.
        var comparer = new ValueComparer<T>(
            (a, b) => Write(a) == Write(b),
            v => Write(v).GetHashCode(),
            v => Read<T>(Write(v)));
        property.HasColumnType("jsonb")
            .HasConversion(new ValueConverter<T, string>(v => Write(v), s => Read<T>(s)), comparer);
    }

    private static string Write<T>(T value) => JsonSerializer.Serialize(value);

    private static T Read<T>(string json) =>
        typeof(T) == typeof(JsonNode) ? (T)(object)JsonNode.Parse(json)! : JsonSerializer.Deserialize<T>(json)!;
}
