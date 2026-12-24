using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Falcon.Data;

// The tables of contracts/schema.sql. Defaults here mirror the column defaults there.
// [JsonIgnore] marks values that never leave the server.

public interface IRow
{
    int Id { get; }
}

/// <summary>A row that may hang off a system, and is then subject to that system's attribute limits.</summary>
public interface ISystemRow : IRow
{
    int? LinkedSystemId { get; }
}

public sealed class Organization : IRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Status { get; set; } = "active";
    public string Plan { get; set; } = "free";
    public bool AiEnabled { get; set; } = true;
    public string AiProvider { get; set; } = "claude";
    public int AiTokenLimit { get; set; } = 500_000;
    public bool IsDemo { get; set; }
    public Dictionary<string, bool> Workflow { get; set; } = new()
    {
        ["require_all_assessed"] = true,
        ["require_all_approved"] = true,
        ["separation_of_duties"] = true,
    };
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Role : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public string Name { get; set; } = "";
    public Dictionary<string, string[]> Permissions { get; set; } = [];
    public bool RequiresMfa { get; set; }
    public bool IsSystem { get; set; }
}

public sealed class User : IRow
{
    public int Id { get; set; }
    public int? OrgId { get; set; }
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    [JsonIgnore] public string PasswordHash { get; set; } = "";
    public int? RoleId { get; set; }
    public bool IsPlatformAdmin { get; set; }
    [JsonIgnore] public string? MfaSecret { get; set; }
    public bool MfaEnabled { get; set; }
    public int FailedLogins { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public bool MustReset { get; set; }
    public string[] Attributes { get; set; } = [];
    public string Language { get; set; } = "en";
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Session
{
    public string TokenHash { get; set; } = "";
    public int UserId { get; set; }
    public int? OrgId { get; set; }
    public string CsrfToken { get; set; } = "";
    public bool MfaPending { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AuditEntry
{
    public long Id { get; set; }
    public int? OrgId { get; set; }
    public int? UserId { get; set; }
    public string? Actor { get; set; }
    public string Action { get; set; } = "";
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public JsonNode? Before { get; set; }
    public JsonNode? After { get; set; }
    public string? Ip { get; set; }
    public DateTimeOffset At { get; set; }
}

public sealed class Framework : IRow
{
    public int Id { get; set; }
    public int? OrgId { get; set; }
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Source { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public DateOnly? RetrievedOn { get; set; }
    public int TargetMaturity { get; set; } = 3;
}

public sealed class Control : IRow
{
    public int Id { get; set; }
    public int FrameworkId { get; set; }
    public int? OrgId { get; set; }
    public string ControlId { get; set; } = "";
    public string Family { get; set; } = "";
    public string Title { get; set; } = "";
    public string Statement { get; set; } = "";
    public string Guidance { get; set; } = "";
    public string? ParentControlId { get; set; }
    public int Sort { get; set; }
    public bool Withdrawn { get; set; }
}

public sealed class Baseline : IRow
{
    public int Id { get; set; }
    public int FrameworkId { get; set; }
    public int? OrgId { get; set; }
    public string Name { get; set; } = "";
}

public sealed class BaselineControl
{
    public int BaselineId { get; set; }
    public int ControlPk { get; set; }
    public int? OrgId { get; set; }
}

public sealed class Mapping : IRow
{
    public int Id { get; set; }
    public int? OrgId { get; set; }
    public int SourceControl { get; set; }
    public int TargetControl { get; set; }
    public string Relation { get; set; } = "related";
    public string SourceNote { get; set; } = "";
}

public sealed class SystemRecord : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Scope { get; set; } = "";
    public int? OwnerId { get; set; }
    public int FrameworkId { get; set; }
    public int? BaselineId { get; set; }
    public string[] Attributes { get; set; } = [];
    public bool IsCommonService { get; set; }
    public string Stage { get; set; } = "scope";
    public int? AuthorizedBy { get; set; }
    public DateTimeOffset? AuthorizedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Policy : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public string Name { get; set; } = "";
    public string Status { get; set; } = "draft";
    public int CurrentVersion { get; set; } = 1;
    public int? OwnerId { get; set; }
    public DateOnly? ReviewDue { get; set; }
    public string AssessmentStatus { get; set; } = "incomplete";
    public int? Maturity { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PolicyVersion : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int PolicyId { get; set; }
    public int Version { get; set; }
    public string Body { get; set; } = "";
    public bool AiGenerated { get; set; }
    public int? CreatedBy { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PolicyControl
{
    public int OrgId { get; set; }
    public int PolicyId { get; set; }
    public int ControlPk { get; set; }
}

public sealed class Assessment : ISystemRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int SystemId { get; set; }
    public int ControlPk { get; set; }
    public string Status { get; set; } = "incomplete";
    public int? Maturity { get; set; }
    public int TargetMaturity { get; set; } = 3;
    public bool Priority { get; set; }
    public int? OwnerId { get; set; }
    public string Statement { get; set; } = "";
    public string ReviewState { get; set; } = "draft";
    public int? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public int? InheritedFrom { get; set; }
    public int? PolicyId { get; set; }
    public bool AiGenerated { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    [JsonIgnore] public int? LinkedSystemId => SystemId;
}

public sealed class AssessmentHistory : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int AssessmentId { get; set; }
    public int? UserId { get; set; }
    public JsonNode Snapshot { get; set; } = new JsonObject();
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Comment : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int AssessmentId { get; set; }
    public int? UserId { get; set; }
    public string Body { get; set; } = "";
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Evidence : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int AssessmentId { get; set; }
    public string Filename { get; set; } = "";
    public string ContentType { get; set; } = "";
    public int Size { get; set; }
    public string Sha256 { get; set; } = "";
    [JsonIgnore] public string StorageKey { get; set; } = "";
    [JsonIgnore] public string TextContent { get; set; } = "";
    public int? UploadedBy { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Risk : ISystemRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int? SystemId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int Likelihood { get; set; }
    public int Impact { get; set; }
    public int ResidualLikelihood { get; set; }
    public int ResidualImpact { get; set; }
    public string Status { get; set; } = "unaddressed";
    public int? OwnerId { get; set; }
    public string Treatment { get; set; } = "";
    public int? AssessmentId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    [JsonIgnore] public int? LinkedSystemId => SystemId;
}

public sealed class Plan : ISystemRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int? SystemId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int? OwnerId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    [JsonIgnore] public int? LinkedSystemId => SystemId;
}

public sealed class PlanTask : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int PlanId { get; set; }
    public int? ParentId { get; set; }
    public int? DependsOn { get; set; }
    public string Title { get; set; } = "";
    public int? AssigneeId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly DueDate { get; set; }
    public string Status { get; set; } = "todo";
    public bool IsMilestone { get; set; }
    public string Resources { get; set; } = "";
    public int? AssessmentId { get; set; }
    public int? RiskId { get; set; }
}

public sealed class Snapshot
{
    public int OrgId { get; set; }
    public DateOnly Day { get; set; }
    public JsonNode Data { get; set; } = new JsonObject();
}

public sealed class Notification : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int UserId { get; set; }
    public string Message { get; set; } = "";
    public string Link { get; set; } = "";
    public bool IsRead { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ReportTemplate : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public string Name { get; set; } = "";
    public string Dataset { get; set; } = "";
    public string[] Fields { get; set; } = [];
    public Dictionary<string, string> Filters { get; set; } = [];
}

public sealed class AiDraft : IRow
{
    public int Id { get; set; }
    public int OrgId { get; set; }
    public int? UserId { get; set; }
    public string Feature { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Model { get; set; } = "";
    public string PromptVersion { get; set; } = "";
    public JsonNode Target { get; set; } = new JsonObject();
    public JsonNode Output { get; set; } = new JsonObject();
    public string Outcome { get; set; } = "draft";
    public int TokensIn { get; set; }
    public int TokensOut { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}
