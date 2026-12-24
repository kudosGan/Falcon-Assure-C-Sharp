using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Data;

/// <summary>Continuous status: what happens when an assessment, task or risk changes.</summary>
public sealed class Compliance(FalconDbContext db, Mail mail)
{
    public static readonly string[] Statuses = ["compliant", "deficient", "incomplete", "not_applicable"];

    public async Task NotifyAsync(int orgId, int? userId, string message, string link = "")
    {
        if (userId is null)
        {
            return;
        }
        db.Notifications.Add(new Notification
        {
            OrgId = orgId, UserId = userId.Value, Message = message, Link = link,
        });
        await db.SaveChangesAsync();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is not null)
        {
            await mail.SendAsync(user.Email, message, $"{message}\n\n{link}");
        }
    }

    private void RecordHistory(Assessment a, int? userId) => db.AssessmentHistory.Add(new AssessmentHistory
    {
        OrgId = a.OrgId,
        AssessmentId = a.Id,
        UserId = userId,
        Snapshot = new JsonObject
        {
            ["status"] = a.Status,
            ["maturity"] = a.Maturity,
            ["target_maturity"] = a.TargetMaturity,
            ["priority"] = a.Priority,
            ["statement"] = a.Statement,
            ["review_state"] = a.ReviewState,
            ["owner_id"] = a.OwnerId,
        },
    });

    /// <param name="previousStatus">The status before the change that <paramref name="after"/> now carries.</param>
    public async Task AssessmentChangedAsync(string previousStatus, Assessment after, int? userId)
    {
        RecordHistory(after, userId);
        await db.SaveChangesAsync();
        await PropagateAsync(after, userId);
        if (after.Status == "deficient" && previousStatus != "deficient")
        {
            await FlagRiskAsync(after);
        }
        await TakeSnapshotAsync(after.OrgId);
    }

    /// <summary>Systems that inherit this control from a common service follow it.</summary>
    private async Task PropagateAsync(Assessment source, int? userId)
    {
        var children = await db.Assessments
            .Where(a => a.InheritedFrom == source.SystemId && a.ControlPk == source.ControlPk).ToListAsync();
        foreach (var child in children)
        {
            var previous = child.Status;
            (child.Status, child.Maturity, child.Statement, child.ReviewState) =
                (source.Status, source.Maturity, source.Statement, source.ReviewState);
            child.UpdatedAt = DateTimeOffset.UtcNow;
            RecordHistory(child, userId);
            await db.SaveChangesAsync();
            if (child.Status == "deficient" && previous != "deficient")
            {
                await FlagRiskAsync(child);
            }
        }
    }

    /// <summary>A newly deficient control raises one open risk for that system.</summary>
    public async Task FlagRiskAsync(Assessment a)
    {
        if (await db.Risks.AnyAsync(r => r.AssessmentId == a.Id && r.Status == "unaddressed"))
        {
            return;
        }
        var control = await db.Controls.FirstAsync(c => c.Id == a.ControlPk);
        var system = await db.Systems.FirstAsync(s => s.Id == a.SystemId);
        var level = a.Priority ? 4 : 3;
        db.Risks.Add(new Risk
        {
            OrgId = a.OrgId,
            SystemId = system.Id,
            AssessmentId = a.Id,
            Title = $"Deficient control {control.ControlId}: {control.Title}",
            Description = "Raised automatically when the control was assessed as deficient.",
            Likelihood = level,
            Impact = level,
            ResidualLikelihood = level,
            ResidualImpact = level,
            OwnerId = system.OwnerId,
        });
        await db.SaveChangesAsync();
        await NotifyAsync(a.OrgId, system.OwnerId,
            $"New risk: {control.ControlId} is deficient on {system.Name}", "/app/risks");
    }

    public static async Task<Dictionary<string, int>> CountsAsync(IQueryable<Assessment> assessments)
    {
        var found = await assessments.GroupBy(a => a.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        return Statuses.ToDictionary(s => s, s => found.GetValueOrDefault(s));
    }

    /// <summary>
    /// One row per organization per day; later changes the same day overwrite it.
    /// The explicit organization filter matters when the seed runs as the table owner.
    /// </summary>
    public async Task TakeSnapshotAsync(int orgId)
    {
        await db.SaveChangesAsync();
        var risks = await db.Risks.AsNoTracking().Where(r => r.OrgId == orgId).ToListAsync();
        var data = new JsonObject
        {
            ["compliance"] = Json.Node(await CountsAsync(db.Assessments.Where(a => a.OrgId == orgId))),
            ["risk"] = RiskScoring.Summary(risks),
        }.ToJsonString();
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO snapshots (org_id, day, data) VALUES ({orgId}, {Today}, {data}::jsonb)
            ON CONFLICT (org_id, day) DO UPDATE SET data = EXCLUDED.data
            """);
    }

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Add the selected controls to a system; existing ones are left untouched.</summary>
    public async Task<int> CreateAssessmentsAsync(SystemRecord system, IEnumerable<int> controlPks)
    {
        var have = (await db.Assessments.Where(a => a.SystemId == system.Id).Select(a => a.ControlPk).ToListAsync())
            .ToHashSet();
        var target = await db.Frameworks.Where(f => f.Id == system.FrameworkId).Select(f => f.TargetMaturity)
            .FirstAsync();
        var added = controlPks.Distinct().Where(pk => !have.Contains(pk)).Select(pk => new Assessment
        {
            OrgId = system.OrgId,
            SystemId = system.Id,
            ControlPk = pk,
            OwnerId = system.OwnerId,
            TargetMaturity = target,
        }).ToList();
        db.Assessments.AddRange(added);
        await TakeSnapshotAsync(system.OrgId);
        return added.Count;
    }

    public async Task<int> InheritAsync(SystemRecord system, SystemRecord service, int userId)
    {
        var source = await db.Assessments.Where(a => a.SystemId == service.Id && a.InheritedFrom == null)
            .ToDictionaryAsync(a => a.ControlPk);
        var done = 0;
        foreach (var child in await db.Assessments.Where(a => a.SystemId == system.Id).ToListAsync())
        {
            if (!source.TryGetValue(child.ControlPk, out var parent))
            {
                continue;
            }
            child.InheritedFrom = service.Id;
            (child.Status, child.Maturity, child.Statement, child.ReviewState) =
                (parent.Status, parent.Maturity, parent.Statement, parent.ReviewState);
            child.UpdatedAt = DateTimeOffset.UtcNow;
            RecordHistory(child, userId);
            done++;
        }
        await TakeSnapshotAsync(system.OrgId);
        return done;
    }
}
