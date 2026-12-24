using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Falcon.Data;

/// <summary>Daily posture snapshots, and reminders for policy reviews and due tasks.</summary>
public sealed class DailyJobs(AppSettings settings, Mail mail)
{
    private async Task<List<int>> OrganizationIdsAsync()
    {
        // Only ids are read with the owner account; all work below runs under row-level security.
        await using var connection = new NpgsqlConnection(settings.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT id FROM organizations WHERE status = 'active'", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetInt32(0));
        }
        return ids;
    }

    /// <returns>The number of reminders sent.</returns>
    public async Task<int> RunAsync(DateOnly? day = null)
    {
        var today = day ?? Compliance.Today;
        var options = FalconDbContext.Options(settings.AppConnectionString);
        var sent = 0;
        foreach (var orgId in await OrganizationIdsAsync())
        {
            await using var tenant = await Tenant.OpenAsync(options, orgId);
            var db = tenant.Db;
            var compliance = new Compliance(db, mail);
            await compliance.TakeSnapshotAsync(orgId);

            var due = today.AddDays(14);
            var policies = await db.Policies.AsNoTracking()
                .Where(p => (p.ReviewDue == due || p.ReviewDue == today) && p.Status != "retired").ToListAsync();
            foreach (var policy in policies)
            {
                await compliance.NotifyAsync(orgId, policy.OwnerId,
                    $"Policy review due {policy.ReviewDue:yyyy-MM-dd}: {policy.Name}", "/app/policies");
                sent += policy.OwnerId is null ? 0 : 1;
            }
            var soon = today.AddDays(3);
            var tasks = await db.Tasks.AsNoTracking().Where(t => t.DueDate == soon && t.Status != "done").ToListAsync();
            foreach (var task in tasks)
            {
                await compliance.NotifyAsync(orgId, task.AssigneeId,
                    $"Task due in 3 days: {task.Title}", $"/app/plans/{task.PlanId}");
                sent += task.AssigneeId is null ? 0 : 1;
            }
            await tenant.CommitAsync();
        }
        return sent;
    }
}
